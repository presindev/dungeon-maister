// Group B: crash safety of journal and projections. Catalogue §B.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { openScenario, readScenario, asList } from './harness.mjs';

const BOUNDARIES = ['journal.append', 'journal.flush', 'projection.rename', 'receipt.write', 'claim.grant', 'lock.grant'];

for (const b of BOUNDARIES) {
  const id = `B1-${b.replace('.', '-')}`;
  test(`${id} crash at ${b}: restart yields pre- or post-state, never a mix, and work continues`, async () => {
    const ctx = await openScenario(id);
    try {
      await ctx.setup();
      if (b === 'receipt.write') { // a message must exist before the fake acks it
        const r = await ctx.s.request({ id: 'seed-post', actor: 'claude', goal: 'G1', version: 1, op: 'post', data: { id: 'M-b', to: 'codex', type: 'note', body: 'seed' } });
        assert.ok(r.ok, JSON.stringify(r));
      }
      ctx.armNext(b);                                   // CT3: arm the next call, not call 1
      const armed = ctx.faults.at(-1).onCall;
      let crashed = false;
      try { await ctx.round(); } catch (e) { crashed = /injected fault|closed or recovery/i.test(String(e)); if (!crashed) throw e; }
      assert.ok(crashed, `the newly armed boundary ${b} actually threw`);
      assert.ok(ctx.faultLog.some((f) => f.name === b && f.call === armed), 'the armed call was the one reached');
      await ctx.reopen();
      const st = ctx.s.status();
      assert.deepEqual(ctx.invariants(), [], 'state consistent after replay');
      assert.ok(st.reconciled !== false, 'reconciled after restart');
      // projections match the journal: every task in status has a projection line, every claim a running task
      const tasksMd = fs.existsSync(path.join(ctx.projectionDir(), 'tasks')) ? fs.readdirSync(path.join(ctx.projectionDir(), 'tasks')) : [];
      for (const t of Object.keys(st.tasks ?? {})) assert.ok(tasksMd.some((f) => f.startsWith(t)), `projection for ${t} regenerated`);
      const st2 = await ctx.round(2);
      assert.deepEqual(ctx.invariants(), []);
      assert.ok(st2.launches >= 1, 'scheduling resumed after recovery');
    } finally { await ctx.cleanup(); }
  });
}

test('B2 torn trailing journal record is recovered and retained', async () => {
  const ctx = await openScenario('B2');
  try {
    await ctx.setup();
    await ctx.round();
    await ctx.s.close();
    const jp = ctx.journalPath();
    const buf = fs.readFileSync(jp);
    const lastNl = buf.lastIndexOf(10, buf.length - 2);
    const complete = buf.subarray(0, lastNl + 1);
    fs.writeFileSync(jp, buf.subarray(0, buf.length - 7));  // tear the last record
    await ctx.reopen();
    const replayed = fs.readFileSync(jp);
    assert.ok(replayed.subarray(0, complete.length).equals(complete), 'complete records preserved byte for byte');
    assert.deepEqual(ctx.invariants(), []);
    const retained = fs.readdirSync(path.dirname(jp)).some((f) => f !== 'events.jsonl');
    assert.ok(retained, 'torn tail retained separately for inspection');
    assert.ok(lastNl > 0);
    await ctx.round();
    assert.deepEqual(ctx.invariants(), []);
  } finally { await ctx.cleanup(); }
});

test('B3 interior journal corruption fails closed and preserves artifacts', async () => {
  const ctx = await openScenario('B3');
  try {
    await ctx.setup();
    await ctx.round();
    await ctx.s.close();
    const jp = ctx.journalPath();
    const lines = fs.readFileSync(jp, 'utf8').split('\n');
    assert.ok(lines.length > 4, 'enough records to corrupt an interior one');
    const original = lines.slice();
    lines[2] = lines[2].replace(/"seq"/, '"seX"').slice(0, -3) + 'XYZ';
    fs.writeFileSync(jp, lines.join('\n'));
    let opened = false;
    try { await ctx.reopen(); opened = true; } catch (e) { assert.match(String(e), /corrupt|integrity|checksum|journal/i); }
    assert.equal(opened, false, 'supervisor refuses to open on interior corruption (v0.1 fail-closed)');
    assert.equal(fs.readFileSync(jp, 'utf8'), lines.join('\n'), 'journal file not rewritten');
    assert.equal(original.length, lines.length);
  } finally { await ctx.cleanup(); }
});

test('B4 missing runtime state with existing projections quarantines and launches nothing', async () => {
  const ctx = await openScenario('B4');
  try {
    await ctx.setup();
    await ctx.round();
    await ctx.s.close();
    fs.rmSync(path.join(ctx.root, 'var', 'coordination'), { recursive: true, force: true });
    assert.ok(fs.existsSync(ctx.projectionDir()), 'projections still present');
    await ctx.reopen();
    const st = await ctx.round(3);
    assert.ok(Object.keys(st.quarantine ?? {}).length >= 1 || st.paused === true, 'quarantined or paused');
    assert.equal(st.launches, 0, 'no launches without runtime truth');
    assert.deepEqual(ctx.invariants(), []);
  } finally { await ctx.cleanup(); }
});
