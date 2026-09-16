// Test harness for the coordinator acceptance suite. Binds to tools/coordination/README.md ("Test entry point").
// Implementation directory: DM_COORD_IMPL, else ../../tools/coordination relative to this file.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
export const IMPL_DIR = process.env.DM_COORD_IMPL ? path.resolve(process.env.DM_COORD_IMPL) : path.resolve(here, '../../tools/coordination');
export const FAKE = path.join(here, 'fakes', 'worker.mjs');
export const SCENARIOS = path.join(here, 'scenarios');

let implPromise;
export function loadImpl() {
  implPromise ??= import(pathToFileURL(path.join(IMPL_DIR, 'supervisor.mjs')).href);
  return implPromise;
}

export function makeClock(startMs = Date.UTC(2026, 8, 15)) {
  let now = startMs;
  return { fn: () => now, now: () => now, advanceMinutes: (m) => { now += m * 60_000; }, advanceMs: (ms) => { now += ms; } };
}

export function readScenario(id) {
  return JSON.parse(fs.readFileSync(path.join(SCENARIOS, `${id}.json`), 'utf8'));
}

/** Opens a scenario: fresh temp root, fake adapters for every scripted worker, injectable clock/process table/faults. */
export async function openScenario(id, options = {}) {
  const { createSupervisor } = await loadImpl();
  const scenario = readScenario(id);
  const scenarioPath = path.join(SCENARIOS, `${id}.json`);
  const root = fs.mkdtempSync(path.join(os.tmpdir(), `dm-coord-${id}-`));
  const clock = makeClock();
  const processes = new Map();            // worker -> alive | exited | unknown
  const faults = [...(scenario.faults ?? [])];
  const faultCalls = {};
  const faultLog = [];
  const hooks = [];                       // ctx.onFault(name, fn): run fn when the boundary is reached (test-side race injection)
  const fault = async (name, detail) => {
    faultCalls[name] = (faultCalls[name] ?? 0) + 1;
    faultLog.push({ name, call: faultCalls[name], detail });
    for (const h of hooks) if (h.name === name) await h.fn(detail);
    for (const f of faults) {
      if (f.at === name && (f.onCall ?? 1) === faultCalls[name] && !f.fired) { f.fired = true; throw new Error(`injected fault at ${name}`); }
    }
  };
  const adapters = {};
  for (const w of Object.keys(scenario.workers ?? {})) {
    adapters[w] = {
      kind: 'fake', command: process.execPath, args: [FAKE],
      env: { DM_FAKE_SCENARIO: scenarioPath, DM_FAKE_WORKER: w, DM_FAKE_TURN_FILE: path.join(root, `turn-${w}`) },
      timeoutMs: scenario.config?.turnTimeoutMs ?? 5_000, maxOutputBytes: 1 << 20,
      ...(scenario.adapters?.[w] ?? {}),
    };
  }
  const solo = options.solo ?? scenario.config?.solo ?? true;
  const open = () => createSupervisor({
    root, clock: clock.fn, adapters, solo, fault,
    processStatus: async (identity) => processes.get(identity?.worker) ?? processes.get('*') ?? 'exited',
  });
  const ctx = {
    id, scenario, root, clock, processes, faults, faultLog, faultCalls,
    onFault(name, fn) { hooks.push({ name, fn }); },
    /** Arms a crash at the NEXT call of `name`, regardless of how many calls setup already made (CT3). */
    armNext(name) { faults.push({ at: name, onCall: (faultCalls[name] ?? 0) + 1 }); },
    s: await open(),
    seq: 0,
    nextId(prefix = 'H') { ctx.seq += 1; return `${prefix}-${ctx.seq}`; },
    async owner(op, data, extra = {}) {
      const goal = ctx.s.status().goal;
      const env = { id: ctx.nextId('O'), actor: 'owner', op, data, ...extra };
      if (goal && !('goal' in extra) && !['goal.set', 'pause', 'resume', 'worker.available'].includes(op)) { env.goal = goal.id; env.version = goal.version; }
      return ctx.s.request(env);
    },
    async setup() {
      const g = scenario.goal ?? { id: 'G1', criteria: ['c1'] };
      const r = await ctx.s.request({ id: ctx.nextId('O'), actor: 'owner', op: 'goal.set', data: { id: g.id, criteria: g.criteria, provenance: `scenario ${id}` } });
      if (!r.ok) throw new Error(`goal.set failed: ${JSON.stringify(r.error)}`);
      const proposer = scenario.config?.proposer ?? Object.keys(scenario.workers ?? {})[0] ?? 'codex';
      for (const t of scenario.tasks ?? []) {
        const pr = await ctx.s.request({ id: ctx.nextId('P'), actor: proposer, goal: g.id, version: 1, op: 'task.propose',
          data: { id: t.id, title: t.title ?? t.id, tier: t.tier ?? 'B', impact: t.impact ?? 'documentation', deps: t.deps ?? [], criteria: t.criteria ?? ['check'], requiredChecks: t.requiredChecks ?? ['unit'] } });
        if (!pr.ok && !t.expectRejected) throw new Error(`task.propose ${t.id} failed: ${JSON.stringify(pr.error)}`);
      }
      if (scenario.allowance) {         // CT1: the implementation never reads scenario JSON; the owner records the allowance
        const a = scenario.allowance;
        const budget = await ctx.owner('allowance.set', { turnsPerWorker: a.turnsPerWorker, windowMs: a.windowMinutes * 60_000, minIntervalMs: a.minIntervalMinutes * 60_000, provenance: `scenario ${id} owner allowance` });
        if (!budget.ok) throw new Error(`allowance.set failed: ${JSON.stringify(budget.error)}`);
      }
      await ctx.s.tick();   // reconciliation-only pass required after a fresh open
      return ctx;
    },
    async round(n = 1) { for (let i = 0; i < n; i++) { await ctx.s.tick(); await ctx.s.drain(); } return ctx.s.status(); },
    async advance(minutes) { clock.advanceMinutes(minutes); return ctx.s.status(); },
    async reopen() {
      try { await ctx.s.close(); } catch { /* crashed supervisors may already be unusable */ }
      ctx.s = await open();
      await ctx.s.tick(); // reconciliation-only
      return ctx.s;
    },
    fakeLog(worker) {
      const f = path.join(root, 'fake-log', `${worker}.jsonl`);
      if (!fs.existsSync(f)) return [];
      return fs.readFileSync(f, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l));
    },
    turnCount(worker) { return ctx.fakeLog(worker).filter((e) => e.event === 'start').length; },
    async claimAs(worker, task, extra = {}) {
      const goal = ctx.s.status().goal;
      return ctx.s.request({ id: extra.id ?? ctx.nextId(`C-${worker}`), actor: worker, goal: goal.id, version: goal.version, op: 'claim', data: { task }, ...extra.envelope });
    },
    /** Attempt-scoped request as the worker currently holding `task` (or explicit scope). */
    async attemptRequest(worker, task, op, data = {}, scope = {}) {
      const st = ctx.s.status();
      const c = st.claims?.[task] ?? {};
      return ctx.s.request({ id: ctx.nextId(`A-${worker}`), actor: worker, goal: st.goal.id, version: st.goal.version, op, data,
        task, attempt: scope.attempt ?? c.attempt, generation: scope.generation ?? c.generation });
    },
    async takeoverAs(worker, task) {
      const st = ctx.s.status();
      return ctx.s.request({ id: ctx.nextId(`TK-${worker}`), actor: worker, goal: st.goal.id, version: st.goal.version, op: 'takeover', data: { task } });
    },
    /** Invariants every consistent state must satisfy. Returns a list of violations. */
    invariants() {
      const st = ctx.s.status(); const v = [];
      for (const [id, t] of Object.entries(st.tasks ?? {})) {
        const claimed = Boolean(st.claims?.[id]);
        if (t.state === 'running' && !claimed) v.push(`${id} running without claim`);
        if (claimed && !['running', 'review', 'integrating', 'blocked_owner', 'blocked_dependency'].includes(t.state)) v.push(`${id} claimed in state ${t.state}`);
        if (claimed && st.claims[id].owner !== t.owner) v.push(`${id} claim owner ${st.claims[id].owner} != task owner ${t.owner}`);
      }
      const msgIds = new Set(asList(st.messages).map((m) => m.id));
      for (const r of asList(st.receipts)) if (!msgIds.has(r.message ?? r.messageId)) v.push(`receipt for unknown message ${r.message ?? r.messageId}`);
      for (const [res, l] of Object.entries(st.locks ?? {})) { const holder = l.owner ?? l.worker; if (holder && !st.claims?.[l.task]) v.push(`lock ${res} held by ${holder} for unclaimed task ${l.task}`); }
      return v;
    },
    async proposeAs(worker, t) {
      const goal = ctx.s.status().goal;
      return ctx.s.request({ id: ctx.nextId(`P-${worker}`), actor: worker, goal: goal.id, version: goal.version, op: 'task.propose',
        data: { id: t.id, title: t.title ?? t.id, tier: t.tier ?? 'B', impact: t.impact ?? 'documentation', deps: t.deps ?? [], criteria: t.criteria ?? ['check'], requiredChecks: t.requiredChecks ?? ['unit'] } });
    },
    journalPath() { return path.join(root, 'var', 'coordination', 'journal', 'events.jsonl'); },
    projectionDir() { return path.join(root, 'dm', 'coordination'); },
    async cleanup() { try { await ctx.s.close(); } catch { /* ignore */ } if (!process.env.DM_COORD_KEEP) fs.rmSync(root, { recursive: true, force: true }); },
  };
  return ctx;
}

// ---- shape-tolerant accessors over status() ----
export function asList(x) { if (!x) return []; return Array.isArray(x) ? x : Object.values(x); }
/** Current attempt(s) of a task: the live claim, if any. Shape observed: state.claims[task] = {owner, attempt, generation, worktree}. */
export function attemptsOf(state, task) {
  const c = state.claims?.[task];
  if (c && !Array.isArray(c) && typeof c === 'object' && ('owner' in c || 'attempt' in c)) return [{ task, ...c }];
  if (Array.isArray(c)) return c;
  const t = taskOf(state, task);
  return asList(t?.attempts);
}
/** True when the task records a failed attempt (in its history or current state). */
export function attemptFailed(state, task) {
  const t = taskOf(state, task);
  if (!t) return false;
  if (/fail|abort/i.test(String(t.state ?? ''))) return true;
  return asList(t.history).some((h) => /fail|abort/i.test(JSON.stringify(h)));
}
/** Worktree of a task's attempt N (current or historical). */
export function worktreeOf(state, task, attempt) {
  const t = taskOf(state, task);
  if (!t) return undefined;
  if (attempt === undefined || t.attempt === attempt) return t.worktree ?? state.claims?.[task]?.worktree;
  const h = asList(t.history).find((x) => x.attempt === attempt);
  return h?.worktree;
}
export function taskOf(state, task) { return state.tasks?.[task] ?? asList(state.tasks).find((x) => x.id === task); }
export function workerOf(state, w) { return state.workers?.[w] ?? asList(state.workers).find((x) => x.id === w || x.name === w); }
export function workerState(state, w) { const x = workerOf(state, w); return x?.state ?? x?.status ?? x?.availability; }
export function messagesOf(state, id) { return asList(state.messages).filter((m) => m.id === id); }
export function receiptsOf(state, id) { return asList(state.receipts).filter((r) => r.message === id || r.messageId === id); }
export function stepResponses(log, op) { return log.filter((e) => e.event === 'step' && e.op === op).map((e) => e.response); }
export function isFailed(attempt) { const s = String(attempt?.state ?? attempt?.status ?? '').toLowerCase(); return /fail|abort|revok/.test(s); }

// ---- throwaway Git repositories for the candidate-integration seam ----
import { spawnSync } from 'node:child_process';
export function git(repo, args, opts = {}) {
  const r = spawnSync('git', args, { cwd: repo, encoding: 'utf8', env: { ...process.env, GIT_AUTHOR_NAME: 'test', GIT_AUTHOR_EMAIL: 't@example.invalid', GIT_COMMITTER_NAME: 'test', GIT_COMMITTER_EMAIL: 't@example.invalid' } });
  if (r.status !== 0 && !opts.allowFail) throw new Error(`git ${args.join(' ')} failed: ${r.stderr}`);
  return r.stdout.trim();
}
/** Creates <root>/repo with a main branch, one base commit, and returns helpers. */
export function makeRepo(root, name = 'repo') {
  const repo = path.join(root, name);
  fs.mkdirSync(repo, { recursive: true });
  git(repo, ['init', '-q', '-b', 'main']);
  fs.writeFileSync(path.join(repo, 'README.md'), 'base\n');
  fs.mkdirSync(path.join(repo, 'dm', 'coordination'), { recursive: true });
  fs.writeFileSync(path.join(repo, 'dm', 'coordination', 'POLICY.md'), 'policy\n');
  git(repo, ['add', '-A']); git(repo, ['commit', '-q', '-m', 'base']);
  const head = () => git(repo, ['rev-parse', 'main']);
  /** Creates branch `name` from main with one commit writing `files` ({path: content}). Returns the commit sha. Leaves main checked out. */
  const branch = (bname, files, message = `work on ${bname}`) => {
    git(repo, ['checkout', '-q', '-b', bname, 'main']);
    for (const [p, c] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(repo, p)), { recursive: true }); fs.writeFileSync(path.join(repo, p), c); }
    git(repo, ['add', '-A']); git(repo, ['commit', '-q', '-m', message]);
    const sha = git(repo, ['rev-parse', 'HEAD']);
    git(repo, ['checkout', '-q', 'main']);
    return sha;
  };
  const commitOnMain = (files, message = 'main moved') => {
    for (const [p, c] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(repo, p)), { recursive: true }); fs.writeFileSync(path.join(repo, p), c); }
    git(repo, ['add', '-A']); git(repo, ['commit', '-q', '-m', message]);
    return head();
  };
  const changedPaths = (sha) => git(repo, ['diff', '--name-only', 'main', sha]).split('\n').filter(Boolean);
  return { repo, head, branch, commitOnMain, changedPaths };
}
export const CHECK_PASS = { name: 'unit', command: process.execPath, args: ['-e', 'process.exit(0)'] };
export const CHECK_FAIL = { name: 'unit', command: process.execPath, args: ['-e', 'process.exit(1)'] };
/** Full review-then-integrate flow for `task` held by `author`, reviewed and integrated by `reviewer`. */
export async function reviewAndIntegrate(ctx, { task, author, reviewer, repo, branchName, sha, paths, impact = 'documentation', approved = true, checks = [CHECK_PASS], skipReview = false }) {
  const rq = await ctx.attemptRequest(author, task, 'review.request', { commit: sha, paths, impact });
  if (!rq.ok) return { rq };
  let rv = null;
  if (!skipReview) { rv = await ctx.attemptRequest(reviewer, task, 'review', { commit: sha, approved }); if (!rv.ok) return { rq, rv }; }
  const st = ctx.s.status(); const c = st.claims[task];
  let integ;
  try { integ = await ctx.s.integrate({ actor: reviewer, task, attempt: c.attempt, generation: c.generation, goal: st.goal.id, version: st.goal.version, repo, branch: branchName, checks }); }
  catch (e) { integ = { ok: false, error: { code: 'THREW', message: String(e) } }; }
  return { rq, rv, integ };
}
