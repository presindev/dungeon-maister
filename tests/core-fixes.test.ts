// Regressions for deep-review findings F2 (queued interruption text leak) and F7 (wedged journey).
// Mirrors the C# regressions in tests/migration/CSharp/Program.cs; both runtimes must agree.
import test from 'node:test';
import assert from 'node:assert/strict';
import {createCampaign} from '../packages/worldgen/index.ts';
import {resolveAction} from '../packages/rules/engine.ts';
import {publicScene} from '../packages/scene/visibility.ts';
import type {State} from '../packages/contracts/index.ts';
let seq=0;
const command=(s:State,type:string,extra={})=>({campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`fix-${seq++}`,type,...extra});
const run=(s:State,type:string,extra={})=>resolveAction(s,command(s,type,extra));
const act=(s:State,type:string,extra={})=>run(s,type,extra).state;

test('F2: queued interruption text stays out of the public log until it is delivered',()=>{
  let s=createCampaign('leak',12345);
  s=act(s,'move',{x:4,y:7});s=act(s,'interact',{target:'crate'});
  for(const [x,y] of [[3,7],[3,8],[3,9],[2,9],[3,9],[2,9],[3,9],[2,9],[3,9]])s=act(s,'move',{x,y});
  assert.equal(s.clock,11);
  s=act(s,'interact',{target:'ferryman'});
  assert.equal(s.interruption.pending?.id,'rescue-callback');
  assert.ok(s.interruption.queue.some(q=>q.id==='rising-water'));
  const shown=(state:State)=>publicScene(state).log.some(l=>l.text.includes('cold current'));
  assert.equal(shown(s),false,'undelivered queued interruption text was projected');
  assert.ok(publicScene(s).log.some(l=>l.text.includes('channel under the shrine')),'pending interruption text must remain visible');
  assert.ok(s.log.some(e=>e.type==='DMInterrupted'&&e.text.includes('cold current')),'the committed log still records the queued interruption');
  s=act(s,'utterance',{text:'I hear you'});
  assert.equal(s.interruption.pending?.id,'rising-water');
  assert.equal(shown(s),true,'delivered interruption text must be projected after resume');
});

test('F7: an illegal destination is refused up front and an illegal arrival stops the journey',()=>{
  let s=createCampaign('wedge',12345);
  s=act(s,'move',{x:4,y:7});s=act(s,'interact',{target:'crate'});
  assert.throws(()=>run(s,'navigate',{target:'crate'}),/The crate is empty/);
  // A journey that becomes illegal after departure: start before the crate is empty, then change the condition mid-journey.
  let b=createCampaign('wedge2',12345);
  b=act(b,'move',{x:3,y:9});b=act(b,'move',{x:2,y:10});b=act(b,'navigate',{target:'crate'});
  assert.ok(b.navigation,'expected an in-progress journey after navigate');
  b.inventory.push('spade'); // test-only stand-in for a ruling or other effect changing the world mid-journey; resolveAction clones its input
  let last:ReturnType<typeof run>|undefined;
  for(let i=0;b.navigation&&i<10;i++){last=run(b,'advance');b=last.state;}
  assert.equal(b.navigation,null,'journey survived an illegal arrival');
  assert.ok(last!.events.some(e=>e.type==='TravelStopped'&&e.text.startsWith('The crate is empty')),'illegal arrival must stop with the act\'s reason');
  assert.ok(!last!.events.some(e=>e.type==='TravelArrived'),'a refused arrival is not an arrival');
});
