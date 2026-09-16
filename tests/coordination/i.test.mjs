// Group I: owner interface, goal versions, pause, completion. Catalogue §I.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, asList, makeRepo, reviewAndIntegrate } from './harness.mjs';

test('I1 owner answers survive request, projection and restart churn', async () => {
  const ctx = await openScenario('I1');
  try {
    await ctx.setup();
    await ctx.round();
    const q = await ctx.attemptRequest('codex', 'T1', 'ask-owner', { id: 'Q1', body: 'Which palette?', tasks: ['T1'] });
    assert.ok(q.ok, JSON.stringify(q));
    const a = await ctx.owner('owner-answer', { id: 'A1', question: 'Q1', text: 'Moonwater, unchanged.', provenance: 'owner via claude session' });
    assert.ok(a.ok, JSON.stringify(a));
    for (let i = 0; i < 25; i++) { await ctx.s.request({ id: `churn-${i}`, actor: 'claude', goal: 'G1', version: 1, op: 'post', data: { id: `M${i}`, to: 'codex', type: 'note', body: 'x' } }); }
    await ctx.round(2); await ctx.reopen(); await ctx.round();
    const st = ctx.s.status();
    const answers = asList(st.ownerAnswers).filter((x) => x.question === 'Q1');
    assert.equal(answers.length, 1);
    assert.equal(answers[0].text, 'Moonwater, unchanged.');
    assert.match(String(answers[0].provenance), /owner via claude session/);
    const owner = fs.readFileSync(path.join(ctx.projectionDir(), 'OWNER.md'), 'utf8');
    assert.match(owner, /Q1/); assert.match(owner, /Moonwater, unchanged\./);
  } finally { await ctx.cleanup(); }
});

test('I2 conflicting answers are both preserved and flagged; the task stays blocked until resolved', async () => {
  const ctx = await openScenario('I2');
  try {
    await ctx.setup();
    await ctx.round();
    await ctx.attemptRequest('codex', 'T1', 'ask-owner', { id: 'Q1', body: 'A or B?', tasks: ['T1'] });
    assert.equal(ctx.s.status().tasks.T1.state, 'blocked_owner');
    const a1 = await ctx.owner('owner-answer', { id: 'A1', question: 'Q1', text: 'A', provenance: 'codex session' });
    const a2 = await ctx.owner('owner-answer', { id: 'A2', question: 'Q1', text: 'B', provenance: 'claude session' });
    assert.ok(a1.ok && a2.ok);
    let st = ctx.s.status();
    const answers = asList(st.ownerAnswers).filter((x) => x.question === 'Q1');
    assert.equal(answers.length, 2, 'both preserved');
    assert.ok(/conflict/i.test(JSON.stringify(st.ownerRequests?.Q1 ?? asList(st.ownerRequests).find((r) => r.id === 'Q1'))) || /conflict/i.test(JSON.stringify(answers)), 'conflict flagged');
    assert.equal(st.tasks.T1.state, 'blocked_owner', 'still blocked while conflicting');
    const r = await ctx.owner('owner-answer', { id: 'A3', question: 'Q1', text: 'B, final.', provenance: 'owner', resolve: true });
    assert.ok(r.ok, JSON.stringify(r));
    st = ctx.s.status();
    assert.notEqual(st.tasks.T1.state, 'blocked_owner', 'explicit resolution unblocks');
  } finally { await ctx.cleanup(); }
});

test('I3 an owner question blocks only its dependent tasks', async () => {
  const ctx = await openScenario('I3');
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1, claude→T2
    await ctx.attemptRequest('codex', 'T1', 'ask-owner', { id: 'Q1', body: 'need a ruling', tasks: ['T1'] });
    const st = await ctx.round();
    assert.equal(st.tasks.T1.state, 'blocked_owner');
    assert.notEqual(st.tasks.T2.state, 'blocked_owner');
    assert.ok(ctx.turnCount('claude') >= 2, 'claude kept being scheduled on T2');
  } finally { await ctx.cleanup(); }
});

test('I4 goal revision bumps the version, rejects stale mutations, preserves in-flight work', async () => {
  const ctx = await openScenario('I4');
  try {
    await ctx.setup();
    const st0 = await ctx.round();
    const wt = st0.tasks.T1.worktree;
    const rev = await ctx.owner('goal.revise', { criteria: ['c1', 'c2', 'c3'], provenance: 'owner' });
    assert.ok(rev.ok, JSON.stringify(rev));
    let st = ctx.s.status();
    assert.equal(st.goal.version, 2);
    const stale = await ctx.s.request({ id: 'stale-1', actor: 'codex', goal: 'G1', version: 1, op: 'post', data: { id: 'M-stale', to: 'claude', type: 'note', body: 'old' } });
    assert.equal(stale.ok, false, 'stale version rejected');
    assert.ok(st.paused === true || st.reconciled === false, 'paused until reconciliation');
    st = await ctx.round(2);
    assert.ok(fs.existsSync(wt), 'in-flight worktree preserved');
    assert.ok(st.tasks.T1, 'task not deleted by revision');
  } finally { await ctx.cleanup(); }
});

test('I5 pause stops launches and promotions; resume is explicit', async () => {
  const ctx = await openScenario('I5');
  try {
    await ctx.setup();
    const p = await ctx.owner('pause', {});
    assert.ok(p.ok, JSON.stringify(p));
    let st = await ctx.round(3);
    assert.equal(st.launches, 0, 'no launches while paused');
    assert.equal(st.paused, true);
    const r = await ctx.owner('resume', {});
    assert.ok(r.ok);
    st = await ctx.round();
    assert.ok(st.launches >= 1, 'launches resume only after explicit resume');
    await ctx.owner('pause', {});
    const rr = makeRepo(ctx.root);
    const sha = rr.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: rr.repo, branchName: 'task/T1', sha, paths: rr.changedPaths(sha) });
    assert.equal(res.integ?.ok, false, 'no promotion while paused');
  } finally { await ctx.cleanup(); }
});

test('I6 completion: criteria evidenced, task integrated and reviewed, owner test accepted, then no new launches', async () => {
  const ctx = await openScenario('I6');
  try {
    await ctx.setup();
    await ctx.round();
    const r = makeRepo(ctx.root);
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(res.integ?.ok, JSON.stringify(res));
    for (const c of ['c1', 'c2']) assert.ok((await ctx.owner('goal.evidence', { criterion: c, evidence: 'owner playtest accepted', accepted: true })).ok);
    const done = await ctx.owner('goal.complete', {});
    assert.ok(done.ok, `goal completes: ${JSON.stringify(done)}`);
    const before = ctx.s.status().launches;
    const st = await ctx.round(3);
    assert.equal(st.launches, before, 'no launches after completion');
    assert.equal(st.goal.complete, true);
    const status = fs.readFileSync(path.join(ctx.projectionDir(), 'STATUS.md'), 'utf8');
    assert.match(status, /complete/i);
  } finally { await ctx.cleanup(); }
});

test('I7 tasks and claims survive a goal revision: carried over or explicitly cancelled, never orphaned (CF6)', async () => {
  const ctx = await openScenario('I7');
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1, claude→T2
    const wt1 = ctx.s.status().tasks.T1.worktree;
    const rev = await ctx.owner('goal.revise', { criteria: ['c1', 'c2', 'c3'], provenance: 'owner' });
    assert.ok(rev.ok);
    let st = await ctx.round();                       // reconciliation releases confirmed-stopped old claims
    assert.equal(st.paused, true, 'revision pauses scheduling');
    const early = await ctx.owner('resume', {});
    assert.equal(early.ok, false, 'resume refused while tasks await adoption or cancellation');   // CT2
    assert.ok((await ctx.owner('task.adopt', { task: 'T1' })).ok, 'T1 adopted under the new version');
    assert.ok((await ctx.owner('task.cancel', { task: 'T2' })).ok, 'T2 cancelled');
    assert.ok((await ctx.owner('resume', {})).ok, 'resume allowed once every task has a disposition');
    st = await ctx.round(2);
    assert.equal(st.tasks.T1.version, st.goal.version, 'adopted task carries the new goal version');
    assert.ok(['ready', 'running', 'review'].includes(st.tasks.T1.state), `adopted task schedulable: ${st.tasks.T1.state}`);
    assert.equal(st.tasks.T2.state, 'cancelled'); assert.ok(!st.claims.T2, 'cancelled task holds no claim');
    assert.ok(fs.existsSync(wt1), 'pre-revision worktree preserved');
    assert.deepEqual(ctx.invariants(), []);
    const p = await ctx.proposeAs('codex', { id: 'T3' });
    assert.ok(p.ok, 'new tasks can be proposed under the new version');
    const after = await ctx.round(2);
    assert.ok(Object.values(after.claims).length >= 1 && after.launches > st.launches - 1, 'workers are not stuck WORKER_BUSY on old claims');
  } finally { await ctx.cleanup(); }
});
