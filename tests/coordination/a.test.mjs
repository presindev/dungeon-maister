// Group A: claims, messages, receipts. Catalogue: docs/review/coordination-test-plan-01.md §A.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { openScenario, attemptsOf, taskOf, messagesOf, receiptsOf, stepResponses, asList } from './harness.mjs';

test('A1 concurrent claims from both workers yield exactly one attempt and one refusal', async () => {
  const ctx = await openScenario('A1');
  try {
    await ctx.setup();
    const [r1, r2] = await Promise.all([ctx.claimAs('codex', 'T1'), ctx.claimAs('claude', 'T1')]);
    const granted = [r1, r2].filter((r) => r.ok);
    assert.equal(granted.length, 1, `exactly one claim granted: ${JSON.stringify([r1, r2])}`);
    const refused = [r1, r2].find((r) => !r.ok);
    assert.ok(refused.error?.code, 'refusal carries an error code');
    const state = ctx.s.status();
    const attempts = attemptsOf(state, 'T1');
    assert.equal(attempts.length, 1);
    assert.equal(attempts[0].generation, 1);
    const winner = r1.ok ? 'codex' : 'claude';
    assert.equal(attempts[0].owner, winner, 'claim owner is the worker whose request was granted');
  } finally { await ctx.cleanup(); }
});

test('A2 same request ID replays the same result; same ID with a different payload is rejected; one journal transition', async () => {
  const ctx = await openScenario('A2');
  try {
    await ctx.setup();
    const r1 = await ctx.claimAs('codex', 'T1', { id: 'R-fixed' });
    const r2 = await ctx.claimAs('codex', 'T1', { id: 'R-fixed' });
    assert.ok(r1.ok, JSON.stringify(r1));
    assert.deepEqual(r2, r1, 'replay returns the identical response');
    const r3 = await ctx.s.request({ id: 'R-fixed', actor: 'codex', goal: 'G1', version: 1, op: 'claim', data: { task: 'T1', extra: 'different' } });
    assert.equal(r3.ok, false, 'same ID with different payload rejected');
    assert.equal(attemptsOf(ctx.s.status(), 'T1').length, 1);
    const journal = fs.readFileSync(ctx.journalPath(), 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l));
    const forRequest = journal.filter((e) => e.detail?.id === 'R-fixed');
    assert.equal(forRequest.length, 1, `one journaled request event for R-fixed, got ${forRequest.length}`);
  } finally { await ctx.cleanup(); }
});

test('A3 duplicate post and duplicate ack are processed once', async () => {
  const ctx = await openScenario('A3');
  try {
    await ctx.setup();
    let state = await ctx.round();      // codex posts twice
    state = await ctx.round();          // claude acks twice
    assert.equal(messagesOf(state, 'M-fixed').length, 1, 'one message');
    assert.equal(receiptsOf(state, 'M-fixed').length, 1, 'one receipt');
    const posts = stepResponses(ctx.fakeLog('codex'), 'post');
    assert.deepEqual(posts[0], posts[1], 'duplicate post replays');
    const acks = stepResponses(ctx.fakeLog('claude'), 'ack');
    assert.equal(acks.length, 2);
    assert.ok(acks[0]?.ok, `first ack granted: ${JSON.stringify(acks[0])}`);
    assert.deepEqual(acks[0], acks[1], 'duplicate ack replays');
  } finally { await ctx.cleanup(); }
});

test('A4 crash at receipt write: after restart the message has exactly one receipt', async () => {
  const ctx = await openScenario('A4');
  try {
    await ctx.setup();
    await ctx.round();                  // codex posts M1
    try { await ctx.round(); } catch (e) { assert.match(String(e), /injected fault/); }
    await ctx.reopen();
    const state = await ctx.round();    // claude acks again
    assert.equal(messagesOf(state, 'M1').length, 1, 'message survived the crash');
    assert.equal(receiptsOf(state, 'M1').length, 1, 'exactly one receipt after recovery');
    assert.ok(ctx.faultLog.some((f) => f.name === 'receipt.write'), 'fault boundary was reached');
  } finally { await ctx.cleanup(); }
});

test('A5 claim on unmet dependency is refused; dependency cycles and unknown dependencies are rejected', async () => {
  const ctx = await openScenario('A5');
  try {
    await ctx.setup();
    const r = await ctx.claimAs('codex', 'T2');
    assert.equal(r.ok, false, 'T2 claim refused while T1 incomplete');
    assert.equal(attemptsOf(ctx.s.status(), 'T2').length, 0);
    const p3 = await ctx.proposeAs('codex', { id: 'T3', deps: ['T4'] });
    const p4 = await ctx.proposeAs('codex', { id: 'T4', deps: ['T3'] });
    assert.ok(!(p3.ok && p4.ok), 'a mutual dependency cannot be fully accepted');
    const state = ctx.s.status();
    const t3 = taskOf(state, 'T3'); const t4 = taskOf(state, 'T4');
    const cyclic = t3 && t4 && asList(t3.deps).includes('T4') && asList(t4.deps).includes('T3');
    assert.ok(!cyclic, 'no dependency cycle in state');
  } finally { await ctx.cleanup(); }
});

test('A6 empty backlog with unmet criteria schedules planning, never completion', async () => {
  const ctx = await openScenario('A6');
  try {
    await ctx.setup();
    const state = await ctx.round(2);
    assert.ok(state.launches >= 1, 'a planning turn was launched');
    assert.notEqual(state.goal?.complete, true);
    assert.notEqual(String(state.goal?.state ?? state.goal?.status ?? '').toLowerCase(), 'complete');
    const complete = await ctx.owner('goal.complete', {});
    assert.equal(complete.ok, false, 'goal.complete refused while criteria lack evidence');
  } finally { await ctx.cleanup(); }
});
