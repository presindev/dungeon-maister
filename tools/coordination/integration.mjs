import fs from 'node:fs/promises';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { clone, fail, contained, atomic } from './storage.mjs';
import { attempt, tier, PROVIDERS } from './state.mjs';

function command(executable, args, cwd) {
  return new Promise((resolve, reject) => {
    const child = spawn(executable, args, { cwd, stdio: ['ignore','pipe','pipe'], env: { PATH: process.env.PATH, TMPDIR: process.env.TMPDIR, GIT_TERMINAL_PROMPT: '0', GIT_CONFIG_NOSYSTEM: '1' } });
    let stdout = '', stderr = '', bytes = 0;
    const timer = setTimeout(() => child.kill('SIGKILL'), 60000);
    child.stdout.on('data', chunk => { bytes += chunk.length; if (bytes > 1048576) child.kill('SIGKILL'); else stdout += chunk; });
    child.stderr.on('data', chunk => { bytes += chunk.length; if (bytes > 1048576) child.kill('SIGKILL'); else stderr += chunk; });
    child.on('error', e => { clearTimeout(timer); reject(e); });
    child.on('close', code => { clearTimeout(timer); resolve({ code, stdout, stderr }); });
  });
}
async function git(repo, args) { const r = await command('git', ['-c','core.hooksPath=/dev/null',...args], repo); if (r.code !== 0) fail('GIT', r.stderr || r.stdout); return r.stdout.trim(); }

export async function integrateCandidate(s, o) {
  const id = `I-${randomUUID()}`; let task, base, candidate, target, candidateCommit=null, checks=[], solo = false;
  const resources = [...new Set(['integration', ...(o.resources ?? [])])].sort();
  // Avoid holding the state mutex during checks: message/answer delivery remains live.
  await s.serial(async () => {
    task = attempt(s.state, o, false);
    if (s.state.paused || s.state.goal.complete) fail('PAUSED', 'Promotion paused');
    if (task.state !== 'review' || !task.commit) fail('REVIEW', 'Exact reviewed commit required');
    if (!PROVIDERS.includes(o.actor)) fail('ACTOR', 'Integrator must be a worker');
    if (Object.values(task.reviews).some(r => r.approved === false)) fail('FINDINGS', 'Unresolved review findings');
    const approval = task.reviews[o.actor];
    const peer = approval?.approved === true && approval.commit === task.commit && !task.authors.includes(o.actor);
    solo = !peer && task.tier === 'B' && s.solo && task.owner === o.actor && PROVIDERS.filter(w => w !== o.actor).every(w => ['unavailable','cooldown'].includes(s.state.workers[w].state));
    if (!peer && !solo) fail('REVIEW_REQUIRED', 'Independent review required');
    if (solo && Object.keys(s.state.reviewDebts).length >= 5) fail('REVIEW_DEBT', 'Five outstanding unreviewed integrations');
    if (resources.some(k => s.state.locks[k] || s.state.quarantine[k])) fail('RESOURCE_BUSY', 'Integration resources unavailable');
    if (task.run && await s.probe(task.run) !== 'exited') fail('PROCESS_UNCONFIRMED', 'Task worker must stop before candidate verification');
    const next = clone(s.state); next.tasks[task.id].state = 'integrating';
    for (const resource of resources) next.locks[resource] = { task: task.id, owner: o.actor, attempt: task.attempt, generation: task.generation, integration: id };
    next.integrations[id] = { id, task: task.id, state: 'preparing', actor: o.actor };
    await s.commit(next, { op:'integration.prepare', id }); task = clone(task);
  });
  try {
    const repo = await contained(s.root, o.repo);
    if (!Array.isArray(o.checks) || task.requiredChecks.some(name => !o.checks.some(c => c.name === name))) fail('CHECKS', 'All named checks required');
    if (!/^[A-Za-z0-9][A-Za-z0-9_./-]*$/.test(o.branch) || o.branch.includes('..')) fail('BRANCH', 'Unsafe branch');
    base = await git(repo, ['rev-parse','refs/heads/main']); target = await git(repo, ['rev-parse',`${o.branch}^{commit}`]);
    if (target !== task.commit) fail('STALE_REVIEW', 'Task branch differs from reviewed commit');
    const paths = (await git(repo, ['diff','--name-only',base,target])).split('\n').filter(Boolean);
    if (paths.some(p => p.startsWith('dm/coordination/'))) fail('COORDINATION_SCOPE', 'Task modifies canonical coordination records');
    if (tier(paths, task.impact) === 'A' && task.tier !== 'A') fail('TIER_MISMATCH', 'Actual diff requires Tier A review');
    const dirty = await git(repo, ['status','--porcelain']);
    if (dirty) fail('DIRTY_CHECKOUT', 'Candidate promotion requires a clean throwaway repository; preserve owner changes');
    candidate = path.join(s.runtime, 'candidates', id); await fs.mkdir(path.dirname(candidate), {recursive:true});
    await git(repo, ['worktree','add','--detach',candidate,base]);
    // Merge only into isolated candidate; failed merges preserve it for inspection.
    await git(candidate, ['-c','user.name=Coordination candidate','-c','user.email=coordination@localhost','merge','--no-edit','--no-ff',target]);
    const sha = await git(candidate, ['rev-parse','HEAD']); candidateCommit=sha;
    for (const check of o.checks) {
      if (typeof check.command !== 'string' || !Array.isArray(check.args)) fail('CHECK', 'Check executable and argument array required');
      const result = await command(check.command, check.args, candidate); const log = path.join(s.runtime,'logs',id,`${checks.length}.json`); await atomic(log,JSON.stringify(result)); checks.push({name:check.name,commit:sha,command:[check.command,...check.args],exitCode:result.code,log});
      if (result.code !== 0) fail('CHECK_FAILED', `${check.name} failed; candidate retained at ${candidate}`);
    }
    if (await git(candidate,['status','--porcelain'])) fail('GENERATED_DIFF', 'Checks changed candidate; review generated diff before promotion');
    await s.fault('integration.promote', { id, repo, candidate, base, commit:sha });
    await s.serial(async () => {
      const current = attempt(s.state, o, false);
      if (s.state.paused || current.commit !== task.commit) fail('STALE_INTEGRATION', 'Paused or changed candidate');
      if (await git(repo,['rev-parse','refs/heads/main']) !== base) fail('MAIN_MOVED', 'Main advanced; rebuild candidate');
      if (await git(repo,['status','--porcelain'])) fail('DIRTY_CHECKOUT', 'Owner changes appeared; promotion refused');
      if (await git(repo,['symbolic-ref','--short','HEAD']) !== 'main') fail('CHECKOUT', 'Throwaway repository must have main checked out');
      const prepared = clone(s.state); prepared.integrations[id] = { ...prepared.integrations[id], state:'verified', base, commit:sha, candidate, checks };
      await s.commit(prepared,{op:'integration.verified',id});
      await git(repo,['merge','--ff-only',sha]);
      const next = clone(s.state); next.tasks[task.id].state = 'done'; next.tasks[task.id].integratedCommit = sha; delete next.claims[task.id];
      for (const resource of resources) delete next.locks[resource];
      next.integrations[id].state = 'done';
      if (solo) {
        next.reviewDebts[id] = { task:task.id, commit:sha, author:o.actor, state:'independent review pending' };
        const reviewId = `review-${task.id}-${task.attempt}`;
        next.tasks[reviewId] = { id:reviewId,title:`Retrospective review of ${task.id}`,goal:next.goal.id,version:next.goal.version,tier:'A',impact:'review',deps:[],criteria:['Independent review accepted'],requiredChecks:[],state:'ready',attempt:0,generation:0,owner:null,authors:[],history:[],reviews:{},evidence:[],run:null,reviewDebt:id,excludedWorker:o.actor };
      }
      await s.commit(next,{op:'integration.done',id});
    });
    return {ok:true,value:s.status().integrations[id]};
  } catch (e) {
    if (s.poisoned) throw e;
    await s.serial(async () => {
      const next = clone(s.state); next.integrations[id] = { ...next.integrations[id],state:'failed',error:e.message,candidate:candidate ?? null,base:base ?? null,commit:candidateCommit,checks };
      if (next.tasks[task.id]?.state === 'integrating') next.tasks[task.id].state = 'review';
      for (const resource of resources) if (next.locks[resource]?.integration === id) delete next.locks[resource];
      await s.commit(next,{op:'integration.failed',id});
    });
    return {ok:false,error:{code:e.code ?? 'ERROR',message:e.message},integration:id};
  }
}
