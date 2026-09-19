import fs from 'node:fs/promises';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { Journal, atomic, publish, exists, clone, digest, fail, safeId, contained } from './storage.mjs';
import { initial, reduce, PROVIDERS, workerBusy, archiveAttempt } from './state.mjs';
import { integrateCandidate } from './integration.mjs';
import { inspectLauncher as inspectIdentity, sanitize, sanitizeOutput, prepareEnvironment, sessionKey } from './launcher.mjs';
import { killBestEffort } from './process.mjs';
import * as codexAdapter from './adapters/codex.mjs';
import * as claudeAdapter from './adapters/claude.mjs';
import { WORKER_SCHEMA, buildPrompt } from './adapters/common.mjs';

const directory = path.dirname(fileURLToPath(import.meta.url));
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
const failure = e => ({ ok: false, error: { code: e.code ?? 'ERROR', message: e.message } });

export async function createSupervisor(options) { const s = new Supervisor(options); await s.open(); return s; }
class Supervisor {
  constructor({ root, clock = Date.now, processStatus, fault = async () => {}, adapters = {}, solo = true, allowance = null, launcher = null }) {
    if (!path.isAbsolute(root)) fail('ROOT', 'Absolute root required');
    for (const [provider,adapter] of Object.entries(adapters)) {
      if(!PROVIDERS.includes(provider) || !['fake',provider].includes(adapter.kind)) fail('ADAPTER','Invalid provider adapter');
      if(adapter.kind!=='fake' && (!launcher || !['fixture','production'].includes(launcher.mode))) fail('REAL_WORKERS_DISABLED','REAL_WORKERS_DISABLED: explicit launcher mode required');
      if(adapter.kind!=='fake' && launcher?.mode==='fixture' && (typeof adapter.command!=='string' || !path.resolve(adapter.command).startsWith(path.resolve(root)+path.sep))) fail('REAL_WORKERS_DISABLED','REAL_WORKERS_DISABLED: fixture executables must be beneath the disposable root');
      if(adapter.kind!=='fake' && (!Number.isSafeInteger(adapter.timeoutMs) || adapter.timeoutMs<1 || adapter.timeoutMs>2147483647 || !Number.isSafeInteger(adapter.maxOutputBytes) || adapter.maxOutputBytes<1)) fail('PROVIDER_LIMITS','Provider timeoutMs (1..2147483647) and positive maxOutputBytes must be explicit integers');
      if(adapter.kind!=='fake' && (adapter.args || adapter.env)) fail('ADAPTER','Provider overrides are not allowed');
    }
    this.launcher=launcher;
    this.root = root; this.runtime = path.join(root, 'var/coordination'); this.public = path.join(root, 'dm/coordination');
    this.clock = clock; this.processStatus = processStatus; this.fault = fault; this.adapters = adapters; this.solo = solo; this.initialAllowance=allowance ?? {turnsPerWorker:20,windowMs:4*60*60*1000,minIntervalMs:0,provenance:'Bootstrap fake-only defaults'}; this.projectionCache=new Map();
    this.journal = new Journal(this.runtime, fault); this.state = initial(adapters); this.queue = Promise.resolve(); this.runs = new Map(); this.closed = false; this.poisoned = false; this.token = randomUUID();
  }
  async open() {
    await fs.mkdir(this.root, { recursive: true }); await fs.mkdir(this.runtime, { recursive: true });
    const singleton = path.join(this.runtime, 'supervisor.lock');
    this.reclaimedSingleton = await this.acquireSingleton(singleton);
    this.singleton = singleton;
    try {
      await atomic(path.join(singleton, 'owner.json'), JSON.stringify({ pid: process.pid, token: this.token }));
      if(this.launcher?.mode==='fixture') {
        const realRoot=await fs.realpath(this.root), temp=await fs.realpath(os.tmpdir());
        if(!realRoot.startsWith(temp+path.sep)) fail('FIXTURE_SCOPE','Fixture provider runs require a disposable system-temp root');
        for(const a of Object.values(this.adapters).filter(a=>a.kind!=='fake')) {
          const executable=await fs.realpath(await contained(this.root,a.command));
          if(!executable.endsWith('.mjs') || !(await fs.readFile(executable,'utf8')).startsWith('#!')) fail('FIXTURE_SCOPE','Fixture command must be an executable mjs script beneath the disposable root');
        }
      }
      const recovered = await this.journal.load();
      if (recovered) this.state = recovered;
      else if (await exists(path.join(this.public, 'STATUS.md'))) this.state.quarantine.runtime = 'Runtime missing with existing projections; operator reconciliation required';
      this.state.reconciled = false;
      await this.commit(this.state, { op: this.reclaimedSingleton ? 'singleton.stale-recovered' : 'open', recovered: !!recovered, previousOwner:this.reclaimedSingleton });
      if (!this.state.allowance && this.initialAllowance) {
        const a=this.initialAllowance; const r={id:`initial-allowance-${randomUUID()}`,actor:'owner',op:'allowance.set',data:{turnsPerWorker:a.turnsPerWorker,windowMs:a.windowMs,minIntervalMs:a.minIntervalMs??0,provenance:a.provenance ?? 'Explicit fake-test constructor allowance'}};
        // Initial injection is fake-only and can precede a goal.
        const result=await this.apply(r); if (!result.ok) fail(result.error.code,result.error.message);
      }
    } catch (e) { await this.removeSingleton(); throw e; }
  }
  async acquireSingleton(singleton) {
    try { await fs.mkdir(singleton); return null; } catch (e) { if (e.code !== 'EEXIST') throw e; }
    let previous, bytes;
    try { bytes=await fs.readFile(path.join(singleton,'owner.json'),'utf8'); previous=JSON.parse(bytes); } catch { fail('SINGLETON','Singleton owner incomplete; explicit reconciliation required'); }
    if (!Number.isSafeInteger(previous.pid) || previous.pid<=0 || typeof previous.token!=='string') fail('SINGLETON','Invalid singleton identity; fail closed');
    try { process.kill(previous.pid,0); fail('SINGLETON','Supervisor ownership is alive; refusing second instance'); }
    catch (e) { if (e.code !== 'ESRCH') { if (e.code==='SINGLETON') throw e; fail('SINGLETON','Supervisor liveness unknown'); } }
    // One claimant per old token. Retain this tombstone: it prevents a stale racing
    // contender from deleting a successor's lock. An interrupted reclamation fails closed.
    const marker=path.join(this.runtime,'singleton-reclaims',digest(previous));
    await fs.mkdir(path.dirname(marker),{recursive:true});
    try { await fs.mkdir(marker); } catch(e) { if(e.code==='EEXIST') fail('SINGLETON','Stale-owner reclamation already claimed; retry or reconcile interrupted reclamation'); throw e; }
    await atomic(path.join(marker,'claim.json'),JSON.stringify({pid:process.pid,token:this.token,previous}));
    if (await fs.readFile(path.join(singleton,'owner.json'),'utf8') !== bytes) fail('SINGLETON','Singleton changed during reclamation');
    await fs.rename(singleton,path.join(marker,'previous-lock'));
    try { await fs.mkdir(singleton); } catch(e) { if(e.code==='EEXIST') fail('SINGLETON','Another supervisor acquired ownership'); throw e; }
    return previous;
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
    const cached=async (file,body,immutable=false)=>{ if(this.projectionCache.get(file)===body) return; await (immutable ? publish : atomic)(file,body); this.projectionCache.set(file,body); };
    await cached(path.join(this.runtime, 'records/state.json'), JSON.stringify(this.state, null, 2));
    const jsonDoc = (title, value) => `# ${title}\n\n\`\`\`json\n${JSON.stringify(value, null, 2)}\n\`\`\`\n`;
    await cached(path.join(this.public, 'STATUS.md'), jsonDoc('Coordinator status', { seq: this.state.seq, goal: this.state.goal, paused: this.state.paused, reconciled: this.state.reconciled, workers: this.state.workers, tasks: this.state.tasks, reviewDebts: this.state.reviewDebts, allowance:this.state.allowance, pilot:this.state.pilot, launcher:this.state.launcher, quarantine: this.state.quarantine }));
    for (const provider of PROVIDERS) if (!this.state.launcher?.workers?.[provider]) { const file=path.join(this.runtime,'workers',`${provider}.json`); await fs.rm(file,{force:true}); this.projectionCache.delete(file); }
    for (const [provider,record] of Object.entries(this.state.launcher?.workers ?? {})) await cached(path.join(this.runtime,'workers',`${provider}.json`),JSON.stringify(record,null,2));
    await cached(path.join(this.public, 'OWNER.md'), jsonDoc('Owner requests and answers — generated index', { requests: this.state.ownerRequests, answers: this.state.ownerAnswers }));
    if (this.state.goal) await cached(path.join(this.public, 'GOAL.md'), jsonDoc('Owner-adopted objective', this.state.goal));
    for (const t of Object.values(this.state.tasks)) await cached(path.join(this.public, 'tasks', `${t.id}.md`), jsonDoc(t.title, t));
    for (const m of Object.values(this.state.messages)) await cached(path.join(this.public, 'inbox', m.to, `${m.id}.json`), JSON.stringify(m), true);
    for (const [id, r] of Object.entries(this.state.receipts)) { if (!this.projectionCache.has(path.join(this.public,'receipts',`${id}.json`))) await this.fault('receipt.write', { id }); await cached(path.join(this.public, 'receipts', `${id}.json`), JSON.stringify(r), true); }
    for (const [id, d] of Object.entries(this.state.decisions)) await cached(path.join(this.public, 'decisions', `${id}.md`), jsonDoc(id, d), true);
    for (const [id, a] of Object.entries(this.state.ownerAnswers)) await cached(path.join(this.public, 'owner/answers', `${id}.json`), JSON.stringify(a), true);
    for (const [id, q] of Object.entries(this.state.ownerRequests)) await cached(path.join(this.public, 'owner/requests', `${id}.json`), JSON.stringify(q));
  }
  async inspectLauncher(config, options = {}) {
    return this.serial(async () => {
      const next=clone(this.state); next.launcher ??= {workers:{}};
      if (!PROVIDERS.includes(config.provider)) fail('LAUNCHER_IDENTITY','Unknown provider');
      try {
        if (config.root !== this.root) fail('LAUNCHER_IDENTITY','Launcher root mismatch');
        if(path.resolve(config.worktree)!==path.resolve(this.root))await contained(this.root,config.worktree);
        const identity=await inspectIdentity(config,{...options,clock:this.clock});
        next.launcher.workers[config.provider]=identity;
        await this.commit(next,{op:'launcher.inspected',provider:config.provider,mode:identity.mode});
        return {ok:true,value:identity};
      } catch (e) {
        if(this.poisoned) throw e;
        delete next.launcher.workers[config.provider];
        const id=`launcher-${config.provider}`;
        // Do not persist arbitrary probe exceptions (which may contain credentials).
        const codes=['BILLING_FALLBACK','ENVIRONMENT','LAUNCHER_IDENTITY','AUTH_UNCERTAIN','MODEL_MISMATCH','MODEL_UNRESOLVED','LAUNCHER_CONFIG','LAUNCHER_PROBE_REQUIRED'];
        const code=codes.includes(e.code)?e.code:'LAUNCHER_PROBE_FAILED';
        const missing=String(e.message).match(/^Missing launcher (?:identity field|configuration): (provider|command|version|uid|root|worktree|model|configuredModel|authMode|configFingerprint|checkedAt|evidence)$/);
        const message=`${config.provider} launcher inspection refused: ${code}${missing ? `; missing ${missing[1]}` : ''}; verify capability evidence in the intended launcher`;
        next.ownerRequests[id]={id,body:message,tasks:[]};
        await this.commit(next,{op:'launcher.refused',provider:config.provider,code});
        return {ok:false,error:{code,message:sanitize(message)}};
      }
    });
  }
  async request(r) { return this.serial(() => this.apply(r)); }
  async apply(r) {
    let signature;
    try { safeId(r.id); signature = digest(r); } catch (e) { return failure(e); }
    const existing = this.state.requests[r.id];
    if (existing) return existing.signature === signature ? clone(existing.response) : failure(Object.assign(new Error('Request ID reused with different payload'), { code: 'ID_REUSE' }));
    let reduced;
    try {
      if (['release','takeover','unlock','task.adopt','task.cancel'].includes(r.op)) {
        const t=this.state.tasks[r.task ?? r.data?.task];
        if (t?.run && await this.probe(t.run)!=='exited') fail('PROCESS_UNCONFIRMED','Process tree not confirmed exited');
      }
      reduced = reduce(this.state, r, { root: this.root, now: this.clock() });
    } catch (e) {
      const response = failure(e); const next = clone(this.state); next.requests[r.id] = { signature, response };
      await this.commit(next, { op: 'request.refused', id: r.id }); return response;
    }
    if(['release','takeover','task.adopt','task.cancel'].includes(r.op)) {
      const old=this.state.tasks[r.task ?? r.data?.task];
      if(old?.owner) {
        delete reduced.state.quarantine[`worker-${old.owner}`];
        for(const [key,lock] of Object.entries(this.state.locks)) if(lock.task===old.id && !reduced.state.locks[key]) delete reduced.state.quarantine[key];
      }
    }
    const response = { ok: true, value: reduced.value };
    reduced.state.requests[r.id] = { signature, response };
    if (r.op === 'claim' || r.op === 'takeover') {
      try { await this.fault('claim.grant', { request: r }); } catch (e) { this.poisoned = true; throw e; }
      await fs.mkdir(await contained(this.root, response.value.worktree), { recursive: true });
    }
    if (r.op === 'lock' || r.op === 'unlock') {
      try { await this.fault('lock.grant', { request: r }); } catch (e) { this.poisoned = true; throw e; }
    }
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
  quarantineRun(s, t, worker, status) {
    const reason=`Managed process tree ${status}; cannot release or reassign ${t?.id ?? worker}`;
    s.quarantine[`worker-${worker}`]=reason;
    if(t) for(const [resource,lock] of Object.entries(s.locks)) if(lock.task===t.id) s.quarantine[resource]=reason;
    const id=`process-${t?.run?.run ?? worker}`;
    s.ownerRequests[id]={id,body:reason,tasks:[]};
  }
  markFailed(t, outcome) {
    if (!t) return;
    t.attemptState='failed'; t.state='blocked_dependency'; t.recovery={outcome};
    if(!t.history.some(h=>h.attempt===t.attempt)) t.history.push(clone({attempt:t.attempt,generation:t.generation,owner:t.owner,worktree:t.worktree,commit:t.commit,evidence:t.evidence,run:t.run,disposition:`failed-${outcome}`,endedAt:this.clock()}));
  }
  async recoverAttempts(s) {
    for(const t of Object.values(s.tasks)) {
      if(!s.claims[t.id]) continue;
      const worker=s.workers[t.owner];
      if(t.state==='integrating' || Object.values(s.locks).some(l=>l.task===t.id && l.integration)) continue;
      const failed=t.attemptState==='failed' || (worker.state==='unavailable' && t.state==='running');
      const needsProbe=failed || t.revisionPending || s.quarantine[`worker-${t.owner}`] || t.state==='blocked_owner';
      if(!needsProbe) continue;
      // A parked, never-launched claim has no process to probe or reconcile.
      if(!t.run && !failed && !t.revisionPending) continue;
      const status=t.run ? await this.probe(t.run) : 'exited';
      if(status!=='exited') { this.quarantineRun(s,t,t.owner,status); continue; }
      const owner=t.owner;
      if(t.run && worker.run && worker.run.run===t.run.run) delete s.quarantine[`worker-${owner}`];
      for(const [resource,lock] of Object.entries(s.locks)) if(lock.task===t.id) { delete s.locks[resource]; delete s.quarantine[resource]; }
      if(t.run) t.run.status='exited';
      if(t.run && worker.run && worker.run.run===t.run.run) worker.run.status='exited';
      if(t.revisionPending) { archiveAttempt(s,t,'goal-revision',this.clock()); t.revoked=true; t.state='blocked_dependency'; continue; }
      if(failed) {
        const outcome=t.recovery?.outcome ?? worker.lastOutcome ?? 'unavailable';
        archiveAttempt(s,t,`failed-${outcome}`,this.clock()); t.revoked=true; t.attemptState='failed'; t.state='ready'; t.preferWorker=PROVIDERS.find(w=>w!==owner && this.adapters[w] && s.workers[w].state==='available') ?? owner;
        // Failure loops are bounded at the attempt as well as by pilot allowance.
        if(t.history.filter(h=>String(h.disposition).startsWith('failed-')).length>=3) { t.state='blocked_owner'; const id=`repeated-failure-${t.id}`; s.ownerRequests[id]={id,body:'Three failed attempts; inspect before retrying this task.',tasks:[t.id]}; }
      }
    }
  }
  async reconcile() {
    const s = clone(this.state);
    for (const w of PROVIDERS) {
      const worker = s.workers[w]; if (!worker.run || worker.run.status === 'exited') continue;
      const status = await this.probe(worker.run); const t = s.tasks[worker.run.task];
      if (status === 'exited') { worker.run.status = 'exited'; worker.state = 'available'; if (t?.generation === worker.run.generation && t.run) { t.run.status='exited'; this.markFailed(t,'restart'); } }
      else this.quarantineRun(s,t,w,status);
    }
    await this.recoverAttempts(s);
    for (const i of Object.values(s.integrations)) if (!['done','failed'].includes(i.state)) {
      s.quarantine[`integration-${i.id}`] = 'Interrupted integration requires Git/process reconciliation; candidate preserved';
      s.ownerRequests[`recover-${i.id}`] = { id: `recover-${i.id}`, body: s.quarantine[`integration-${i.id}`], tasks: [i.task] };
    }
    s.reconciled = true; await this.commit(s, { op: 'reconcile' });
  }
  async allowanceAllows(w) {
    const a=this.state.allowance;
    if(!a) return false; // No launch without durable budget, even for fake workers.
    const elapsed=this.clock()-a.startAt;
    const reason=elapsed>=a.windowMs ? 'Pilot allowance window expired' : (a.used[w]>=a.turnsPerWorker ? `${w} turn allowance reached` : null);
    if(reason) {
      const id=`allowance-${a.revision}-${elapsed>=a.windowMs ? 'window' : w}`;
      if(!this.state.ownerRequests[id]) {const s=clone(this.state);s.ownerRequests[id]={id,body:reason+'; owner extension required.',tasks:[]};await this.commit(s,{op:'allowance.exhausted',worker:w});}
      return false;
    }
    return this.clock() >= (this.state.workers[w].nextLaunchAt ?? -Infinity);
  }
  async tick() {
    await this.pump();
    return this.serial(async () => {
      if (!this.state.reconciled) { await this.reconcile(); return this.status(); }
      const recovered=clone(this.state); await this.recoverAttempts(recovered); if(digest(recovered)!==digest(this.state)) await this.commit(recovered,{op:'attempts.recover'});
      if (this.state.paused || !this.state.goal || this.state.goal.complete || this.state.quarantine.runtime) return this.status();
      for (const w of PROVIDERS) {
        if (!this.adapters[w] || this.state.quarantine[`worker-${w}`]) continue;
        const worker = this.state.workers[w];
        if (worker.state === 'running' || worker.state === 'unavailable' || (worker.state === 'cooldown' && worker.retryAt > this.clock())) continue;
        if(!await this.allowanceAllows(w)) continue;
        let t = Object.values(this.state.tasks).find(t => t.owner === w && t.state === 'running' && t.version === this.state.goal.version);
        if (!t && !workerBusy(this.state,w)) {
          const ready = Object.values(this.state.tasks).filter(t => t.state === 'ready' && (!t.preferWorker || t.preferWorker===w || this.state.workers[t.preferWorker]?.state!=='available') && t.excludedWorker !== w && t.goal === this.state.goal.id && t.version === this.state.goal.version && t.deps.every(d => this.state.tasks[d]?.state === 'done')).sort((a,b) => (b.priority ?? 0) - (a.priority ?? 0) || a.id.localeCompare(b.id))[0];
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
  async prepareProvider(w, context, runDir) {
    const adapter=this.adapters[w], launch=this.launcher;
    const pilot=this.state.pilot, budget=this.state.allowance;
    if(!pilot || pilot.goal!==context.goal || pilot.version!==context.version || budget?.pilot!==pilot.id) fail('PILOT_REQUIRED','Current owner pilot selection and its durable allowance required');
    const environment=prepareEnvironment(launch.environment);
    const config={provider:w,command:adapter.command,model:adapter.model,root:this.root,worktree:context.worktree,environment,mode:launch.mode};
    const record=await inspectIdentity(config,{probe:launch.mode==='fixture'?launch.probe:undefined,clock:this.clock});
    if(launch.mode==='production') fail('RA2_REQUIRED','Reviewed task worktree, cooperative pause and mailbox checkpoint gates are not implemented');
    const key=sessionKey(w,context), previous=this.state.sessions?.[key];
    if(previous && (previous.launcherVersion!==record.version || ['configFingerprint','model','command','worktree','mode'].some(field=>previous[field]!==record[field]))) fail('SESSION_IDENTITY','Recorded session launcher configuration changed');
    const provider=w==='codex'?codexAdapter:claudeAdapter;
    const schemaPath=path.join(runDir,'worker-schema.json');
    await atomic(schemaPath,JSON.stringify(WORKER_SCHEMA));
    const prompt=buildPrompt(context);
    const invocation=provider.buildInvocation({command:adapter.command,model:record.model,prompt,cwd:context.worktree,context,session:previous,schemaPath,promptTransport:'stdin'});
    const fixture=launch.fixtureEnv?.[w]??{};
    for(const [name,value] of Object.entries(fixture)) {
      if(!['DM_FAKE_CLI_FIXTURE','DM_FAKE_CLI_TURN_FILE','DM_FAKE_CLI_DUMP'].includes(name) || typeof value!=='string') fail('FIXTURE_SCOPE','Invalid fixture environment');
      await contained(this.root,value);environment[name]=value;
    }
    return {invocation,environment,record,key,expectedSession:previous?.id??null};
  }
  async refuseLaunch(w,task,error) {
    const s=clone(this.state);
    const allowed=['PILOT_REQUIRED','BILLING_FALLBACK','ENVIRONMENT','LAUNCHER_IDENTITY','AUTH_UNCERTAIN','MODEL_MISMATCH','MODEL_UNRESOLVED','LAUNCHER_CONFIG','LAUNCHER_PROBE_REQUIRED','LAUNCHER_PROBE_FAILED','RA2_REQUIRED','SESSION_IDENTITY','FIXTURE_SCOPE','PATH_SCOPE'];
    const code=allowed.includes(error.code)?error.code:'LAUNCHER_PROBE_FAILED';
    const id=`launch-${w}-${task?.id??'planning'}-${code}`;
    const body=`${w} launch refused before reservation: ${code}`;
    if(!task)s.workers[w].state='unavailable';
    if(task) {const t=s.tasks[task.id];if(t.state!=='blocked_owner')t.beforeOwner=t.state;t.state='blocked_owner';}
    s.launcher??={workers:{}};delete s.launcher.workers[w];
    s.ownerRequests[id]={id,body,tasks:task?[task.id]:[]};
    if(digest(s)!==digest(this.state))await this.commit(s,{op:'launch.refused',worker:w,code});
  }
  async launch(w, task, trigger) {
    const adapter = this.adapters[w]; const runId = randomUUID();
    const runDir = path.join(this.runtime, 'logs', runId); await fs.mkdir(runDir, { recursive: true });
    const context = { actor: w, worker: w, goal: this.state.goal.id, version: this.state.goal.version, task: task?.id ?? null, attempt: task?.attempt ?? null, generation: task?.generation ?? null, worktree: task?.worktree ?? runDir, turn: runId, goalRecord: this.state.goal, taskRecord: task ?? null, messages: Object.values(this.state.messages).filter(m => m.to === w && !this.state.receipts[m.id]), decisions: this.state.decisions };
    let prepared=null;
    if(adapter.kind!=='fake') {
      try {prepared=await this.prepareProvider(w,context,runDir);} catch(error) {await this.refuseLaunch(w,task,error);return;}
    }
    await atomic(path.join(runDir, 'context.json'), JSON.stringify(adapter.kind==='fake'?context:sanitize(context)));
    const s = clone(this.state); const identity = { run: runId, worker: w, goal:context.goal, version:context.version, task: context.task, attempt: context.attempt, generation: context.generation, pid: null, status: 'starting' };
    if(prepared) {identity.launcher=prepared.record;identity.sessionKey=prepared.key;identity.expectedSession=prepared.expectedSession; s.launcher??={workers:{}};s.launcher.workers[w]=prepared.record;}
    s.workers[w].run = identity; s.workers[w].state = 'running'; s.workers[w].lastTrigger = trigger; s.workers[w].launches++; s.workers[w].nextLaunchAt=this.clock()+(s.allowance?.minIntervalMs ?? 0); if(s.allowance) s.allowance.used[w]++; s.launches++;
    if (task) s.tasks[task.id].run = clone(identity);
    await this.commit(s, { op: 'launch.prepare', run: runId });
    try {await this.fault('launch.reserved',{run:runId,worker:w});} catch(e) {this.poisoned=true;throw e;}
    const env = { ...(prepared?prepared.environment:{PATH: process.env.PATH ?? '/usr/bin:/bin', TMPDIR: process.env.TMPDIR ?? '/tmp', ...adapter.env}), DM_COORD_ROOT: this.root, DM_COORD_CLI: path.join(directory, 'coord.mjs'), DM_FAKE_WORKER: w, DM_FAKE_TURN_FILE: path.join(this.runtime, `fake-turn-${w}`), DM_ATTEMPT_WORKTREE: context.worktree, DM_COORD_CONTEXT: path.join(runDir, 'context.json') };
    let child;
    try { child = spawn(prepared?.invocation.command??adapter.command, prepared?.invocation.args??adapter.args??[], { cwd: context.worktree, env, stdio: [prepared?'pipe':'ignore','pipe','pipe'], detached: process.platform !== 'win32' }); }
    catch (e) { const output={code:null,error:prepared?'Provider spawn failed':e.message,stdout:'',stderr:''};await atomic(path.join(runDir,'result.json'),JSON.stringify(output));await this.finish(w,identity,output);return; }
    const managed = { child, identity, finished: false, stdout: '', stderr: '', bytes: 0, timeout: false, overflow: false, completion: null };
    this.runs.set(runId, managed);
    if(prepared) {child.stdin.on('error',()=>{managed.inputError=true;});child.stdin.end(prepared.invocation.input);}
    const kill = () => killBestEffort(child);
    managed.kill = kill;
    const timer = setTimeout(() => { managed.timeout = true; kill(); }, adapter.kind==='fake' ? (adapter.timeoutMs ?? 30000) : adapter.timeoutMs);
    for (const [stream, key] of [[child.stdout,'stdout'],[child.stderr,'stderr']]) stream.on('data', chunk => { managed.bytes += chunk.length; if (managed.bytes > (adapter.kind==='fake' ? (adapter.maxOutputBytes ?? 1048576) : adapter.maxOutputBytes)) { managed.overflow = true; kill(); } else managed[key] += chunk.toString(); });
    managed.completion = new Promise(resolve => {
      let error = null; child.on('error', e => { error = e.message; });
      child.on('close', async code => {
        clearTimeout(timer); managed.finished = true;
        // Kill any remaining descendants in this supervisor-created process group.
        kill();
        const raw = { code, error:error??(managed.inputError?'stdin delivery failed':null), stdout: managed.stdout, stderr: managed.stderr, timeout: managed.timeout, overflow: managed.overflow,bytes:managed.bytes };
        // Raw supplied environment, not prepareEnvironment's allowlisted result.
        // Optional in-memory values for redaction; never forwarded or persisted.
        const omittedEnvironmentValues=Object.entries(this.launcher?.environment??{}).filter(([key])=>/KEY|TOKEN|SECRET|PASSWORD/i.test(key)).map(([,value])=>value);
        const output=prepared?sanitizeOutput(raw,omittedEnvironmentValues):raw;
        if(prepared) {managed.stdout='';managed.stderr='';}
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
    if(identity.version !== s.goal?.version || identity.goal !== s.goal?.id) { worker.state='available'; worker.lastOutcome='stale_goal'; await this.commit(s,{op:'turn.stale-goal',run:identity.run}); return; }
    let outcome, result;
    if (identity.launcher) {
      const normalized=(w==='codex'?codexAdapter:claudeAdapter).normalize(output,identity);
      outcome=normalized.outcome;result=normalized.result;
      if(normalized.denials)output.stderr=JSON.stringify(sanitize(normalized.denials));
      if(normalized.sessionId) {
        s.sessions??={};s.sessionOwners??={};
        const key=identity.sessionKey,oldOwner=s.sessionOwners[normalized.sessionId];
        if((oldOwner && oldOwner!==key) || (identity.expectedSession && identity.expectedSession!==normalized.sessionId)) {outcome='malformed_result';result=null;}
        else {s.sessions[key]={...identity.launcher,launcherVersion:identity.launcher.version,id:normalized.sessionId,provider:w,goal:identity.goal,version:identity.version,task:identity.task,attempt:identity.attempt,generation:identity.generation};s.sessionOwners[normalized.sessionId]=key;}
      }
    }
    else if (/FAKE_AUTH_UNCERTAIN/.test(output.stderr)) outcome = 'auth_uncertain';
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
    if (outcome === 'completed') {
      worker.state='available'; worker.quotaFailures=0;
      if(t) { t.failures=0; t.next_action=result.next_action; if(result.status==='blocked') t.state='blocked_dependency'; if(['task_complete','review_requested'].includes(result.status)) t.state='review'; }
      else if(worker.lastTrigger?.startsWith('plan-') && !Object.values(s.tasks).some(task=>task.goal===s.goal.id && task.version===s.goal.version)) {
        const id=`planning-${s.goal.id}-${s.goal.version}`;s.ownerRequests[id]={id,body:'Planning turn produced no tasks; clarify the objective or submit a task plan before retrying.',tasks:[]};
      }
    } else if(outcome==='quota_limited') {
      worker.quotaFailures++; const retry=output.stderr.match(/retry_after_minutes=(\d+)/);
      worker.retryAt=this.clock()+(retry ? Number(retry[1]) : [15,30,60][Math.min(worker.quotaFailures-1,2)])*60000;
      worker.state=worker.quotaFailures>=3 ? 'unavailable' : 'cooldown';
      if(worker.state==='unavailable') this.markFailed(t,outcome);
    } else if(['malformed_result','transport_error','timeout'].includes(outcome)) {
      if(t) t.failures=(t.failures??0)+1;
      else worker.contextFailures=(worker.contextFailures??0)+1;
      if((t?.failures ?? worker.contextFailures)>1) { this.markFailed(t,outcome);worker.state='available'; }
      else { worker.state='cooldown';worker.retryAt=this.clock()+1000; }
    } else if(outcome==='permission_denied') {
      worker.state='available';if(t) {t.beforeOwner=t.state;t.state='blocked_owner';}
      const id=`permission-${identity.run}`;s.ownerRequests[id]={id,body:output.stderr,tasks:t?[t.id]:[]};
    } else if(outcome==='crashed') {worker.state='available';this.markFailed(t,outcome);}
    else {worker.state='unavailable';this.markFailed(t,outcome);}
    if(t && (t.attemptState==='failed' || t.state==='blocked_owner')) {
      const processState=await this.probe(t.run);
      if(processState!=='exited') this.quarantineRun(s,t,w,processState);
      else if(t.state==='blocked_owner') for(const [key,lock] of Object.entries(s.locks)) if(lock.task===t.id) delete s.locks[key];
    }
    if(worker.state==='unavailable') { const id=`availability-${identity.run}`;s.ownerRequests[id]={id,body:`${w} unavailable: ${outcome}`,tasks:[]}; }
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
