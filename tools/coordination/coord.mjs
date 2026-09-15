#!/usr/bin/env node
import fs from 'node:fs/promises';
import path from 'node:path';
import { randomUUID } from 'node:crypto';
import { atomic, publish, safeId, exists, fail } from './storage.mjs';
const args = process.argv.slice(2); const flags = {};
for (let i = 0; i < args.length;) { if (args[i].startsWith('--')) { flags[args[i].slice(2)] = args[i+1]; args.splice(i,2); } else i++; }
try {
  const root = flags.root ?? process.env.DM_COORD_ROOT; if (!root || !path.isAbsolute(root)) fail('ROOT', 'Absolute --root required');
  const runtime = path.join(root, 'var/coordination');
  if (args[0] === 'status') { process.stdout.write(await fs.readFile(path.join(runtime, 'records/state.json'), 'utf8')); }
  else {
    const context = process.env.DM_COORD_CONTEXT ? JSON.parse(await fs.readFile(process.env.DM_COORD_CONTEXT, 'utf8')) : {};
    let request;
    if (args[0] === 'request') request = JSON.parse(await fs.readFile(args[1], 'utf8'));
    else {
      const data = args[1] ? JSON.parse(await fs.readFile(args[1], 'utf8')) : {};
      request = { id: flags.id ?? `R-${randomUUID()}`, actor: flags.worker ?? context.actor, goal: flags.goal ?? context.goal, version: Number(flags.version ?? context.version), task: flags.task ?? context.task, attempt: Number(flags.attempt ?? context.attempt), generation: Number(flags.generation ?? context.generation), op: args[0], data };
    }
    safeId(request.id);
    await publish(path.join(runtime, 'requests', `${request.id}.json`), JSON.stringify(request));
    const response = path.join(runtime, 'responses', `${request.id}.json`); const deadline = Date.now() + Number(flags.timeout ?? 10000);
    while (!await exists(response)) { if (Date.now() >= deadline) fail('PENDING', `Request ${request.id} pending; retry with same ID/payload`); await new Promise(r => setTimeout(r,10)); }
    const value = JSON.parse(await fs.readFile(response,'utf8')); process.stdout.write(JSON.stringify(value) + '\n'); if (!value.ok) process.exitCode = 1;
  }
} catch (e) { process.stderr.write(JSON.stringify({ok:false,error:{code:e.code ?? 'ERROR',message:e.message}}) + '\n'); process.exitCode = 1; }
