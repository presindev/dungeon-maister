// Group H: candidate integration and Git. Catalogue §H, plus C3.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, makeRepo, reviewAndIntegrate, CHECK_FAIL, CHECK_PASS, git, messagesOf } from './harness.mjs';

async function twoWorkers(id) {
  const ctx = await openScenario(id);
  await ctx.setup();
  await ctx.round();                                  // codex→T1
  const r = makeRepo(ctx.root);
  return { ctx, r };
}

test('H1 a failed check leaves main unchanged and preserves the candidate', async () => {
  const { ctx, r } = await twoWorkers('H1');
  try {
    const base = r.head();
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha), checks: [CHECK_FAIL] });
    assert.ok(res.rv?.ok, JSON.stringify(res));
    assert.equal(res.integ?.ok, false, 'integration fails on a failing check');
    assert.equal(r.head(), base, 'main unchanged');
    const st = ctx.s.status();
    const integ = Object.values(st.integrations ?? {});
    const failed = integ.find((i) => i.state === 'failed');
    assert.ok(failed, 'failed integration recorded');
    assert.equal(failed.base, base, 'captured base recorded');
    assert.ok(failed.candidate && fs.existsSync(failed.candidate), 'candidate retained for inspection');
    // Design §7: "Record tested commit, generated diff, command, exit code, log". CF5: on failure the record has no tested commit.
    assert.ok(/^[0-9a-f]{40}$/.test(String(failed.commit ?? '')), `failed record names the tested candidate commit: ${JSON.stringify(failed)}`);
  } finally { await ctx.cleanup(); }
});

test('H2 main moves between capture and promotion: MAIN_MOVED refused, moved head preserved, rebuilt candidate integrates', async () => {
  const { ctx, r } = await twoWorkers('H2');
  try {
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    let moved = null;                                 // CT4: advance main exactly at the promotion boundary
    ctx.onFault('integration.promote', async () => { if (!moved) moved = r.commitOnMain({ 'README.md': 'base moved\n' }); });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(moved, 'race was injected');
    assert.equal(res.integ?.ok, false, 'promotion race refused');
    assert.equal(res.integ?.error?.code, 'MAIN_MOVED', JSON.stringify(res.integ?.error));
    assert.equal(r.head(), moved, 'moved head preserved');
    const res2 = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(res2.integ?.ok, `rebuilt candidate integrates: ${JSON.stringify(res2)}`);
    assert.equal(r.head(), res2.integ.value.commit, 'main is exactly the tested candidate');
    assert.equal(git(r.repo, ['merge-base', moved, 'main']), moved, 'moved base is an ancestor');
    assert.equal(git(r.repo, ['merge-base', sha, 'main']), sha, 'reviewed commit is an ancestor');
  } finally { await ctx.cleanup(); }
});

test('H3 runtime messages posted before and while an integration runs are preserved (canonical mailbox Git checkpointing is not exercised here)', async () => {
  const { ctx, r } = await twoWorkers('H3');
  try {
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const before = await ctx.s.request({ id: 'm-before', actor: 'claude', goal: 'G1', version: 1, op: 'post', data: { id: 'M-before', to: 'codex', type: 'note', body: 'pre' } });
    assert.ok(before.ok);
    const [res, during] = await Promise.all([
      reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) }),
      ctx.s.request({ id: 'm-during', actor: 'claude', goal: 'G1', version: 1, op: 'post', data: { id: 'M-during', to: 'codex', type: 'note', body: 'live' } }),
    ]);
    assert.ok(res.integ?.ok, JSON.stringify(res));
    assert.ok(during.ok, 'mailbox accepted a message while integrating');
    const st = ctx.s.status();
    assert.equal(messagesOf(st, 'M-before').length, 1);
    assert.equal(messagesOf(st, 'M-during').length, 1);
    assert.ok(fs.readdirSync(path.join(ctx.projectionDir(), 'inbox', 'codex')).length >= 2, 'both messages projected');
  } finally { await ctx.cleanup(); }
});

test('H4 an unrelated dirty file in the root checkout is never stashed, reset or overwritten', async () => {
  const { ctx, r } = await twoWorkers('H4');
  try {
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    fs.writeFileSync(path.join(r.repo, 'README.md'), 'owner edit in progress\n');   // dirty tracked file
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.equal(fs.readFileSync(path.join(r.repo, 'README.md'), 'utf8'), 'owner edit in progress\n', 'dirty file byte-identical');
    assert.equal(git(r.repo, ['stash', 'list']), '', 'nothing stashed');
    if (!res.integ?.ok) assert.match(String(res.integ.error?.message ?? res.integ.error?.code), /dirty|clean|conflict|refus/i);
  } finally { await ctx.cleanup(); }
});

test('H5 a task branch that edits dm/coordination is rejected', async () => {
  const { ctx, r } = await twoWorkers('H5');
  try {
    const base = r.head();
    const sha = r.branch('task/T1', { 'dm/coordination/POLICY.md': 'tampered\n', 'docs/T1.md': 'x\n' });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(!res.rq?.ok || !res.integ?.ok, 'rejected at review request or at integration');
    assert.equal(r.head(), base, 'main unchanged');
  } finally { await ctx.cleanup(); }
});

test('H6 the promoted head is exactly the tested candidate, descending from both the captured base and the reviewed commit', async () => {
  const { ctx, r } = await twoWorkers('H6');
  try {
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const base = r.commitOnMain({ 'other.md': 'y\n' });   // branch no longer descends from main
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(res.integ?.ok, JSON.stringify(res.integ));
    const rec = res.integ.value;
    assert.equal(r.head(), rec.commit, 'main fast-forwarded to the tested candidate, nothing else');
    assert.ok(rec.checks.every((c) => c.commit === rec.commit), 'every check ran on the promoted commit');
    assert.equal(rec.base, base, 'base captured after main moved');
    assert.equal(git(r.repo, ['merge-base', base, 'main']), base, 'captured base is an ancestor');   // CT5
    assert.equal(git(r.repo, ['merge-base', sha, 'main']), sha, 'reviewed commit is an ancestor');
    assert.equal(git(r.repo, ['status', '--porcelain']), '', 'root checkout clean after promotion');
  } finally { await ctx.cleanup(); }
});

test('C3 a review authorization for commit X cannot integrate branch state Y', async () => {
  const { ctx, r } = await twoWorkers('H1');
  try {
    const base = r.head();
    const X = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    const rq = await ctx.attemptRequest('codex', 'T1', 'review.request', { commit: X, paths: r.changedPaths(X), impact: 'documentation' });
    assert.ok(rq.ok);
    const rv = await ctx.attemptRequest('claude', 'T1', 'review', { commit: X, approved: true });
    assert.ok(rv.ok);
    git(r.repo, ['checkout', '-q', 'task/T1']); fs.writeFileSync(path.join(r.repo, 'docs', 'T1.md'), 'changed after approval\n'); git(r.repo, ['commit', '-q', '-am', 'Y']); git(r.repo, ['checkout', '-q', 'main']);
    const st = ctx.s.status(); const c = st.claims.T1;
    const integ = await ctx.s.integrate({ actor: 'claude', task: 'T1', attempt: c.attempt, generation: c.generation, goal: 'G1', version: 1, repo: r.repo, branch: 'task/T1', checks: [CHECK_PASS] }).catch((e) => ({ ok: false, error: { message: String(e) } }));
    assert.equal(integ.ok, false, 'stale approval cannot integrate the changed branch');
    assert.equal(r.head(), base, 'main unchanged');
  } finally { await ctx.cleanup(); }
});

test('H7 crash at integration.promote: after restart main is unchanged, the candidate is kept, the task is not lost', async () => {
  const { ctx, r } = await twoWorkers('H7');
  try {
    const base = r.head();
    const sha = r.branch('task/T1', { 'docs/T1.md': 'x\n' });
    ctx.faults.push({ at: 'integration.promote', onCall: 1 });
    const res = await reviewAndIntegrate(ctx, { task: 'T1', author: 'codex', reviewer: 'claude', repo: r.repo, branchName: 'task/T1', sha, paths: r.changedPaths(sha) });
    assert.ok(!res.integ?.ok, 'integration did not complete');
    assert.equal(r.head(), base, 'main unchanged');
    await ctx.reopen();
    const st = await ctx.round();
    assert.equal(r.head(), base, 'main still unchanged after restart');
    const integ = Object.values(st.integrations);
    assert.ok(integ.some((i) => i.state === 'failed' || /quarantin|recover/i.test(JSON.stringify(st.quarantine) + JSON.stringify(st.ownerRequests))), 'interrupted integration is failed or quarantined with an owner request');
    assert.ok(['review', 'integrating', 'running'].includes(st.tasks.T1.state), 'task not lost');
    assert.deepEqual(ctx.invariants(), []);
  } finally { await ctx.cleanup(); }
});
