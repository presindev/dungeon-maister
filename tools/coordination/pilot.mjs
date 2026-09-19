import { clone, fail } from './storage.mjs';
export const PILOT_LIMITS = Object.freeze({turnsPerWorker:20,windowMs:14400000,minIntervalMs:60000});
export const PILOTS = Object.freeze(['pilot-1','pilot-2']);
export function selectPilot(supervisor,{requestId,id,goal,version,provenance}) {
  return supervisor.request({id:requestId,actor:'owner',op:'pilot.select',goal,version,data:{id,provenance}});
}
// Called only by the reducer after owner and goal/version checks.
export function adoptPilot(state, data, now) {
  if (!PILOTS.includes(data.id) || typeof data.provenance !== 'string' || !data.provenance.trim()) fail('PILOT','Approved pilot ID and owner provenance required');
  if (state.goal.complete) fail('PILOT','Cannot select a pilot on a completed goal');
  const prior = state.pilot;
  if (prior?.id === data.id && prior.goal === state.goal.id && prior.version === state.goal.version) return clone(prior);
  if (prior && (prior.completedAt === undefined || prior.goal === state.goal.id || prior.id === data.id || Object.values(state.workers).some(w=>w.run && w.run.status !== 'exited'))) fail('PILOT_EXISTS','Previous pilot must complete before selecting the next pilot on a new goal');
  const a = state.allowance;
  if (!prior && a && !(a.provenance === 'Bootstrap fake-only defaults' && Object.values(a.used).every(n=>n===0))) fail('ALLOWANCE_EXISTS','Cannot replace a configured or consumed allowance');
  if (prior) {state.pilotHistory ??= [];state.pilotHistory.push({pilot:clone(prior),allowance:clone(a)});}
  state.pilot={id:data.id,goal:state.goal.id,version:state.goal.version,selectedAt:now,provenance:data.provenance};
  state.allowance={...PILOT_LIMITS,provenance:`Owner O4; ${data.id}; ${data.provenance}`,startAt:now,used:{codex:0,claude:0},revision:1,pilot:data.id};
  return clone(state.pilot);
}
