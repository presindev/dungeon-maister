import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { Journal, atomic, publish, exists, clone, digest, fail, safeId, contained } from './storage.mjs';
import { initial, reduce, PROVIDERS } from './state.mjs';
import { integrateCandidate } from './integration.mjs';

const directory = path.dirname(fileURLToPath(import.meta.url));
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
const failure = e => ({ ok: false, error: { code: e.code ?? 'ERROR', message: e.message } });

export async function createSupervisor(options) { const s = new Supervisor(options); await s.open(); return s; }
class Supervisor {
  constructor({ root, clock = Date.now, processStatus, fault = async () => {}, adapters = {}, solo = true }) {
    if (!path.isAbsolute(root)) fail('ROOT', 'Absolute root required');
    for (const adapter of Object.values(adapters)) if (adapter.kind !== 'fake') fail('REAL_WORKERS_DISABLED', 'Only fake adapters accepted in bootstrap');
    this.root = root; this.runtime = path.join(root, 'var/coordination'); this.public = path.join(root, 'dm/coordination');
    this.clock = clock; this.processStatus = processStatus; this.fault = fault; this.adapters = adapters; this.solo = solo;
    this.journal = new Journal(this.runtime, fault); this.state = initial(adapters); this.queue = Promise.resolve(); this.runs = new Map(); this.closed = false; this.poisoned = false; this.token = randomUUID();
  }
  async open() {
    await fs.mkdir(this.root, { recursive: true }); await fs.mkdir(this.runtime, { recursive: true });
    const singleton = path.join(this.runtime, 'supervisor.lock');
    try { await fs.mkdir(singleton); } catch (e) { if (e.code === 'EEXIST') fail('SINGLETON', 'Supervisor ownership exists; do not remove without process reconciliation'); throw e; }
    this.singleton = singleton;
    try {
      await atomic(path.join(singleton, 'owner.json'), JSON.stringify({ pid: process.pid, token: this.token }));
      const recovered = await this.journal.load();
      if (recovered) this.state = recovered;
      else if (await exists(path.join(this.public, 'STATUS.md'))) this.state.quarantine.runtime = 'Runtime missing with existing projections; operator reconciliation required';
      this.state.reconciled = false;
      await this.commit(this.state, { op: 'open', recovered: !!recovered });
    } catch (e) { await this.removeSingleton(); throw e; }
  }
  async removeSingleton() {
    if (!this.singleton) return;
    try { const owner = JSON.parse(await fs.readFile(path.join(this.singleton, 'owner.json'), 'utf8')); if (owner.token === this.token) { await fs.unlink(path.join(this.singleton, 'owner.json')); await fs.rmdir(this.singleton); } } catch (e) { if (e.code !== 'ENOENT') throw e; }
  }
  serial(fn) {
    const run = this.queue.then(async () => { if (this.closed || this.poisoned) fail('CLOSED', 'Supervisor closed or recovery required'); return fn(); });
    this.queue = run.catch(() => {}); return run;
  }
  status() { return clone(this.state); }
  async commit(next, detail) {
    try {
      this.state = await this.journal.append(next, detail);
      await this.project();
    } catch (e) { this.poisoned = true; throw e; }
  }
  async project() {
    await this.fault('projection.rename', { seq: this.state.seq });
    await atomic(path.join(this.runtime, 'records/state.json'), JSON.stringify(this.state, null, 2));
    const jsonDoc = (title, value) => `# ${title}\n\n\`\`\`json\n${JSON.stringify(value, null, 2)}\n\`\`\`\n`;
    await atomic(path.join(this.public, 'STATUS.md'), jsonDoc('Coordinator status', { seq: this.state.seq, goal: this.state.goal, paused: this.state.paused, reconciled: this.state.reconciled, workers: this.state.workers, tasks: this.state.tasks, reviewDebts: this.state.reviewDebts, quarantine: this.state.quarantine }));
    await atomic(path.join(this.public, 'OWNER.md'), jsonDoc('Owner requests and answers — generated index', { requests: this.state.ownerRequests, answers: this.state.ownerAnswers }));
    if (this.state.goal) await atomic(path.join(this.public, 'GOAL.md'), jsonDoc('Owner-adopted objective', this.state.goal));
    for (const t of Object.values(this.state.tasks)) await atomic(path.join(this.public, 'tasks', `${t.id}.md`), jsonDoc(t.title, t));
    for (const m of Object.values(this.state.messages)) await publish(path.join(this.public, 'inbox', m.to, `${m.id}.json`), JSON.stringify(m));
    for (const [id, r] of Object.entries(this.state.receipts)) { await this.fault('receipt.write', { id }); await publish(path.join(this.public, 'receipts', `${id}.json`), JSON.stringify(r)); }
    for (const [id, d] of Object.entries(this.state.decisions)) await publish(path.join(this.public, 'decisions', `${id}.md`), jsonDoc(id, d));
    for (const [id, a] of Object.entries(this.state.ownerAnswers)) await publish(path.join(this.public, 'owner/answers', `${id}.json`), JSON.stringify(a));
    for (const [id, q] of Object.entries(this.state.ownerRequests)) await atomic(path.join(this.public, 'owner/requests', `${id}.json`), JSON.stringify(q));
  }
  async request(r) { return this.serial(() => this.apply(r)); }
  async apply(r) {
    let signature;
    try { safeId(r.id); signature = digest(r); } catch (e) { return failure(e); }
    const existing = this.state.requests[r.id];
    if (existing) return existing.signature === signature ? clone(existing.response) : failure(Object.assign(new Error('Request ID reused with different payload'), { code: 'ID_REUSE' }));
    let reduced;
    try { reduced = reduce(this.state, r, { root: this.root, now: this.clock() }); }
    catch (e) {
      const response = failure(e); const next = clone(this.state); next.requests[r.id] = { signature, response };
      await this.commit(next, { op: 'request.refused', id: r.id }); return response;
    }
    if (['release', 'takeover', 'unlock'].includes(r.op)) {
      const t = this.state.tasks[r.task ?? r.data.task];
      if (t?.run && await this.probe(t.run) !== 'exited') return failure(Object.assign(new Error('Process tree not confirmed exited'), { code: 'PROCESS_UNCONFIRMED' }));
    }
    const response = { ok: true, value: reduced.value };
    reduced.state.requests[r.id] = { signature, response };
    if (r.op === 'claim' || r.op === 'takeover') {
      await this.fault('claim.grant', { request: r });
      await fs.mkdir(await contained(this.root, response.value.worktree), { recursive: true });
    }
    if (r.op === 'lock' || r.op === 'unlock') await this.fault('lock.grant', { request: r });
    await this.commit(reduced.state, { op: r.op, id: r.id }); return clone(response);
  }
  async probe(identity) {
    if (!identity) return 'exited';
    if (this.processStatus) return await this.processStatus(clone(identity));
    const managed = this.runs.get(identity.run);
    if (managed && !managed.finished) return 'alive';
    if (identity.status === 'exited') return 'exited';
    if (!identity.pid) return 'unknown';
    try { process.kill(identity.pid, 0); return 'unknown'; } catch (e) { return e.code === 'ESRCH' ? 'exited' : 'unknown'; }
  }
  async pump() {
    const dir = path.join(this.runtime, 'requests'); await fs.mkdir(dir, { recursive: true });
    for (const name of (await fs.readdir(dir)).filter(n => n.endsWith('.json')).sort()) {
      const result = path.join(this.runtime, 'responses', name); if (await exists(result)) continue;
      let response;
      try { const file = await contained(this.root, path.join(dir, name)); const bytes = await fs.readFile(file, 'utf8'); if (bytes.length > 1048576) fail('REQUEST_SIZE', 'Request too large'); const r = JSON.parse(bytes); if (`${safeId(r.id)}.json` !== name) fail('ID', 'Filename/request mismatch'); response = await this.request(r); }
      catch (e) { if (this.poisoned) throw e; response = failure(e); }
      await atomic(result, JSON.stringify(response));
    }
  }
  async reconcile() {
    const s = clone(this.state);
    for (const w of PROVIDERS) {
      const worker = s.workers[w]; if (!worker.run || worker.run.status === 'exited') continue;
      const status = await this.probe(worker.run); const t = s.tasks[worker.run.task];
      if (status === 'exited') { worker.run.status = 'exited'; worker.state = 'unavailable'; if (t?.generation === worker.run.generation && t.run) t.run.status = 'exited'; }
      else { worker.state = 'unavailable'; s.quarantine[`worker-${w}`] = `Previous managed process ${status}; reconciliation required`; }
    }
    for (const i of Object.values(s.integrations)) if (!['done','failed'].includes(i.state)) {
      s.quarantine[`integration-${i.id}`] = 'Interrupted integration requires Git/process reconciliation; candidate preserved';
      s.ownerRequests[`recover-${i.id}`] = { id: `recover-${i.id}`, body: s.quarantine[`integration-${i.id}`], tasks: [i.task] };
    }
    s.reconciled = true; await this.commit(s, { op: 'reconcile' });
  }
  async tick() {
    await this.pump();
    return this.serial(async () => {
      if (!this.state.reconciled) { await this.reconcile(); return this.status(); }
      if (this.state.paused || !this.state.goal || this.state.goal.complete || this.state.quarantine.runtime) return this.status();
      for (const w of PROVIDERS) {
        if (!this.adapters[w] || this.state.quarantine[`worker-${w}`]) continue;
        const worker = this.state.workers[w];
        if (worker.state === 'running' || worker.state === 'unavailable' || (worker.state === 'cooldown' && worker.retryAt > this.clock())) continue;
        let t = Object.values(this.state.tasks).find(t => t.owner === w && t.state === 'running' && t.version === this.state.goal.version);
        if (!t && !Object.values(this.state.claims).some(c => c.owner === w)) {
          const ready = Object.values(this.state.tasks).filter(t => t.state === 'ready' && t.excludedWorker !== w && t.goal === this.state.goal.id && t.version === this.state.goal.version && t.deps.every(d => this.state.tasks[d]?.state === 'done')).sort((a,b) => (b.priority ?? 0) - (a.priority ?? 0) || a.id.localeCompare(b.id))[0];
          if (ready) { await this.apply({ id: `auto-${randomUUID()}`, actor: w, goal: this.state.goal.id, version: this.state.goal.version, op: 'claim', data: { task: ready.id } }); t = this.state.tasks[ready.id]; }
        }
        const unread = Object.values(this.state.messages).filter(m => m.to === w && !this.state.receipts[m.id]);
        const planning = !Object.values(this.state.tasks).some(t => t.goal === this.state.goal.id && t.version === this.state.goal.version) && !this.state.goal.criteria.every(c => this.state.goal.evidence[c]?.accepted);
        const trigger = t ? `${t.id}-${t.generation}-${worker.launches}` : unread.length ? digest(unread) : planning ? `plan-${this.state.goal.id}-${this.state.goal.version}` : null;
        if (!trigger || (!t && worker.lastTrigger === trigger)) continue;
        await this.launch(w, t, trigger);
      }
      return this.status();
    });
  }
  async launch(w, task, trigger) {
    const adapter = this.adapters[w]; const runId = randomUUID();
    const runDir = path.join(this.runtime, 'logs', runId); await fs.mkdir(runDir, { recursive: true });
    const context = { actor: w, worker: w, goal: this.state.goal.id, version: this.state.goal.version, task: task?.id ?? null, attempt: task?.attempt ?? null, generation: task?.generation ?? null, worktree: task?.worktree ?? runDir, turn: runId, goalRecord: this.state.goal, taskRecord: task ?? null, messages: Object.values(this.state.messages).filter(m => m.to === w && !this.state.receipts[m.id]), decisions: this.state.decisions };
    await atomic(path.join(runDir, 'context.json'), JSON.stringify(context));
    const s = clone(this.state); const identity = { run: runId, worker: w, task: context.task, attempt: context.attempt, generation: context.generation, pid: null, status: 'starting' };
    s.workers[w].run = identity; s.workers[w].state = 'running'; s.workers[w].lastTrigger = trigger; s.workers[w].launches++; s.launches++;
    if (task) s.tasks[task.id].run = clone(identity);
    await this.commit(s, { op: 'launch.prepare', run: runId });
    const env = { PATH: process.env.PATH ?? '/usr/bin:/bin', TMPDIR: process.env.TMPDIR ?? '/tmp', ...adapter.env, DM_COORD_ROOT: this.root, DM_COORD_CLI: path.join(directory, 'coord.mjs'), DM_FAKE_WORKER: w, DM_FAKE_TURN_FILE: path.join(this.runtime, `fake-turn-${w}`), DM_ATTEMPT_WORKTREE: context.worktree, DM_COORD_CONTEXT: path.join(runDir, 'context.json') };
    let child;
    try { child = spawn(adapter.command, adapter.args ?? [], { cwd: context.worktree, env, stdio: ['ignore','pipe','pipe'], detached: process.platform !== 'win32' }); }
    catch (e) { await this.finish(w, identity, { code: null, error: e.message, stdout: '', stderr: '' }); return; }
    const managed = { child, identity, finished: false, stdout: '', stderr: '', bytes: 0, timeout: false, overflow: false, completion: null };
    this.runs.set(runId, managed);
    const kill = () => { try { if (process.platform !== 'win32' && child.pid) process.kill(-child.pid, 'SIGKILL'); else child.kill('SIGKILL'); } catch (e) { if (e.code !== 'ESRCH') throw e; } };
    managed.kill = kill;
    const timer = setTimeout(() => { managed.timeout = true; kill(); }, adapter.timeoutMs ?? 30000);
    for (const [stream, key] of [[child.stdout,'stdout'],[child.stderr,'stderr']]) stream.on('data', chunk => { managed.bytes += chunk.length; if (managed.bytes > (adapter.maxOutputBytes ?? 1048576)) { managed.overflow = true; kill(); } else managed[key] += chunk.toString(); });
    managed.completion = new Promise(resolve => {
      let error = null; child.on('error', e => { error = e.message; });
      child.on('close', async code => {
        clearTimeout(timer); managed.finished = true;
        // Kill any remaining descendants in this supervisor-created process group.
        kill();
        const output = { code, error, stdout: managed.stdout, stderr: managed.stderr, timeout: managed.timeout, overflow: managed.overflow };
        try { await atomic(path.join(runDir, 'result.json'), JSON.stringify(output)); await this.serial(() => this.finish(w, identity, output)); } catch (e) { managed.finishError = e; }
        resolve();
      });
    });
    const next = clone(this.state); const i = { ...identity, pid: child.pid ?? null, status: 'running' }; managed.identity = i; next.workers[w].run = i; if (task) next.tasks[task.id].run = clone(i); await this.commit(next, { op: 'launch.started', run: runId });
  }
  async finish(w, identity, output) {
    const s = clone(this.state); const worker = s.workers[w]; const t = identity.task ? s.tasks[identity.task] : null;
    if (worker.run?.run !== identity.run || (t && t.generation !== identity.generation)) return;
    worker.run.status = 'exited'; if (t?.run) t.run.status = 'exited';
    let outcome, result;
    if (/FAKE_AUTH_UNCERTAIN/.test(output.stderr)) outcome = 'auth_uncertain';
    else if (output.code === 75 && /FAKE_QUOTA_LIMIT/.test(output.stderr)) outcome = 'quota_limited';
    else if (output.code === 77 && /FAKE_PERMISSION_DENIED/.test(output.stderr)) outcome = 'permission_denied';
    else if (output.timeout) outcome = 'timeout';
    else if (output.error || output.code === 69) outcome = 'transport_error';
    else if (output.code !== 0) outcome = 'crashed';
    else {
      try {
        result = JSON.parse(output.stdout);
        if (!['yielded','review_requested','blocked','task_complete'].includes(result.status) || result.goal !== s.goal.id || result.task !== (identity.task ?? null) || result.attempt !== (identity.attempt ?? null) || result.generation !== (identity.generation ?? null) || !Array.isArray(result.messages_written) || !Array.isArray(result.evidence) || typeof result.next_action !== 'string') throw new Error('result schema/scope');
        outcome = 'completed';
      } catch { outcome = 'malformed_result'; }
    }
    worker.lastOutcome = outcome;
    if (outcome === 'completed') { worker.state = 'available'; worker.failures = 0; worker.quotaFailures = 0; if (t) { t.next_action = result.next_action; if (result.status === 'blocked') t.state = 'blocked_dependency'; if (result.status === 'task_complete' || result.status === 'review_requested') t.state = 'review'; } }
    else if (outcome === 'quota_limited') {
      worker.quotaFailures++; const retry = output.stderr.match(/retry_after_minutes=(\d+)/); worker.retryAt = this.clock() + (retry ? Number(retry[1]) : [15,30,60][Math.min(worker.quotaFailures - 1,2)]) * 60000;
      worker.state = worker.quotaFailures >= 3 ? 'unavailable' : 'cooldown';
    } else if (['malformed_result','transport_error','timeout'].includes(outcome)) { worker.failures = (worker.failures ?? 0) + 1; worker.state = worker.failures > 1 ? 'unavailable' : 'cooldown'; worker.retryAt = this.clock() + 1000; }
    else if (outcome === 'permission_denied') { worker.state = 'available'; if (t) t.state = 'blocked_owner'; const id = `permission-${identity.run}`; s.ownerRequests[id] = { id, body: output.stderr, tasks: t ? [t.id] : [] }; }
    else worker.state = 'unavailable';
    if (worker.state === 'unavailable') { const id = `availability-${identity.run}`; s.ownerRequests[id] = { id, body: `${w} unavailable: ${outcome}`, tasks: [] }; }
    await this.commit(s, { op: 'turn.finish', run: identity.run, outcome });
  }
  async drain() {
    while ([...this.runs.values()].some(r => !r.finished)) { await this.pump(); await delay(5); }
    await Promise.all([...this.runs.values()].map(r => r.completion)); await this.queue;
    for (const r of this.runs.values()) if (r.finishError) throw r.finishError;
    return this.status();
  }
  async integrate(options) { return integrateCandidate(this, options); }
  async close() {
    for (const r of this.runs.values()) if (!r.finished) r.kill();
    await Promise.all([...this.runs.values()].map(r => r.completion)); await this.queue;
    this.closed = true; await this.removeSingleton();
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2); const root = args[args.indexOf('--root') + 1]; const configFile = args[args.indexOf('--config') + 1];
  try {
    if (!args.includes('--root') || !args.includes('--config')) fail('USAGE', 'supervisor.mjs --root ROOT --config fake-config.json');
    const config = JSON.parse(await fs.readFile(configFile, 'utf8')); const s = await createSupervisor({ ...config, root }); let stopping = false;
    for (const sig of ['SIGTERM','SIGINT']) process.on(sig, () => { stopping = true; });
    while (!stopping) { await s.tick(); await delay(100); }
    await s.close();
  } catch (e) { process.stderr.write(`${e.code ?? 'ERROR'}: ${e.message}\n`); process.exitCode = 1; }
}
