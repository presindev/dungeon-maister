// Group F: locks and resources. Catalogue §F.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { openScenario } from './harness.mjs';

const holders = (st) => Object.fromEntries(Object.entries(st.locks ?? {}).map(([k, v]) => [k, v.owner ?? v.worker]));

test('F1 a resource set is granted entirely or not at all, and later as a whole', async () => {
  const ctx = await openScenario('F1');
  try {
    await ctx.setup();
    await ctx.round();                                // codex→T1, claude→T2
    const a = await ctx.attemptRequest('codex', 'T1', 'lock', { resources: ['unity'] });
    assert.ok(a.ok, JSON.stringify(a));
    const b = await ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['integration', 'unity'] });
    assert.equal(b.ok, false, 'set refused while one member is held');
    let h = holders(ctx.s.status());
    assert.notEqual(h.integration, 'claude', 'no partial grant');
    const u = await ctx.attemptRequest('codex', 'T1', 'unlock', { resources: ['unity'] });
    assert.ok(u.ok, JSON.stringify(u));
    const c = await ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['integration', 'unity'] });
    assert.ok(c.ok, `whole set granted once free: ${JSON.stringify(c)}`);
    h = holders(ctx.s.status());
    assert.equal(h.integration, 'claude'); assert.equal(h.unity, 'claude');
  } finally { await ctx.cleanup(); }
});

test('F2 opposite-order requests cannot deadlock: one completes, then the other', async () => {
  const ctx = await openScenario('F2');
  try {
    await ctx.setup();
    await ctx.round();
    const [x, y] = await Promise.all([
      ctx.attemptRequest('codex', 'T1', 'lock', { resources: ['unity', 'dotnet-out'] }),
      ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['dotnet-out', 'unity'] }),
    ]);
    assert.equal([x, y].filter((r) => r.ok).length, 1, 'exactly one set granted');
    const winner = x.ok ? 'codex' : 'claude'; const loser = x.ok ? 'claude' : 'codex';
    const wt = winner === 'codex' ? 'T1' : 'T2'; const lt = loser === 'codex' ? 'T1' : 'T2';
    const h = holders(ctx.s.status());
    assert.equal(h.unity, winner); assert.equal(h['dotnet-out'], winner);
    const rel = await ctx.attemptRequest(winner, wt, 'unlock', { resources: ['unity', 'dotnet-out'] });
    assert.ok(rel.ok);
    const again = await ctx.attemptRequest(loser, lt, 'lock', { resources: ['dotnet-out', 'unity'] });
    assert.ok(again.ok, 'loser proceeds after release');
  } finally { await ctx.cleanup(); }
});

test('F3 an old lock whose holder is alive is never expired or stolen', async () => {
  const ctx = await openScenario('F3');
  try {
    await ctx.setup();
    await ctx.s.tick();                               // codex hangs holding unity; claude works T2
    await new Promise((r) => setTimeout(r, 800));
    ctx.processes.set('codex', 'alive');
    ctx.clock.advanceMinutes(240);
    await ctx.s.tick();
    let h = holders(ctx.s.status());
    assert.equal(h.unity, 'codex', 'lock still held after 4 virtual hours');
    const steal = await ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['unity'] });
    assert.equal(steal.ok, false, 'no expiry-based steal');
    h = holders(ctx.s.status());
    assert.equal(h.unity, 'codex');
  } finally { await ctx.cleanup(); }
});

test('F4 crash at lock.grant: after restart the lock is held or free with a journal record, never orphaned', async () => {
  const ctx = await openScenario('F4');
  try {
    await ctx.setup();
    await ctx.round();
    ctx.faults.push({ at: 'lock.grant', onCall: 1 });
    let threw = false;
    try { await ctx.attemptRequest('codex', 'T1', 'lock', { resources: ['unity'] }); } catch (e) { threw = /injected fault/.test(String(e)); }
    assert.ok(threw || ctx.faultLog.some((f) => f.name === 'lock.grant'), 'fault boundary reached');
    await ctx.reopen();
    const h = holders(ctx.s.status());
    assert.deepEqual(ctx.invariants(), []);
    if (h.unity) {
      assert.equal(h.unity, 'codex', 'if held, held by the requester');
      const other = await ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['unity'] });
      assert.equal(other.ok, false);
    } else {
      const other = await ctx.attemptRequest('claude', 'T2', 'lock', { resources: ['unity'] });
      assert.ok(other.ok, 'free lock can be acquired');
    }
  } finally { await ctx.cleanup(); }
});
