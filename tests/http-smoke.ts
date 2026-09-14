// Executed by `node apps/service/server.ts --smoke` in an isolated temporary save directory.
import assert from 'node:assert/strict';
export async function smoke(origin:string) {
  const session=await(await fetch(`${origin}/api/session`)).json();assert.equal(session.paidCallsEnabled,false);
  const post=async(path:string,body:unknown)=>{const r=await fetch(`${origin}${path}`,{method:'POST',headers:{'Content-Type':'application/json','X-Session-Token':session.token},body:JSON.stringify(body)});const value=await r.json();assert.ok(r.ok,JSON.stringify(value));return value;};
  for(const path of ['/','/game.js','/conversation.js','/style.css','/art.js','/geometry.js','/icons.js','/packs/marsh-v1.json','/packs/ember-v1.json']){const r=await fetch(origin+path);assert.equal(r.status,200,path);assert.ok(r.headers.get('content-security-policy')?.includes("connect-src 'self'"));}
  const forbidden=await fetch(`${origin}/api/campaigns`,{method:'POST',headers:{'Content-Type':'application/json'},body:'{}'});assert.equal(forbidden.status,403);
  const xsite=await fetch(`${origin}/api/campaigns`,{method:'POST',headers:{'Content-Type':'application/json','X-Session-Token':session.token,Origin:'https://example.org'},body:'{}'});assert.equal(xsite.status,403);
  const leak=await fetch(`${origin}/apps/service/store.ts`);assert.equal(leak.status,404);
  let s=await post('/api/campaigns',{seed:0,name:'Smoke-test Rowan'}),seq=0;
  const route=(action='')=>`/api/campaigns/${s.campaignId}/${s.branchId}${action?'/'+action:''}`;
  const act=async(type:string,params={})=>{s=await post(route('command'),{campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`smoke-${seq++}`,type,...params});};
  const resume=async()=>{while(s.interruption.pending){if(s.interruption.pending.type==='announcement')await act('continue');else await act('utterance',{text:'I hear you.',addressee:'companion'});}};
  const move=async(x:number,y:number)=>{for(let tries=0;tries<10;tries++){await resume();if(Math.hypot(s.player.x-x,s.player.y-y)<.001)return;await act('navigate',{x,y});for(let steps=0;s.navigation&&steps<100;steps++)await act('advance');}throw new Error('Move did not terminate.');};
  assert.equal('rng' in s,false);assert.ok(s.visibility);assert.ok(s.entities.length<7);
  await act('navigate',{target:'crate',action:'interact'});while(s.navigation)await act('advance');assert.deepEqual(s.inventory,['rope','spade','lantern']);
  await move(6,9);await act('utterance',{text:'I lever the beam off Tamsin.'});assert.equal(s.facts.rescued,true);await resume();
  await move(8,5);await act('utterance',{text:'I dig out the sluice.'});assert.equal(s.facts.channelOpen,true);await resume();
  await move(15,7);await act('utterance',{text:'Let us protect the village together.',addressee:'guardian'});assert.equal(s.facts.guardianFriendly,true);
  await move(19,8);await act('interact',{target:'bell'});assert.equal(s.facts.bellTaken,true);
  await move(2,11);await act('interact',{target:'exit'});assert.equal(s.outcome,'A bell won, a village spared');assert.equal(s.facts.trust,1);
  await act('ui',{draft:'The next chapter waits.',addressee:'companion'});
  const reload=await(await fetch(origin+route())).json();assert.deepEqual(reload,s);
  const cp=await post(route('checkpoint'),{name:'A village spared'});const original=s;
  const unchanged=await post(route('restore'),{id:cp.id});assert.equal(unchanged.branchId,s.branchId);
  await act('ui',{draft:'A different future.'});
  s=await post(route('restore'),{id:cp.id});assert.notEqual(s.branchId,original.branchId);assert.equal(s.ui.draft,'The next chapter waits.');
  const archive=await post(route('export'),{});assert.equal(archive.payload.state.outcome,s.outcome);
  assert.equal((await fetch(origin+route('export'))).status,404);
  const other=await post('/api/campaigns',{seed:1,name:'Keep this party'});
  const deletion=`/api/campaigns/${s.campaignId}/delete`;
  assert.equal((await fetch(origin+deletion,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({campaignId:s.campaignId})})).status,403);
  assert.equal((await fetch(origin+deletion)).status,404);
  await post(deletion,{campaignId:s.campaignId});await post(deletion,{campaignId:s.campaignId});
  assert.equal((await fetch(origin+route())).status,404);
  const shelf=await(await fetch(origin+'/api/campaigns')).json();assert.equal(shelf.length,1);assert.equal(shelf[0].campaignId,other.campaignId);
  console.log('HTTP smoke passed: party deletion and isolation, assets, write protection, continuous travel and complete peaceful encounter, reload, checkpoint fork and export.');
}
