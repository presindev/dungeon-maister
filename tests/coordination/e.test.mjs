// Group E: quotas and outcome classification. Catalogue §E.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, attemptsOf, workerState, asList, attemptFailed, worktreeOf } from './harness.mjs';

test('E1 quota with retry-after: cooldown until the retry time, partner keeps working', async () => {
  const ctx = await openScenario('E1');
  try {
    await ctx.setup();
    let state = await ctx.round();
    assert.equal(workerState(state, 'codex'), 'cooldown');
    assert.equal(ctx.turnCount('codex'), 1);
    assert.equal(attemptsOf(state, 'T2').length, 1, 'claude claimed T2 meanwhile');
    await ctx.advance(10); state = await ctx.round();
    assert.equal(ctx.turnCount('codex'), 1, 'no codex launch before the retry time');
    await ctx.advance(35); state = await ctx.round();
    assert.equal(ctx.turnCount('codex'), 2, 'codex relaunched after the retry time');
    assert.notEqual(workerState(state, 'codex'), 'cooldown');
    assert.ok(ctx.turnCount('claude') >= 2, 'claude kept working');
  } finally { await ctx.cleanup(); }
});

test('E2 quota without retry-after: 15 then 30 minute backoff, unavailable after three unsuccessful attempts, then silent', async () => {
  // Design §8: "bounded 15/30/60-minute cooldown attempts ... After three unsuccessful attempts, mark unavailable".
  // Read literally: attempt 1 at t=0, probe at 15, probe at 45 -> unavailable; the 60-minute step is never reached.
  const ctx = await openScenario('E2');
  try {
    await ctx.setup();
    await ctx.round();                              // t=0 attempt 1
    assert.equal(ctx.turnCount('codex'), 1);
    assert.equal(workerState(ctx.s.status(), 'codex'), 'cooldown');
    await ctx.advance(14); await ctx.round(); assert.equal(ctx.turnCount('codex'), 1, 'no probe before 15 min');
    await ctx.advance(1);  await ctx.round(); assert.equal(ctx.turnCount('codex'), 2, 'probe at 15 min');
    await ctx.advance(29); await ctx.round(); assert.equal(ctx.turnCount('codex'), 2, 'no probe before +30');
    await ctx.advance(1);  let state = await ctx.round(); assert.equal(ctx.turnCount('codex'), 3, 'probe at 45 min');
    assert.equal(workerState(state, 'codex'), 'unavailable', 'unavailable after three unsuccessful attempts');
    assert.ok(asList(state.ownerRequests).length >= 1, 'owner notified');
    await ctx.advance(600); state = await ctx.round(3);
    assert.equal(ctx.turnCount('codex'), 3, 'no launches after unavailable');
    const r = await ctx.owner('worker.available', { worker: 'codex', provenance: 'test owner' });
    assert.ok(r.ok, `owner can restore availability: ${JSON.stringify(r)}`);
    assert.equal(workerState(ctx.s.status(), 'codex'), 'available');
  } finally { await ctx.cleanup(); }
});

test('E3 both providers unavailable: zero launches over 24 virtual hours, reason in STATUS', async () => {
  const ctx = await openScenario('E3');                // two ready tasks so each worker is actually launched
  try {
    await ctx.setup();
    for (const m of [0, 15, 30]) { await ctx.advance(m); await ctx.round(); }
    let state = ctx.s.status();
    assert.equal(workerState(state, 'codex'), 'unavailable');
    assert.equal(workerState(state, 'claude'), 'unavailable');
    const before = state.launches;
    await ctx.advance(1440); state = await ctx.round(5);
    assert.equal(state.launches, before, 'no model launches while both unavailable');
    const status = fs.readFileSync(path.join(ctx.projectionDir(), 'STATUS.md'), 'utf8');
    assert.match(status, /unavailable/i);
  } finally { await ctx.cleanup(); }
});

test('E4 permission denial is preserved for the owner and never retried blindly', async () => {
  const ctx = await openScenario('E4');
  try {
    await ctx.setup();
    let state = await ctx.round();
    const requests = asList(state.ownerRequests);
    assert.ok(requests.some((r) => JSON.stringify(r).includes('dotnet test tests/migration/CSharp')), 'exact operation recorded for the owner');
    assert.notEqual(workerState(state, 'codex'), 'cooldown');
    state = await ctx.round();
    assert.equal(ctx.turnCount('codex'), 2, 'codex got another turn for other work');
    assert.equal(attemptsOf(state, 'T2').length, 1, 'codex claimed T2');
    const log = ctx.fakeLog('codex');
    assert.equal(log.filter((e) => e.event === 'start' && e.outcome === 'permission_denied').length, 1, 'denied turn not replayed');
  } finally { await ctx.cleanup(); }
});

async function boundedRetry(id) {
  const ctx = await openScenario(id);
  try {
    await ctx.setup();
    let state = await ctx.round();                  // turn 1: assigned T1, writes notes.txt
    const wt = worktreeOf(state, 'T1', 1);
    assert.ok(wt, 'attempt 1 has a worktree');
    assert.ok(fs.existsSync(path.join(wt, 'notes.txt')), 'fake wrote into the attempt worktree');
    state = await ctx.round();                      // turn 2: bad outcome
    assert.equal(ctx.turnCount('codex'), 2);
    assert.ok(!attemptFailed(state, 'T1'), 'first bad outcome is not yet a failed attempt');
    await ctx.advance(15); state = await ctx.round(); // one recovery turn after backoff
    assert.equal(ctx.turnCount('codex'), 3, 'exactly one recovery turn');
    assert.ok(attemptFailed(state, 'T1'), `attempt marked failed: ${JSON.stringify(state.tasks?.T1)}`);
    assert.ok(fs.existsSync(path.join(wt, 'notes.txt')), 'partial work preserved');
    await ctx.advance(120); await ctx.round(2);
    assert.ok(fs.existsSync(path.join(wt, 'notes.txt')), 'work still preserved after further scheduling');
    return ctx;
  } catch (e) { await ctx.cleanup(); throw e; }
}
test('E5 malformed result: reconcile, one recovery turn, failed attempt, work preserved', async () => { const ctx = await boundedRetry('E5'); await ctx.cleanup(); });
test('E6 transport error: same bounded retry shape', async () => { const ctx = await boundedRetry('E6'); await ctx.cleanup(); });

test('E7 authentication or billing uncertainty disables the worker; no fallback adapter', async () => {
  const ctx = await openScenario('E7');
  try {
    await ctx.setup();
    let state = await ctx.round();
    assert.equal(workerState(state, 'codex'), 'unavailable');
    await ctx.advance(120); state = await ctx.round(3);
    assert.equal(ctx.turnCount('codex'), 1, 'codex never relaunched');
    assert.ok(ctx.turnCount('claude') >= 1, 'claude unaffected');
    assert.equal(attemptsOf(state, 'T1').length, 1);
  } finally { await ctx.cleanup(); }
});

test('E8 self-reported limit is advisory: worker stays available and relaunches', async () => {
  const ctx = await openScenario('E8');
  try {
    await ctx.setup();
    let state = await ctx.round();
    assert.notEqual(workerState(state, 'codex'), 'cooldown');
    assert.notEqual(workerState(state, 'codex'), 'unavailable');
    state = await ctx.round();
    assert.equal(ctx.turnCount('codex'), 2);
  } finally { await ctx.cleanup(); }
});

test('E9 hung turn is cancelled at wall time; process gone, outputs preserved', async () => {
  const ctx = await openScenario('E9');
  try {
    await ctx.setup();
    const started = Date.now();
    let state = await ctx.round();                  // drain waits for the timeout kill
    assert.ok(Date.now() - started < 10_000, 'drain returned after the real timeout');
    const wt = worktreeOf(state, 'T1', 1);
    assert.ok(wt && fs.existsSync(path.join(wt, 'wip.txt')), 'partial output preserved');
    const run = state.workers?.codex?.run;
    assert.notEqual(String(run?.status ?? '').toLowerCase(), 'running', 'no run left running after timeout');
    assert.equal(workerState(state, 'codex') === 'running', false);
  } finally { await ctx.cleanup(); }
});

test('E10 run allowance and pacing: a yielding worker is not relaunched every tick, and the allowance stops launches (CF13)', async () => {
  const ctx = await openScenario('E10');
  try {
    await ctx.setup();
    // Option name proposed in coordination-review-01.md §4 Q3; Codex may rename, the behaviour is what matters.
    const st0 = await ctx.round(5);                   // five ticks, no virtual time passing
    assert.ok(st0.launches <= 1, `no relaunch of the same yielding worker within the minimum interval: ${st0.launches} launches after 5 immediate ticks`);
    let launches = st0.launches;
    for (let i = 0; i < 10; i++) { ctx.clock.advanceMinutes(5); await ctx.round(); }
    const st = ctx.s.status();
    assert.ok(st.launches <= 3, `allowance of 3 turns per worker respected: ${st.launches}`);
    assert.ok(st.launches > launches, 'turns did continue after the interval');
    assert.ok(asList(st.ownerRequests).some((r) => /allowance|budget|turns/i.test(JSON.stringify(r))) || /allowance/i.test(fs.readFileSync(path.join(ctx.projectionDir(), 'STATUS.md'), 'utf8')), 'reaching the allowance is reported');
  } finally { await ctx.cleanup(); }
});

test('E11 after the owner answers a permission request the task resumes; meanwhile the worker took other work (CF2, CF8)', async () => {
  const ctx = await openScenario('E11');
  try {
    await ctx.setup();
    let st = await ctx.round();                       // codex on T1: permission denied → blocked_owner
    assert.equal(st.tasks.T1.state, 'blocked_owner');
    st = await ctx.round();
    assert.ok(ctx.turnCount('codex') >= 2 && attemptsOf(st, 'T2').length === 1, 'worker freed for T2 while T1 waits on the owner');
    const q = Object.values(st.ownerRequests).find((r) => asList(r.tasks).includes('T1'));
    assert.ok(q, 'permission request names T1');
    const a = await ctx.owner('owner-answer', { id: 'A1', question: q.id, text: 'granted: dotnet test allowed', provenance: 'owner' });
    assert.ok(a.ok, JSON.stringify(a));
    st = ctx.s.status();
    assert.deepEqual(ctx.invariants(), [], 'no claimed-but-ready task after the answer');
    assert.notEqual(st.tasks.T1.state, 'blocked_owner');
    const before = ctx.turnCount('codex');
    st = await ctx.round(3);
    assert.ok(ctx.turnCount('codex') > before, 'codex launched again after the answer');
  } finally { await ctx.cleanup(); }
});
