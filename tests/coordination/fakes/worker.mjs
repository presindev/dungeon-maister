#!/usr/bin/env node
// Fake executable worker for coordinator acceptance tests. See ../README.md.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const scenarioPath = process.env.DM_FAKE_SCENARIO;
const worker = process.env.DM_FAKE_WORKER;
const turnFile = process.env.DM_FAKE_TURN_FILE;
const root = process.env.DM_COORD_ROOT;
const cli = process.env.DM_COORD_CLI ?? path.resolve('tools/coordination/coord.mjs');

if (!scenarioPath || !worker || !turnFile || !root) {
  process.stderr.write('fake worker: missing DM_FAKE_SCENARIO, DM_FAKE_WORKER, DM_FAKE_TURN_FILE or DM_COORD_ROOT\n');
  process.exit(64);
}

const scenario = JSON.parse(fs.readFileSync(scenarioPath, 'utf8'));
const turns = scenario.workers?.[worker]?.turns ?? [];
let index = 0;
try { index = Number(fs.readFileSync(turnFile, 'utf8')) || 0; } catch { index = 0; }
fs.writeFileSync(turnFile, String(index + 1));
const turn = turns[index];
if (!turn) {
  process.stderr.write(`fake worker ${worker}: no scripted turn ${index}\n`);
  process.exit(65);
}

const attemptDir = process.env.DM_ATTEMPT_WORKTREE;
for (const w of turn.writes ?? []) {
  if (!attemptDir) break;
  const target = path.join(attemptDir, w.path);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, w.content ?? '');
}

for (const step of turn.steps ?? []) {
  // Argument arrays only; message text is never executed as shell.
  const argv = [cli, step.cmd, ...(step.args ?? []), '--worker', worker, '--root', root];
  const r = spawnSync(process.execPath, argv, { encoding: 'utf8' });
  if (step.expectExit !== undefined && r.status !== step.expectExit) {
    process.stderr.write(`fake worker ${worker}: step ${step.cmd} exit ${r.status}, expected ${step.expectExit}\n${r.stderr}`);
  }
}

switch (turn.outcome) {
  case 'completed': {
    const envelope = {
      status: 'yielded', goal: scenario.goal?.id ?? null, task: null, attempt: null, generation: null,
      next_action: '', messages_written: [], evidence: [], self_reported_limit: false,
      ...turn.result,
    };
    process.stdout.write(JSON.stringify(envelope) + '\n');
    process.exit(0);
  }
  case 'quota_limited': {
    // Placeholder shape; bound to the adapter's documented classification once published.
    const retry = turn.retryAfterMinutes;
    process.stderr.write(`FAKE_QUOTA_LIMIT${retry ? ` retry_after_minutes=${retry}` : ''}\n`);
    process.exit(75);
  }
  case 'permission_denied':
    process.stderr.write(`FAKE_PERMISSION_DENIED operation=${turn.operation ?? 'unspecified'}\n`);
    process.exit(77);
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
    process.stderr.write(`fake worker ${worker}: unknown outcome ${turn.outcome}\n`);
    process.exit(65);
}
