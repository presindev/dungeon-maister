// Group C: generations and stale results. Catalogue §C.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, attemptsOf, worktreeOf, asList } from './harness.mjs';

async function revokeAndTakeover(ctx) {
  let st = await ctx.round();                       // codex assigned T1, attempt 1, generation 1, then crashes
  const [a1] = attemptsOf(st, 'T1');
  assert.equal(a1.owner, 'codex'); assert.equal(a1.generation, 1);
  ctx.processes.set('codex', 'exited');             // takeover of a healthy partner's task is (rightly) refused; the crash makes it eligible
  const tk = await ctx.takeoverAs('claude', 'T1');
  assert.ok(tk.ok, `takeover granted once the process is confirmed exited: ${JSON.stringify(tk)}`);
  st = ctx.s.status();
  const [a2] = attemptsOf(st, 'T1');
  assert.equal(a2.owner, 'claude'); assert.equal(a2.generation, 2, 'generation bumped');
  return { a1, a2 };
}

test('C1 late result from a revoked generation is rejected and its work preserved', async () => {
  const ctx = await openScenario('C1');
  try {
    await ctx.setup();
    const { a1 } = await revokeAndTakeover(ctx);
    const late = await ctx.attemptRequest('codex', 'T1', 'evidence', { name: 'unit', commit: 'b'.repeat(40), command: ['node', '--test'], exitCode: 0, log: 'x' }, { attempt: 1, generation: 1 });
    assert.equal(late.ok, false, 'stale generation rejected');
    assert.match(String(late.error?.code ?? late.error?.message), /stale|generation|revok/i);
    const oldWt = worktreeOf(ctx.s.status(), 'T1', 1) ?? a1.worktree;
    assert.ok(oldWt && fs.existsSync(path.join(oldWt, 'old.txt')), 'old attempt worktree preserved');
    const st = await ctx.round();
    assert.ok(asList(st.tasks.T1.evidence).every((e) => e.generation !== 1 || e.attempt !== 1), 'no evidence recorded from generation 1 after revocation');
  } finally { await ctx.cleanup(); }
});

test('C2 stale generation cannot acquire a lock', async () => {
  const ctx = await openScenario('C2');
  try {
    await ctx.setup();
    await revokeAndTakeover(ctx);
    const stale = await ctx.attemptRequest('codex', 'T1', 'lock', { resources: ['unity'] }, { attempt: 1, generation: 1 });
    assert.equal(stale.ok, false, 'stale lock request refused');
    const st = ctx.s.status();
    assert.ok(!Object.values(st.locks ?? {}).some((l) => (l.owner ?? l.worker) === 'codex'), 'no lock held by the revoked worker');
    const fresh = await ctx.attemptRequest('claude', 'T1', 'lock', { resources: ['unity'] });
    assert.ok(fresh.ok, `current generation can lock: ${JSON.stringify(fresh)}`);
  } finally { await ctx.cleanup(); }
});

test.todo('C3 stale review authorization cannot integrate (bound with group H, needs the Git seam)');

test('C4 an approval names a commit and does not carry over to a new commit', async () => {
  const ctx = await openScenario('C4');
  try {
    await ctx.setup();
    await ctx.round();                                // codex holds T1 (Tier A)
    const X = 'c'.repeat(40), Y = 'd'.repeat(40);
    const rq = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: X, paths: ['packages/engine-csharp/Runtime/Engine.cs'], impact: 'engine' });
    assert.ok(rq.ok, JSON.stringify(rq));
    const ok = await ctx.attemptRequest('claude', 'T1', 'review', { commit: X, approved: true });
    assert.ok(ok.ok, `non-author approval accepted: ${JSON.stringify(ok)}`);
    const rq2 = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: Y, paths: ['packages/engine-csharp/Runtime/Engine.cs'], impact: 'engine' });
    assert.ok(rq2.ok, JSON.stringify(rq2));
    const st = ctx.s.status();
    const reviews = st.tasks.T1.reviews ?? {};
    const approvedForY = Object.values(reviews).some((r) => r.commit === Y && r.approved);
    assert.equal(approvedForY, false, 'no approval for the new commit');
    const current = st.tasks.T1.commit ?? st.tasks.T1.reviewCommit;
    if (current) assert.equal(current, Y);
    const approvedCurrent = Object.values(reviews).some((r) => r.approved && r.commit === current);
    assert.equal(approvedCurrent, false, 'approval is stale after a substantive change');
  } finally { await ctx.cleanup(); }
});
