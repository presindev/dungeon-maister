import path from 'node:path';
import { adoptPilot } from './pilot.mjs';
import { clone, fail, safeId } from './storage.mjs';
export const PROVIDERS = ['codex', 'claude'];
const A_IMPACTS = /engine|persistence|save|visibility|security|permission|orchestration|deploy|destruct|golden|fixture|policy|determin/;
export function tier(paths = [], impact = '') {
  if (!Array.isArray(paths) || paths.some(p => typeof p !== 'string' || p.includes('..'))) fail('INVALID_PATHS', 'Invalid changed paths');
  if (paths.some(p => /^(packages\/(engine-csharp|persistence-csharp)|tools\/coordination|dm\/coordination)|GameSession|Visibility|reference-v1\.json|AGENTS\.md|POLICY\.md/.test(p))) return 'A';
  if (!impact || A_IMPACTS.test(impact.toLowerCase())) return 'A';
  return /^(documentation|presentation|test-addition|evidence-retention)$/.test(impact) ? 'B' : 'A';
}
export function initial(adapters) {
  return { seq: 0, goal: null, paused: false, tasks: {}, claims: {}, locks: {}, workers: Object.fromEntries(PROVIDERS.map(w => [w, { state: adapters[w] ? 'available' : 'unavailable', run: null, quotaFailures: 0, launches: 0 }])), messages: {}, receipts: {}, decisions: {}, ownerRequests: {}, ownerAnswers: {}, reviewDebts: {}, launches: 0, requests: {}, integrations: {}, quarantine: {}, allowance: null, pilot: null, launcher: {workers:{}}, sessions: {}, reconciled: false };
}
export function workerBusy(s, worker) {
  return Object.entries(s.claims).some(([id,c]) => c.owner === worker && (s.tasks[id]?.state === 'running' || s.tasks[id]?.state === 'integrating' || (s.tasks[id]?.run && s.tasks[id].run.status !== 'exited') || Object.values(s.locks).some(l => l.task === id)));
}
export function archiveAttempt(s, t, disposition, now) {
  if (t.attempt && !t.history.some(h => h.attempt === t.attempt)) t.history.push(clone({attempt:t.attempt,generation:t.generation,owner:t.owner,worktree:t.worktree,commit:t.commit,run:t.run,evidence:t.evidence,disposition,endedAt:now}));
  for (const [key,lock] of Object.entries(s.locks)) if (lock.task === t.id) { delete s.locks[key]; delete s.quarantine[key]; }
  delete s.claims[t.id]; t.owner=null; t.run=null; t.reviews={}; t.generation++;
}
function requireOwner(r) { if (r.actor !== 'owner') fail('OWNER_REQUIRED', 'Owner provenance required'); }
function requireWorker(r) { if (!PROVIDERS.includes(r.actor)) fail('WORKER_REQUIRED', 'Worker identity required'); }
export function checkGoal(s, r) { if (!s.goal || r.goal !== s.goal.id || r.version !== s.goal.version) fail('STALE_GOAL', 'Goal/version mismatch'); }
export function attempt(s, r, owner = true) {
  checkGoal(s, r); const t = s.tasks[r.task];
  if (!t || t.version !== s.goal.version || t.revisionPending || t.attempt !== r.attempt || t.generation !== r.generation || !s.claims[t.id]) fail('STALE_ATTEMPT', 'Task attempt/generation mismatch');
  if (owner && t.owner !== r.actor) fail('NOT_OWNER', 'Task belongs to another worker');
  return t;
}
function ready(s, t) { return t.deps.every(id => s.tasks[id]?.state === 'done'); }
function noLive(t) { if (t.run && t.run.status !== 'exited') fail('PROCESS_UNCONFIRMED', 'Managed process termination must be confirmed'); }
function grant(s, r, t, root) {
  if (s.paused || s.goal.complete) fail('PAUSED', 'Scheduling paused or goal complete');
  if (t.excludedWorker === r.actor) fail('SELF_REVIEW', 'Author cannot claim retrospective review');
  if (!ready(s, t)) fail('DEPENDENCY', 'Dependencies incomplete');
  if (workerBusy(s, r.actor)) fail('WORKER_BUSY', 'Worker already owns an attempt');
  t.attempt++; if (!t.revoked) t.generation++; t.revoked=false; t.failures=0; t.attemptState='active'; t.recovery=null; t.owner = r.actor; t.state = 'running'; t.run = null; t.commit = null; t.reviews = {}; t.evidence = [];
  t.worktree = path.join(root, 'var/coordination/worktrees', `${t.id}-${t.attempt}`);
  t.authors = [...new Set([...t.authors, r.actor])];
  s.claims[t.id] = { owner: r.actor, attempt: t.attempt, generation: t.generation, worktree: t.worktree };
  return { task: t.id, attempt: t.attempt, generation: t.generation, goal: s.goal.id, version: s.goal.version, worktree: t.worktree };
}
export function reduce(state, r, { root, now }) {
  const s = clone(state); const d = r.data ?? {}; let value = null;
  safeId(r.id); if (!['owner', ...PROVIDERS].includes(r.actor)) fail('ACTOR', 'Unknown actor');
  if (!['goal.set', 'pause', 'resume', 'worker.available', 'allowance.set', 'allowance.extend'].includes(r.op)) checkGoal(s, r);
  switch (r.op) {
    case 'goal.set': {
      requireOwner(r); safeId(d.id);
      if (s.goal && !s.goal.complete) fail('ACTIVE_GOAL', 'Revise or complete the existing goal');
      if (!Array.isArray(d.criteria) || !d.criteria.length || d.criteria.some(c => typeof c !== 'string') || !d.provenance) fail('GOAL', 'Criteria and owner provenance required');
      s.goal = { id: d.id, version: 1, criteria: d.criteria, provenance: d.provenance, evidence: {}, complete: false }; s.paused = false; value = s.goal; break;
    }
    case 'goal.revise': {
      requireOwner(r); if (!Array.isArray(d.criteria) || !d.criteria.length || !d.provenance) fail('GOAL', 'Criteria/provenance required');
      s.goal = { ...s.goal, version: s.goal.version + 1, criteria: d.criteria, provenance: d.provenance, evidence: {}, complete: false }; s.paused = true; s.reconciled = false;
      for (const t of Object.values(s.tasks)) if (!['done','cancelled'].includes(t.state)) { t.beforeRevision=t.state; t.revisionPending=true; t.state='blocked_dependency'; }
      const q=`goal-reconcile-${s.goal.version}`; s.ownerRequests[q]={id:q,body:'Adopt or cancel each pending task for the revised goal, then resume.',tasks:[]};
      value = s.goal; break;
    }
    case 'task.adopt':
    case 'task.cancel': {
      requireOwner(r); const t=s.tasks[d.task]; if (!t || ['done','cancelled'].includes(t.state)) fail('TASK','Unfinished task required'); noLive(t);
      if (t.state === 'integrating' || Object.values(s.locks).some(l=>l.task===t.id && l.integration)) fail('INTEGRATING','Integration must finish before task adoption/cancellation');
      if (d.criteria && (!Array.isArray(d.criteria) || !d.criteria.length || d.criteria.some(c=>typeof c!=='string'))) fail('TASK','Adopted criteria must be nonempty text entries');
      if (r.op === 'task.adopt' && !t.revisionPending) fail('TASK','Task is not pending goal adoption');
      if (s.claims[t.id]) { archiveAttempt(s,t,r.op,now); t.revoked=true; }
      t.state=r.op === 'task.cancel' ? 'cancelled' : 'ready'; t.revisionPending=false; t.attemptState=null; t.recovery=null;
      if (r.op === 'task.adopt') { t.version=s.goal.version; t.goal=s.goal.id; if (d.criteria) t.criteria=clone(d.criteria); }
      value=t; break;
    }
    case 'pilot.select': {
      requireOwner(r); value=adoptPilot(s,d,now); break;
    }
    case 'allowance.set': {
      requireOwner(r);
      const {turnsPerWorker,windowMs,minIntervalMs=1000,provenance}=d;
      if (!Number.isSafeInteger(turnsPerWorker) || turnsPerWorker<1 || !Number.isSafeInteger(windowMs) || windowMs<1 || !Number.isSafeInteger(minIntervalMs) || minIntervalMs<0 || !provenance) fail('ALLOWANCE','Positive limits and owner provenance required');
      if (s.allowance && !(s.allowance.provenance==='Bootstrap fake-only defaults' && Object.values(s.allowance.used).every(n=>n===0))) fail('ALLOWANCE_EXISTS','Use allowance.extend; changing the goal does not reset usage');
      s.allowance={turnsPerWorker,windowMs,minIntervalMs,provenance,startAt:now,used:{codex:0,claude:0},revision:1}; value=s.allowance; break;
    }
    case 'allowance.extend': {
      requireOwner(r); const a=s.allowance;
      if (!a || !d.provenance || !Number.isSafeInteger(d.turnsPerWorker) || d.turnsPerWorker<a.turnsPerWorker || !Number.isSafeInteger(d.windowMs) || d.windowMs<a.windowMs) fail('ALLOWANCE','Extension cannot reset or reduce consumed budget');
      a.turnsPerWorker=d.turnsPerWorker; a.windowMs=d.windowMs; a.provenance=d.provenance; a.revision++; value=a; break;
    }
    case 'goal.evidence': requireOwner(r); if (!s.goal.criteria.includes(d.criterion) || d.accepted !== true || !d.evidence) fail('EVIDENCE', 'Accepted criterion evidence required'); s.goal.evidence[d.criterion] = clone(d); break;
    case 'goal.complete': {
      requireOwner(r);
      if (!s.goal.criteria.every(c => s.goal.evidence[c]?.accepted) || Object.keys(s.reviewDebts).length || Object.values(s.tasks).some(t => !['done','cancelled'].includes(t.state)) || Object.keys(s.locks).length) fail('INCOMPLETE', 'Criteria, tasks, reviews or operations remain incomplete');
      s.goal.complete = true; s.paused = true; if(s.pilot?.goal===s.goal.id && s.pilot.version===s.goal.version) s.pilot.completedAt=now; break;
    }
    case 'pause': requireOwner(r); s.paused = true; break;
    case 'resume': requireOwner(r); if (!s.reconciled || Object.keys(s.quarantine).length || Object.values(s.tasks).some(t=>t.revisionPending)) fail('RECONCILE', 'Reconciliation required'); s.paused = false; break;
    case 'task.propose': {
      requireWorker(r); safeId(d.id); if (s.tasks[d.id]) fail('EXISTS', 'Task exists');
      if (!Array.isArray(d.deps) || d.deps.some(id => !s.tasks[id] || id === d.id)) fail('DEPENDENCY', 'Dependencies must already exist; cycles/forward refs refused');
      if (!d.title || !Array.isArray(d.criteria) || !d.criteria.length || !Array.isArray(d.requiredChecks)) fail('TASK', 'Title, criteria and required checks required');
      s.tasks[d.id] = { ...clone(d), tier: d.tier === 'A' ? 'A' : tier([], d.impact), goal: s.goal.id, version: s.goal.version, state: 'ready', attempt: 0, generation: 0, owner: null, authors: [], history: [], reviews: {}, evidence: [], run: null, createdAt: now }; value = s.tasks[d.id]; break;
    }
    case 'claim': {
      requireWorker(r); const t = s.tasks[d.task];
      if (!t || t.goal !== s.goal.id || t.version !== s.goal.version) fail('TASK', 'Unknown/current task required');
      if (s.claims[t.id] || t.state !== 'ready') fail('CLAIMED', `Task not claimable; owner ${t.owner ?? 'none'}`);
      value = grant(s, r, t, root); break;
    }
    case 'release': {
      const t = attempt(s, r); noLive(t);
      if (Object.values(s.locks).some(l => l.task === t.id)) fail('LOCKED', 'Release locks first');
      t.history.push(clone({ attempt: t.attempt, generation: t.generation, owner: t.owner, worktree: t.worktree, commit: t.commit }));
      delete s.claims[t.id]; t.owner = null; t.state = 'ready'; break;
    }
    case 'takeover': {
      requireWorker(r); const t = s.tasks[d.task]; if (!t || !s.claims[t.id] || t.owner === r.actor) fail('TASK', 'Other worker claim required');
      noLive(t);
      if (t.attemptState !== 'failed' && s.workers[t.owner].state !== 'unavailable') fail('AVAILABLE', 'Healthy attempt still owned by partner');
      if (!t.history.some(h=>h.attempt===t.attempt)) t.history.push(clone({ attempt: t.attempt, generation: t.generation, owner: t.owner, worktree: t.worktree, commit: t.commit, disposition:'failed-takeover' }));
      for (const [k,l] of Object.entries(s.locks)) if (l.task === t.id) delete s.locks[k];
      delete s.claims[t.id]; value = grant(s, r, t, root); break;
    }
    case 'lock': {
      const t = attempt(s, r); const resources = [...new Set(d.resources ?? [])].sort(); if (!resources.length) fail('RESOURCES', 'Resource set required'); resources.forEach(safeId);
      if (resources.some(k => s.quarantine[k] || (s.locks[k] && (s.locks[k].task !== t.id || s.locks[k].generation !== t.generation)))) fail('RESOURCE_BUSY', 'Resource set unavailable; none granted');
      for (const k of resources) s.locks[k] = { task: t.id, owner: r.actor, attempt: t.attempt, generation: t.generation }; value = resources; break;
    }
    case 'unlock': {
      const t = attempt(s, r); noLive(t);
      for (const k of d.resources ?? []) { if (s.locks[k]?.task !== t.id || s.locks[k].generation !== t.generation) fail('NOT_OWNER', 'Resource ownership mismatch'); }
      for (const k of d.resources ?? []) delete s.locks[k]; break;
    }
    case 'post': {
      requireWorker(r); safeId(d.id); if (!PROVIDERS.includes(d.to) || typeof d.body !== 'string' || !d.type) fail('MESSAGE', 'Recipient, type and body required');
      const msg = { ...clone(d), from: r.actor };
      if (s.messages[d.id] && JSON.stringify(s.messages[d.id]) !== JSON.stringify(msg)) fail('ID_REUSE', 'Conflicting message ID');
      s.messages[d.id] = msg; value = msg; break;
    }
    case 'ack': {
      const m = s.messages[d.message]; if (!m || m.to !== r.actor) fail('RECIPIENT', 'Only recipient acknowledges');
      s.receipts[d.message] ??= { message: d.message, actor: r.actor }; break;
    }
    case 'decide': safeId(d.id); if (s.decisions[d.id]) fail('EXISTS', 'Decision immutable'); if (typeof d.body !== 'string') fail('DECISION', 'Body required'); s.decisions[d.id] = { ...clone(d), actor: r.actor }; break;
    case 'ask-owner': {
      safeId(d.id); if (s.ownerRequests[d.id]) fail('EXISTS', 'Question immutable');
      for (const id of d.tasks ?? []) if (!s.tasks[id]) fail('TASK', 'Unknown dependent task');
      s.ownerRequests[d.id] = { ...clone(d), actor: r.actor };
      for (const id of d.tasks ?? []) { if (s.tasks[id].state !== 'blocked_owner') s.tasks[id].beforeOwner = s.tasks[id].state; s.tasks[id].state = 'blocked_owner'; }
      break;
    }
    case 'owner-answer': {
      requireOwner(r); safeId(d.id); if (!s.ownerRequests[d.question] || !d.provenance || typeof d.text !== 'string') fail('ANSWER', 'Question/text/provenance required');
      if (s.ownerAnswers[d.id]) fail('EXISTS', 'Answer immutable'); s.ownerAnswers[d.id] = clone(d);
      const q = s.ownerRequests[d.question]; const texts = new Set(Object.values(s.ownerAnswers).filter(a => a.question === d.question).map(a => a.text));
      q.conflict = texts.size > 1 && d.resolve !== true; q.answer = q.conflict ? null : d.id;
      for (const id of q.tasks ?? []) {
        const t=s.tasks[id]; if (!t || ['done','cancelled'].includes(t.state)) continue;
        const blocked=Object.values(s.ownerRequests).some(other=>(other.tasks??[]).includes(id) && (!other.answer || other.conflict));
        t.state=blocked ? 'blocked_owner' : (s.claims[id] ? (t.beforeOwner === 'review' ? 'review' : 'running') : 'ready');
      } break;
    }
    case 'evidence': {
      const t = attempt(s, r); if (!d.name || !d.commit || !Array.isArray(d.command) || !Number.isInteger(d.exitCode) || !d.log) fail('EVIDENCE', 'Complete check evidence required');
      t.evidence.push(clone(d)); value = d; break;
    }
    case 'review.request': {
      const t = attempt(s, r); if (typeof d.commit !== 'string' || !/^[0-9a-f]{40,64}$/.test(d.commit)) fail('COMMIT', 'Exact commit hash required');
      if ((d.paths ?? []).some(p => p.startsWith('dm/coordination/'))) fail('COORDINATION_SCOPE', 'Ordinary task cannot edit live coordination records');
      t.tier = t.tier === 'A' ? 'A' : tier(d.paths, d.impact); t.paths = d.paths; t.commit = d.commit; t.reviews = {}; t.state = 'review';
      if (t.tier === 'A' && PROVIDERS.every(w => t.authors.includes(w))) {
        const id = `review-${t.id}-${t.attempt}`; s.ownerRequests[id] = { id, body: 'Both providers authored this Tier A task; independent review needed.', tasks: [t.id] };
      }
      for (const reviewer of PROVIDERS.filter(w => !t.authors.includes(w))) {
        const id = `review-${t.id}-${t.attempt}-${reviewer}-${d.commit.slice(0,12)}`;
        s.messages[id] = { id, from:r.actor, to:reviewer, type:'review-request', body:JSON.stringify({task:t.id,attempt:t.attempt,generation:t.generation,commit:t.commit}) };
      }
      break;
    }
    case 'review': {
      requireWorker(r); const t = attempt(s, r, false); if (t.authors.includes(r.actor)) fail('SELF_REVIEW', 'Implementation author is not independent');
      if (d.commit !== t.commit || t.state !== 'review') fail('STALE_REVIEW', 'Review must match current candidate');
      t.reviews[r.actor] = { ...clone(d), actor: r.actor };
      if (d.approved === false) { t.state='running'; t.next_action='Address review findings'; const id=`findings-${t.id}-${t.attempt}-${r.id}`; s.messages[id]={id,from:r.actor,to:t.owner,type:'review-findings',body:JSON.stringify(d)}; }
      break;
    }
    case 'review.debt': {
      requireWorker(r); const debt = s.reviewDebts[d.id];
      if (!debt || debt.author === r.actor || d.commit !== debt.commit || d.approved !== true || !d.evidence) fail('REVIEW_DEBT', 'Independent exact-commit acceptance and evidence required');
      delete s.reviewDebts[d.id];
      for (const t of Object.values(s.tasks)) if (t.reviewDebt === d.id) { t.state='done'; delete s.claims[t.id]; }
      s.decisions[`debt-${d.id}`] = {actor:r.actor,body:JSON.stringify(d)}; break;
    }
    case 'worker.available': requireOwner(r); if (!s.workers[d.worker] || !d.provenance) fail('WORKER', 'Worker/provenance required'); if (s.workers[d.worker].run?.status !== 'exited' && s.workers[d.worker].run) fail('PROCESS_UNCONFIRMED', 'Previous process unresolved'); s.workers[d.worker].state = 'available'; s.workers[d.worker].quotaFailures = 0; s.workers[d.worker].retryAt = 0; break;
    default: fail('OP', `Unknown operation: ${r.op}`);
  }
  return { state: s, value };
}
