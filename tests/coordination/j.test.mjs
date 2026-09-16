// Group J: supervisor lifecycle. Catalogue §J.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { openScenario, loadImpl } from './harness.mjs';

test('J1 a second supervisor on the same root is refused and touches nothing', async () => {
  const ctx = await openScenario('J1');
  try {
    await ctx.setup();
    const { createSupervisor } = await loadImpl();
    const seqBefore = ctx.s.status().seq;
    let second = null;
    try { second = await createSupervisor({ root: ctx.root, clock: ctx.clock.fn, adapters: {}, solo: true, fault: async () => {}, processStatus: async () => 'exited' }); } catch (e) { assert.match(String(e), /singleton|lock|already|running|ownership/i); }
    assert.equal(second, null, 'second instance rejected');
    assert.equal(ctx.s.status().seq, seqBefore, 'state untouched');
  } finally { await ctx.cleanup(); }
});

test('J2 after a restart the first tick reconciles and launches nothing; the second schedules', async () => {
  const ctx = await openScenario('J2');
  try {
    await ctx.setup();
    await ctx.s.close();
    const { createSupervisor } = await loadImpl();
    ctx.s = await createSupervisor({ root: ctx.root, clock: ctx.clock.fn, adapters: ctxAdapters(ctx), solo: true, fault: async () => {}, processStatus: async () => 'exited' });
    await ctx.s.tick();
    assert.equal(ctx.s.status().launches, 0, 'reconciliation-only first tick');
    await ctx.s.tick(); await ctx.s.drain();
    assert.ok(ctx.s.status().launches >= 1, 'second tick schedules');
  } finally { await ctx.cleanup(); }
});
function ctxAdapters(ctx) {
  // rebuild the same fake adapter config the harness used
  return Object.fromEntries(Object.keys(ctx.scenario.workers ?? {}).map((w) => [w, {
    kind: 'fake', command: process.execPath, args: [new URL('./fakes/worker.mjs', import.meta.url).pathname],
    env: { DM_FAKE_SCENARIO: new URL(`./scenarios/${ctx.id}.json`, import.meta.url).pathname, DM_FAKE_WORKER: w, DM_FAKE_TURN_FILE: `${ctx.root}/turn-${w}` },
    timeoutMs: 5000, maxOutputBytes: 1 << 20,
  }]));
}

test('J3 idle costs nothing: an empty backlog gets at most one planning turn, then no launches across 8 virtual hours', async () => {
  const ctx = await openScenario('J3');
  try {
    await ctx.setup();
    await ctx.round();                                // A6: one planning turn is legitimate
    const after = ctx.s.status().launches;
    assert.ok(after <= 1);
    for (let i = 0; i < 8; i++) { ctx.clock.advanceMinutes(60); await ctx.round(); }
    assert.equal(ctx.s.status().launches, after, 'no repeated planning launches while the planner proposes nothing');
  } finally { await ctx.cleanup(); }
});

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
test('J4 a stale singleton left by a dead supervisor is taken over on reopen and journaled (CF12)', async () => {
  const ctx = await openScenario('J4');
  try {
    await ctx.setup();
    const seq = ctx.s.status().seq;
    // simulate a crash: the lock directory stays, its owner pid is dead
    const lockDir = path.join(ctx.root, 'var', 'coordination', 'supervisor.lock');
    assert.ok(fs.existsSync(lockDir), 'singleton lock exists while running');
    ctx.s.closed = true;                              // abandon without close(); do not release the lock
    const dead = spawnSync(process.execPath, ['-e', 'process.exit(0)']).pid;
    fs.writeFileSync(path.join(lockDir, 'owner.json'), JSON.stringify({ pid: dead, token: 'dead-token' }));
    const { createSupervisor } = await loadImpl();
    let s2 = null;
    try { s2 = await createSupervisor({ root: ctx.root, clock: ctx.clock.fn, adapters: {}, solo: true, fault: async () => {}, processStatus: async () => 'exited' }); }
    catch (e) { assert.fail(`reopen after a dead owner should recover the singleton, got: ${e.message}`); }
    ctx.s = s2;
    await ctx.s.tick();
    assert.ok(ctx.s.status().seq > seq, 'journal continued after takeover of the stale lock');
    const journal = fs.readFileSync(ctx.journalPath(), 'utf8');
    assert.match(journal, /singleton|stale|lock/i, 'stale-lock takeover journaled');
  } finally { await ctx.cleanup(); }
});
