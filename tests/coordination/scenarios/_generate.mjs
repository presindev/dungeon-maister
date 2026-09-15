// Regenerates scenarios/*.json from the catalogue in docs/review/coordination-test-plan-01.md.
// Run: node tests/coordination/scenarios/_generate.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const dir = path.dirname(fileURLToPath(import.meta.url));
const G = { id: 'G1', criteria: ['c1', 'c2'] };
const T = (id, tier = 'B', deps = [], extra = {}) => ({ id, tier, deps, ...extra });
const turn = (outcome = 'completed', o = {}) => ({ outcome, ...o });
const claim = (task, extra = {}) => ({ op: 'claim', data: { task }, ...extra });
const done = (task, next_action = 'implement', extra = {}) => ({ status: 'yielded', task, next_action, ...extra });
const idle = { status: 'yielded', next_action: 'idle' };
const post = (id, to, body = 'hello', extra = {}) => ({ op: 'post', data: { id, to, type: 'note', body }, ...extra });
const ack = (message, extra = {}) => ({ op: 'ack', data: { message }, ...extra });
const S = [];
const add = (s) => S.push(s);

// A. claims, messages, receipts
add({ id: 'A1', title: 'concurrent claim yields one attempt', goal: G, tasks: [T('T1')], direct: true });
add({ id: 'A2', title: 'duplicate claim request ID produces one transition', goal: G, tasks: [T('T1')], direct: true });
add({ id: 'A3', title: 'duplicate message and duplicate ack processed once', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('completed', { steps: [post('M-fixed', 'claude', 'x', { id: 'RP-1' }), post('M-fixed', 'claude', 'x', { id: 'RP-1' })], result: done('T1') })] },
    claude: { turns: [turn('completed', { steps: [ack('M-fixed', { id: 'RA-1' }), ack('M-fixed', { id: 'RA-1' })], result: idle })] } } });
add({ id: 'A4', title: 'crash at receipt write recovers with one receipt', goal: G, tasks: [T('T1')],
  faults: [{ at: 'receipt.write', onCall: 1 }],
  workers: { codex: { turns: [turn('completed', { steps: [post('M1', 'claude', 'x')], result: done('T1') })] },
    claude: { turns: [turn('completed', { steps: [ack('M1')], result: idle }), turn('completed', { steps: [ack('M1')], result: idle })], repeatLast: true } } });
add({ id: 'A5', title: 'dependency gate and cycle rejection', goal: G, tasks: [T('T1'), T('T2', 'B', ['T1'])], direct: true });
add({ id: 'A6', title: 'empty backlog with unmet criteria schedules planning not completion', goal: G, tasks: [],
  workers: { codex: { turns: [turn('completed', { result: { status: 'yielded', next_action: 'plan' } })], repeatLast: true } } });

// E. quotas and outcome classification
add({ id: 'E1', title: 'quota with retry-after puts worker in cooldown', goal: G, tasks: [T('T1'), T('T2')],
  workers: { codex: { turns: [turn('quota_limited', { retryAfterMinutes: 40 }), turn('completed', { result: done('T1') })], repeatLast: true },
    claude: { turns: [turn('completed', { result: done('T2') }), turn('completed', { result: done('T2', 'continue') })], repeatLast: true } } });
add({ id: 'E2', title: 'quota without retry-after backs off 15/30/60 then unavailable', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('quota_limited')], repeatLast: true } } });
add({ id: 'E3', title: 'both unavailable produce zero launches', goal: G, tasks: [T('T1'), T('T2')],
  workers: { codex: { turns: [turn('quota_limited')], repeatLast: true }, claude: { turns: [turn('quota_limited')], repeatLast: true } } });
add({ id: 'E4', title: 'permission denial preserved, not retried blindly', goal: G, tasks: [T('T1'), T('T2')],
  workers: { codex: { turns: [turn('permission_denied', { operation: 'dotnet test tests/migration/CSharp' }), turn('completed', { result: done('T2') })], repeatLast: true } } });
add({ id: 'E5', title: 'malformed result: one recovery turn then failed attempt, work preserved', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('completed', { result: done('T1'), writes: [{ path: 'notes.txt', content: 'partial' }] }),
    turn('malformed_result', { writes: [{ path: 'more.txt', content: 'partial2' }] }), turn('malformed_result')], repeatLast: true } } });
add({ id: 'E6', title: 'transport error follows the same bounded retry', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('completed', { result: done('T1'), writes: [{ path: 'notes.txt', content: 'p' }] }), turn('transport_error'), turn('transport_error')], repeatLast: true } } });
add({ id: 'E7', title: 'auth or billing uncertainty disables the worker with no fallback', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('auth_uncertain')], repeatLast: true }, claude: { turns: [turn('completed', { result: done('T1') })], repeatLast: true } } });
add({ id: 'E8', title: 'self-reported limit is advisory only', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('completed', { result: done('T1', 'implement', { self_reported_limit: true }) }), turn('completed', { result: done('T1', 'continue') })], repeatLast: true } } });
add({ id: 'E9', title: 'hung turn is cancelled at wall time, outputs preserved', goal: G, tasks: [T('T1')],
  adapters: { codex: { timeoutMs: 700 } },
  workers: { codex: { turns: [turn('hang', { writes: [{ path: 'wip.txt', content: 'wip' }] }), turn('completed', { result: done('T1', 'continue') })], repeatLast: true } } });

// Drafts for the remaining groups: full worker scripts are added with their tests.
const draft = (id, title, extra = {}) => add({ id, title, goal: G, status: 'draft', ...extra });
for (const b of ['journal.append', 'journal.flush', 'projection.rename', 'receipt.write', 'claim.grant', 'lock.grant', 'integration.promote']) {
  draft(`B1-${b.replace('.', '-')}`, `crash at ${b} then restart is atomic`, { faults: [{ at: b, onCall: 1 }], tasks: [T('T1')] });
}
draft('B2', 'torn trailing journal write is recovered', { tasks: [T('T1')] });
draft('B3', 'interior journal corruption fails closed', { tasks: [T('T1'), T('T2')] });
draft('B4', 'missing runtime state with projections quarantines', { tasks: [T('T1')] });
draft('C1', 'late result from revoked generation rejected', { tasks: [T('T1')] });
draft('C2', 'stale generation lock request refused', { tasks: [T('T1')] });
draft('C3', 'stale review authorization cannot integrate', { tasks: [T('T1', 'A')] });
draft('C4', 'approval does not carry over a new commit', { tasks: [T('T1', 'A')] });
draft('D1', 'slow live build is not stolen', { tasks: [T('T1')] });
draft('D2', 'dead worker takeover preserves work', { tasks: [T('T1')] });
draft('D3', 'unverifiable process quarantines resource', { tasks: [T('T1'), T('T2')] });
draft('D4', 'takeover authorship removes independence', { tasks: [T('T1', 'A')] });
draft('F1', 'resource set granted atomically', { tasks: [T('T1'), T('T2')] });
draft('F2', 'opposite-order lock requests do not deadlock', { tasks: [T('T1'), T('T2')] });
draft('F3', 'old lock with live process is not expired', { tasks: [T('T1')] });
draft('F4', 'lock release is durable across crash', { tasks: [T('T1')], faults: [{ at: 'lock.grant', onCall: 2 }] });
draft('G1', 'tier classification uses paths and impact', { tasks: [T('T1', 'B'), T('T2', 'B')] });
draft('G2', 'author cannot approve own review', { tasks: [T('T1', 'A')] });
draft('G3', 'solo Tier B debt cap of five total', { tasks: [1, 2, 3, 4, 5, 6].map((i) => T(`T${i}`)) });
draft('G4', 'outstanding debt blocks completion', { tasks: [T('T1')] });
draft('G5', 'Tier A waits in solo mode', { tasks: [T('T1', 'A'), T('T2')] });
draft('G6', 'exception disabled blocks Tier B solo integration', { tasks: [T('T1')], config: { solo: false } });
draft('H1', 'failed candidate leaves main unchanged', { tasks: [T('T1')] });
draft('H2', 'raced main refuses then rebuilt candidate succeeds', { tasks: [T('T1')] });
draft('H3', 'live mailbox survives integration', { tasks: [T('T1')] });
draft('H4', 'dirty owner file untouched by promotion', { tasks: [T('T1')] });
draft('H5', 'task branch cannot edit dm/coordination', { tasks: [T('T1')] });
draft('H6', 'promotion is fast-forward only', { tasks: [T('T1')] });
draft('I1', 'owner answers survive churn', { tasks: [T('T1')] });
draft('I2', 'conflicting answers preserved and flagged', { tasks: [T('T1')] });
draft('I3', 'question blocks only dependents', { tasks: [T('T1'), T('T2')] });
draft('I4', 'goal revision rejects stale mutations', { tasks: [T('T1')] });
draft('I5', 'pause stops launches and promotions', { tasks: [T('T1')] });
draft('I6', 'completion produces final report and stops', { tasks: [T('T1')] });
draft('J1', 'second supervisor on same root refused', { tasks: [] });
draft('J2', 'restart reconciles before scheduling', { tasks: [T('T1')] });
draft('J3', 'idle costs no launches', { tasks: [] });

for (const f of fs.readdirSync(dir)) if (f.endsWith('.json')) fs.unlinkSync(path.join(dir, f));
for (const s of S) fs.writeFileSync(path.join(dir, `${s.id}.json`), JSON.stringify(s, null, 2) + '\n');
console.log(`${S.length} scenarios written`);
