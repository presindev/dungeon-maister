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

// B. crash boundaries (fakes: one completed turn per worker; the test injects the fault and restarts)
const work = (task, o = {}) => turn('completed', { result: done(task), ...o });
for (const b of ['journal.append', 'journal.flush', 'projection.rename', 'receipt.write', 'claim.grant', 'lock.grant']) {
  add({ id: `B1-${b.replace('.', '-')}`, title: `crash at ${b} then restart is atomic`, goal: G, tasks: [T('T1')], boundary: b,
    workers: { codex: { turns: [work('T1', { steps: b === 'receipt.write' ? [ack('M-b')] : b === 'lock.grant' ? [{ op: 'lock', data: { resources: ['unity'] } }] : [post('M-b', 'codex', 'to self')] })], repeatLast: true } } });
}
add({ id: 'B2', title: 'torn trailing journal write is recovered', goal: G, tasks: [T('T1')], workers: { codex: { turns: [work('T1')], repeatLast: true } } });
add({ id: 'B3', title: 'interior journal corruption fails closed', goal: G, tasks: [T('T1'), T('T2')], workers: { codex: { turns: [work('T1')], repeatLast: true } } });
add({ id: 'B4', title: 'missing runtime state with projections quarantines', goal: G, tasks: [T('T1')], workers: { codex: { turns: [work('T1')], repeatLast: true } } });

// C. generations
add({ id: 'C1', title: 'late result from revoked generation rejected', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('crashed', { writes: [{ path: 'old.txt', content: 'gen1' }] })] }, claude: { turns: [work('T1', { result: done('T1', 'continue') })], repeatLast: true } } });
add({ id: 'C2', title: 'stale generation lock request refused', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('crashed')] }, claude: { turns: [work('T1', { result: done('T1', 'continue') })], repeatLast: true } } });
add({ id: 'C3', title: 'stale review authorization cannot integrate', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' })], status: 'todo-with-H', workers: {} });
add({ id: 'C4', title: 'approval does not carry over a new commit', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' })],
  workers: { codex: { turns: [work('T1')], repeatLast: true } } });

// D. takeover
add({ id: 'D1', title: 'slow live build is not stolen', goal: G, tasks: [T('T1')], adapters: { codex: { timeoutMs: 120000 } },
  workers: { codex: { turns: [turn('hang', { steps: [{ op: 'lock', data: { resources: ['unity'] } }], writes: [{ path: 'building.txt', content: 'in progress' }] })] }, claude: { turns: [work('T1', { result: done('T1', 'continue') })], repeatLast: true } } });
add({ id: 'D2', title: 'dead worker takeover preserves work', goal: G, tasks: [T('T1')],
  workers: { codex: { turns: [turn('crashed', { writes: [{ path: 'wip.txt', content: 'uncommitted' }] })] }, claude: { turns: [work('T1', { result: done('T1', 'continue') })], repeatLast: true } } });
add({ id: 'D3', title: 'unverifiable process quarantines resource', goal: G, tasks: [T('T1')],   // T2 is proposed by the test after the takeover check
  workers: { codex: { turns: [turn('crashed', { steps: [{ op: 'lock', data: { resources: ['unity'] } }] })] }, claude: { turns: [work('T2')], repeatLast: true } } });
add({ id: 'D4', title: 'takeover authorship removes independence', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' })],
  workers: { codex: { turns: [turn('crashed', { steps: [{ op: 'evidence', data: { name: 'unit', commit: 'a'.repeat(40), command: ['node', '--test'], exitCode: 0, log: 'log.txt' } }], writes: [{ path: 'engine.cs', content: 'substantive' }] })] },
    claude: { turns: [work('T1', { result: done('T1', 'continue') })], repeatLast: true } } });

// F. locks (both tasks assigned in the first round; the test then issues lock requests directly)
const two = { codex: { turns: [work('T1')], repeatLast: true }, claude: { turns: [work('T2')], repeatLast: true } };
add({ id: 'F1', title: 'resource set granted atomically', goal: G, tasks: [T('T1'), T('T2')], workers: two });
add({ id: 'F2', title: 'opposite-order lock requests do not deadlock', goal: G, tasks: [T('T1'), T('T2')], workers: two });
add({ id: 'F3', title: 'old lock with live process is not expired', goal: G, tasks: [T('T1'), T('T2')], adapters: { codex: { timeoutMs: 120000 } },
  workers: { codex: { turns: [turn('hang', { steps: [{ op: 'lock', data: { resources: ['unity'] } }] })] }, claude: { turns: [work('T2')], repeatLast: true } } });
add({ id: 'F4', title: 'lock grant crash is atomic across restart', goal: G, tasks: [T('T1'), T('T2')], workers: two });

// G, H, I, J: generic workers that keep yielding on whatever task the scheduler assigns (no task pinned in the result).
const yielding = { status: 'yielded', next_action: 'implement' };
const generic = (o = {}) => ({ turns: [turn('completed', { result: yielding, ...o })], repeatLast: true });
const one = { codex: generic() };
const both = { codex: generic(), claude: generic() };
add({ id: 'G1', title: 'tier classification uses paths and impact', goal: G, tasks: [T('T1', 'B'), T('T2', 'B')], workers: both });
add({ id: 'G2', title: 'author cannot approve own review', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' })], workers: one });
add({ id: 'G3', title: 'solo Tier B debt cap of five total', goal: G, tasks: [1, 2, 3, 4, 5, 6].map((i) => T(`T${i}`)), workers: one });
add({ id: 'G4', title: 'outstanding debt blocks completion', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'G5', title: 'Tier A waits in solo mode', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' }), T('T2')], workers: one });
add({ id: 'G6', title: 'exception disabled blocks Tier B solo integration', goal: G, tasks: [T('T1')], config: { solo: false }, workers: one });
for (const [id, title] of [['H1', 'failed candidate leaves main unchanged'], ['H2', 'raced main refuses then rebuilt candidate succeeds'], ['H3', 'live mailbox survives integration'], ['H4', 'dirty owner file untouched by promotion'], ['H5', 'task branch cannot edit dm/coordination'], ['H6', 'promotion is fast-forward only']]) {
  add({ id, title, goal: G, tasks: [T('T1')], workers: one });
}
add({ id: 'I1', title: 'owner answers survive churn', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'I2', title: 'conflicting answers preserved and flagged', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'I3', title: 'question blocks only dependents', goal: G, tasks: [T('T1'), T('T2')], workers: both });
add({ id: 'I4', title: 'goal revision rejects stale mutations', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'I5', title: 'pause stops launches and promotions', goal: G, tasks: [T('T1')], workers: both });
add({ id: 'I6', title: 'completion produces final report and stops', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'J1', title: 'second supervisor on same root refused', goal: G, tasks: [], workers: {} });
add({ id: 'J2', title: 'restart reconciles before scheduling', goal: G, tasks: [T('T1')], workers: one });
add({ id: 'J3', title: 'idle costs no launches', goal: G, tasks: [], workers: one });

// Pins for review findings (coordination-review-01.md §3)
add({ id: 'E10', title: 'run allowance and pacing are enforced', goal: G, tasks: [T('T1')], allowance: { turnsPerWorker: 3, windowMinutes: 240, minIntervalMinutes: 1 }, workers: one });
add({ id: 'E11', title: 'permission answer resumes the task and frees the worker meanwhile', goal: G, tasks: [T('T1'), T('T2')],
  workers: { codex: { turns: [turn('permission_denied', { operation: 'dotnet test' }), turn('completed', { result: yielding })], repeatLast: true } } });
add({ id: 'G7', title: 'review findings return the task to its author', goal: G, tasks: [T('T1', 'A', [], { impact: 'engine' })], workers: both });
add({ id: 'I7', title: 'tasks survive a goal revision', goal: G, tasks: [T('T1'), T('T2')], workers: both });
add({ id: 'J4', title: 'stale singleton after a dead owner is recovered', goal: G, tasks: [], workers: {} });
add({ id: 'H7', title: 'crash at integration.promote recovers with main unchanged', goal: G, tasks: [T('T1')], workers: one });

for (const f of fs.readdirSync(dir)) if (f.endsWith('.json')) fs.unlinkSync(path.join(dir, f));
for (const s of S) fs.writeFileSync(path.join(dir, `${s.id}.json`), JSON.stringify(s, null, 2) + '\n');
console.log(`${S.length} scenarios written`);
