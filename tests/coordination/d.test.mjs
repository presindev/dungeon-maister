// Group D: takeover. Catalogue §D.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, attemptsOf, worktreeOf, asList } from './harness.mjs';

test('D1 a slow live build is not stolen: old heartbeat, process alive, takeover refused', async () => {
  const ctx = await openScenario('D1');
  try {
    await ctx.setup();
    await ctx.s.tick();                               // launch codex hang; do not drain
    await new Promise((r) => setTimeout(r, 800));     // let the fake take its lock and write
    ctx.processes.set('codex', 'alive');
    ctx.clock.advanceMinutes(180);
    await ctx.s.tick();                               // reconciliation with a 3-hour-old run
    const st = ctx.s.status();
    const [a] = attemptsOf(st, 'T1');
    assert.equal(a?.owner, 'codex'); assert.equal(a?.generation, 1, 'still generation 1');
    const tk = await ctx.takeoverAs('claude', 'T1');
    assert.equal(tk.ok, false, 'takeover refused while the process is alive');
    assert.ok(Object.values(st.locks ?? {}).some((l) => (l.owner ?? l.worker) === 'codex'), 'lock still held by the live worker');
  } finally { await ctx.cleanup(); }             // close() kills the managed hang
});

test('D2 dead worker: takeover bumps generation, preserves old work, partner continues', async () => {
  const ctx = await openScenario('D2');
  try {
    await ctx.setup();
    let st = await ctx.round();                       // codex crashes after writing wip.txt
    const oldWt = worktreeOf(st, 'T1', 1);
    assert.ok(oldWt && fs.existsSync(path.join(oldWt, 'wip.txt')), 'uncommitted work exists in attempt 1');
    ctx.processes.set('codex', 'exited');
    const tk = await ctx.takeoverAs('claude', 'T1');
    assert.ok(tk.ok, JSON.stringify(tk));
    st = ctx.s.status();
    const [a2] = attemptsOf(st, 'T1');
    assert.equal(a2.owner, 'claude'); assert.equal(a2.generation, 2);
    assert.notEqual(a2.worktree, oldWt, 'new attempt has its own worktree');
    assert.ok(fs.existsSync(path.join(oldWt, 'wip.txt')), 'old worktree untouched');
    st = await ctx.round();
    assert.ok(ctx.turnCount('claude') >= 1, 'claude launched on the taken-over task');
  } finally { await ctx.cleanup(); }
});

test('D3 unverifiable process: takeover refused for that reason, resource quarantined, unrelated work continues', async () => {
  const ctx = await openScenario('D3');
  try {
    await ctx.setup();
    ctx.processes.set('codex', 'unknown');
    let st = await ctx.round();                       // codex locks unity then crashes; process status unknown
    assert.equal(st.locks?.unity?.owner, 'codex', 'lock held by the crashed attempt');
    const tk = await ctx.takeoverAs('claude', 'T1'); // claude is free: no other task exists yet
    assert.equal(tk.ok, false, 'takeover refused when termination cannot be established');
    assert.notEqual(tk.error?.code, 'WORKER_BUSY', `refusal reason is the unverifiable process: ${JSON.stringify(tk.error)}`);
    st = await ctx.round();
    const [a] = attemptsOf(st, 'T1');
    assert.equal(a?.owner, 'codex', 'T1 not reassigned');
    assert.ok(Object.keys(st.quarantine ?? {}).length >= 1, `unity or the run is quarantined: ${JSON.stringify(st.quarantine)}`);
    const status = fs.readFileSync(path.join(ctx.projectionDir(), 'STATUS.md'), 'utf8');
    assert.match(status, /quarantin|unverif|unknown/i, 'STATUS names the stuck resource');
    await ctx.proposeAs('claude', { id: 'T2' });
    st = await ctx.round();
    assert.ok(ctx.turnCount('claude') >= 1, 'claude still scheduled on unrelated T2');
  } finally { await ctx.cleanup(); }
});

test('D4 takeover authorship: neither substantive author can be the independent reviewer', async () => {
  const ctx = await openScenario('D4');
  try {
    await ctx.setup();
    await ctx.round();                                // codex submits evidence then crashes
    ctx.processes.set('codex', 'exited');
    const tk = await ctx.takeoverAs('claude', 'T1');
    assert.ok(tk.ok, JSON.stringify(tk));
    await ctx.round();                                // claude works T1
    const rq = await ctx.attemptRequest('claude', 'T1', 'review.request', { commit: 'e'.repeat(40), paths: ['packages/engine-csharp/Runtime/Engine.cs'], impact: 'engine' });
    assert.ok(rq.ok, JSON.stringify(rq));
    const st = ctx.s.status();
    const authors = asList(st.tasks.T1.authors);
    assert.ok(authors.includes('codex') && authors.includes('claude'), `both recorded as authors: ${JSON.stringify(authors)}`);
    const byCodex = await ctx.attemptRequest('codex', 'T1', 'review', { commit: 'e'.repeat(40), approved: true });
    assert.equal(byCodex.ok, false, 'prior substantive author cannot review');
    const byClaude = await ctx.attemptRequest('claude', 'T1', 'review', { commit: 'e'.repeat(40), approved: true });
    assert.equal(byClaude.ok, false, 'current author cannot review');
    const after = ctx.s.status();
    assert.ok(Object.keys(after.ownerRequests ?? {}).length >= 1 || /owner/i.test(String(byClaude.error?.message)), 'independent review needs an owner decision');
  } finally { await ctx.cleanup(); }
});
