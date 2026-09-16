// Group G: review tiers and solo mode. Catalogue §G.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { openScenario, makeRepo, reviewAndIntegrate, asList, attemptsOf } from './harness.mjs';

test('G1 tier classification uses paths and declared impact; sensitive or unknown defaults to A', async () => {
  const ctx = await openScenario('G1');
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1, claude→T2 (both declared B)
    const a = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: 'a'.repeat(40), paths: ['apps/unity/Assets/Scripts/GameSession.cs'], impact: 'presentation' });
    assert.ok(a.ok, JSON.stringify(a));
    let st = ctx.s.status();
    assert.equal(st.tasks.T1.tier ?? st.tasks.T1.reviewTier, 'A', 'save/session path upgrades a declared-B task to A');
    const b = await ctx.attemptRequest('claude', 'T2', 'review.request', { commit: 'b'.repeat(40), paths: ['docs/review/notes.md'], impact: 'documentation' });
    assert.ok(b.ok, JSON.stringify(b));
    st = ctx.s.status();
    assert.equal(st.tasks.T2.tier ?? st.tasks.T2.reviewTier, 'B', 'docs-only stays B');
    const c = await ctx.attemptRequest('claude', 'T2', 'review.request', { commit: 'c'.repeat(40), paths: ['docs/review/notes.md'] });
    if (c.ok) assert.equal(ctx.s.status().tasks.T2.tier ?? ctx.s.status().tasks.T2.reviewTier, 'A', 'missing impact defaults to A');
    else assert.match(String(c.error?.message ?? c.error?.code), /impact/i, 'missing impact is refused explicitly');
  } finally { await ctx.cleanup(); }
});

test('G2 an author cannot approve their own review', async () => {
  const ctx = await openScenario('G2');
  try {
    await ctx.setup();
    await ctx.round();
    const rq = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: 'a'.repeat(40), paths: ['packages/engine-csharp/Runtime/Engine.cs'], impact: 'engine' });
    assert.ok(rq.ok, JSON.stringify(rq));
    const self = await ctx.attemptRequest('codex', 'T1', 'review', { commit: 'a'.repeat(40), approved: true });
    assert.equal(self.ok, false, 'self-approval refused');
    const st = ctx.s.status();
    assert.ok(!Object.values(st.tasks.T1.reviews ?? {}).some((r) => r.approved), 'no approval recorded');
  } finally { await ctx.cleanup(); }
});

test('G3 solo mode: five outstanding Tier B debts total, the sixth integration waits; splitting does not reset', async () => {
  const ctx = await openScenario('G3', { solo: true });
  try {
    await ctx.setup();
    const r = makeRepo(ctx.root);
    let integrated = 0; let refused = null;
    for (let i = 1; i <= 6; i++) {
      await ctx.round();                              // codex is assigned the next ready task (claude has no adapter → unavailable)
      const task = `T${i}`;
      const sha = r.branch(`task/${task}`, { [`docs/${task}.md`]: `${task}\n` });
      const res = await reviewAndIntegrate(ctx, { task, author: 'codex', reviewer: 'codex', repo: r.repo, branchName: `task/${task}`, sha, paths: r.changedPaths(sha), skipReview: true });
      if (res.integ?.ok) integrated++; else if (!refused) refused = { task, res };
    }
    const st = ctx.s.status();
    assert.equal(integrated, 5, `five solo integrations allowed, got ${integrated}; first refusal ${JSON.stringify(refused)}`);
    assert.equal(refused?.task, 'T6', 'the sixth waits');
    const debts = asList(st.reviewDebts).filter((d) => !d.resolved && !d.reviewed);
    assert.equal(debts.length, 5, 'five outstanding debts recorded');
    assert.ok(Object.keys(st.tasks).filter((t) => /pending/i.test(JSON.stringify(st.tasks[t]))).length >= 5 || debts.length === 5, 'integrations labelled independent review pending');
  } finally { await ctx.cleanup(); }
});

test('G4 an outstanding review debt blocks goal completion', async () => {
  const ctx = await openScenario('G4', { solo: true });
  try {
    await ctx.setup();
    await ctx.round();
    const r = makeRepo(ctx.root);
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'codex', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha), skipReview: true });
    assert.ok(res.integ?.ok, `solo Tier B integration allowed: ${JSON.stringify(res)}`);
    for (const c of ['c1', 'c2']) { const e = await ctx.owner('goal.evidence', { criterion: c, evidence: 'owner accepted', accepted: true }); assert.ok(e.ok, JSON.stringify(e)); }
    const done = await ctx.owner('goal.complete', {});
    assert.equal(done.ok, false, 'completion refused while a review debt is outstanding');
    assert.match(String(done.error?.message ?? done.error?.code), /debt|review/i);
  } finally { await ctx.cleanup(); }
});

test('G5 Tier A waits for an independent reviewer in solo mode while other branch work continues', async () => {
  const ctx = await openScenario('G5', { solo: true });
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1 (Tier A)
    const r = makeRepo(ctx.root); const originalHead = r.head();   // CT6: capture before integration
    const sha = r.branch('task/T1', { 'packages/engine-csharp/Runtime/Engine.cs': 'code\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'codex', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha), impact: 'engine', skipReview: true });
    assert.equal(res.integ?.ok, false, 'Tier A cannot integrate without independent review');
    assert.equal(r.head(), originalHead, 'main unchanged');
    let st = ctx.s.status();
    assert.equal(st.tasks.T1.state, 'review');
    st = await ctx.round(2);                          // CT6: the parked review must not occupy the worker
    assert.equal(attemptsOf(st, 'T2').length, 1, 'codex proceeds with unrelated T2 while T1 awaits review');
  } finally { await ctx.cleanup(); }
});

test('G6 with the solo exception disabled, Tier B also waits for review', async () => {
  const ctx = await openScenario('G6', { solo: false });
  try {
    await ctx.setup();
    await ctx.round();
    const r = makeRepo(ctx.root);
    const base = r.head();
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'codex', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha), skipReview: true });
    assert.equal(res.integ?.ok, false, 'no solo integration when the exception is off');
    assert.equal(r.head(), base, 'main unchanged');
  } finally { await ctx.cleanup(); }
});

test('G7 review findings return the task to its author for a fixing turn (CF7)', async () => {
  const ctx = await openScenario('G7');
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1
    const rq = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: 'a'.repeat(40), paths: ['packages/engine-csharp/Runtime/Engine.cs'], impact: 'engine' });
    assert.ok(rq.ok, JSON.stringify(rq));
    const rv = await ctx.attemptRequest('claude', 'T1', 'review', { commit: 'a'.repeat(40), approved: false, findings: ['off-by-one in Act'] });
    assert.ok(rv.ok, JSON.stringify(rv));
    const before = ctx.turnCount('codex');
    const st = await ctx.round(2);
    assert.ok(ctx.turnCount('codex') > before, 'author relaunched to fix findings');
    const last = ctx.fakeLog('codex').filter((e) => e.event === 'start').at(-1);
    assert.equal(last.context.task, 'T1', 'fixing turn carries the task context');
    assert.ok(['running', 'review'].includes(st.tasks.T1.state));
  } finally { await ctx.cleanup(); }
});
