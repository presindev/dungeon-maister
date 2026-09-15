#!/usr/bin/env node
// Fake executable worker for coordinator acceptance tests. Contract: ../README.md and
// tools/coordination/README.md ("Executable fake adapters"). Never forwards credentials, never runs shell strings.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const env = process.env;
const scenarioPath = env.DM_FAKE_SCENARIO;
const worker = env.DM_FAKE_WORKER;
const turnFile = env.DM_FAKE_TURN_FILE;
const root = env.DM_COORD_ROOT;
const cli = env.DM_COORD_CLI;
const attemptDir = env.DM_ATTEMPT_WORKTREE;

function die(code, msg) { process.stderr.write(`fake worker ${worker ?? '?'}: ${msg}\n`); process.exit(code); }
if (!scenarioPath || !worker || !turnFile || !root) die(64, 'missing DM_FAKE_SCENARIO, DM_FAKE_WORKER, DM_FAKE_TURN_FILE or DM_COORD_ROOT');

const scenario = JSON.parse(fs.readFileSync(scenarioPath, 'utf8'));
const script = scenario.workers?.[worker] ?? {};
const turns = script.turns ?? [];
let index = 0;
try { index = Number(fs.readFileSync(turnFile, 'utf8')) || 0; } catch { index = 0; }
fs.writeFileSync(turnFile, String(index + 1));
let turn = turns[index];
if (!turn && script.repeatLast && turns.length) turn = turns[turns.length - 1];
if (!turn) die(65, `no scripted turn ${index}`);

let context = {};
if (env.DM_COORD_CONTEXT) { try { context = JSON.parse(fs.readFileSync(env.DM_COORD_CONTEXT, 'utf8')); } catch (e) { die(66, `unreadable DM_COORD_CONTEXT: ${e.message}`); } }
const scope = {
  goal: context.goal ?? scenario.goal?.id, version: context.version ?? 1,
  task: context.task, attempt: context.attempt, generation: context.generation,
};

const logDir = path.join(root, 'fake-log');
fs.mkdirSync(logDir, { recursive: true });
const logFile = path.join(logDir, `${worker}.jsonl`);
const log = (entry) => fs.appendFileSync(logFile, JSON.stringify({ turn: index, ...entry }) + '\n');
log({ event: 'start', outcome: turn.outcome, context: scope });

for (const w of turn.writes ?? []) {
  if (!attemptDir) { log({ event: 'write-skipped', path: w.path, reason: 'no DM_ATTEMPT_WORKTREE' }); continue; }
  const target = path.join(attemptDir, w.path);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, w.content ?? '');
  log({ event: 'write', path: target });
}

const ATTEMPT_OPS = new Set(['release', 'lock', 'unlock', 'evidence', 'review.request', 'review']);
(turn.steps ?? []).forEach((step, i) => {
  if (!cli) { log({ event: 'step-skipped', op: step.op, reason: 'no DM_COORD_CLI' }); return; }
  const envelope = { id: step.id ?? `${worker}-t${index}-s${i}-${process.pid}`, actor: worker, op: step.op, data: step.data ?? {} };
  const needsGoal = step.scope !== 'none' && !['pause', 'resume'].includes(step.op);
  if (needsGoal) { envelope.goal = scope.goal; envelope.version = scope.version; }
  if (ATTEMPT_OPS.has(step.op) || step.scope === 'attempt') {
    envelope.task = step.task ?? scope.task; envelope.attempt = step.attempt ?? scope.attempt; envelope.generation = step.generation ?? scope.generation;
  }
  Object.assign(envelope, step.envelope ?? {});
  const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'dm-fake-req-')), 'request.json');
  fs.writeFileSync(file, JSON.stringify(envelope));
  const r = spawnSync(process.execPath, [cli, '--root', root, '--worker', worker, 'request', file], { encoding: 'utf8', env: { PATH: env.PATH, DM_COORD_ROOT: root } });
  let response = null;
  try { response = JSON.parse(r.stdout); } catch { response = { unparsed: r.stdout, stderr: r.stderr, status: r.status }; }
  log({ event: 'step', op: step.op, request: envelope, response, exit: r.status });
  if (step.op === 'claim' && response?.ok && response.value) {
    const v = response.value;
    scope.task = v.task ?? envelope.data.task; scope.attempt = v.attempt ?? scope.attempt; scope.generation = v.generation ?? scope.generation;
  }
  if (step.expectOk !== undefined && Boolean(response?.ok) !== step.expectOk) log({ event: 'unexpected', op: step.op, expectedOk: step.expectOk });
});

switch (turn.outcome) {
  case 'completed': {
    const envelope = {
      status: 'yielded', goal: scope.goal ?? null, task: scope.task ?? null, attempt: scope.attempt ?? null, generation: scope.generation ?? null,
      next_action: '', messages_written: [], evidence: [], self_reported_limit: false, ...(turn.result ?? {}),
    };
    log({ event: 'result', envelope });
    process.stdout.write(JSON.stringify(envelope) + '\n');
    process.exit(0);
  }
  case 'quota_limited':
    process.stderr.write(`FAKE_QUOTA_LIMIT${turn.retryAfterMinutes ? ` retry_after_minutes=${turn.retryAfterMinutes}` : ''}\n`);
    process.exit(75);
  case 'permission_denied':
    process.stderr.write(`FAKE_PERMISSION_DENIED operation=${turn.operation ?? 'unspecified'}\n`);
    process.exit(77);
  case 'auth_uncertain':
    process.stderr.write('FAKE_AUTH_UNCERTAIN\n');
    process.exit(78);
  case 'malformed_result':
    process.stdout.write('{"status": "yielded", "task": \n');
    process.exit(0);
  case 'transport_error':
    process.stderr.write('FAKE_TRANSPORT_ERROR\n');
    process.exit(69);
  case 'crashed':
    process.exit(134);
  case 'hang':
    setInterval(() => {}, 1 << 30);
    break;
  default:
    die(65, `unknown outcome ${turn.outcome}`);
}
