import test from 'node:test';
import assert from 'node:assert/strict';
import { createCampaign, pathTo } from '../packages/worldgen/index.ts';
import { resolveAction } from '../packages/rules/engine.ts';
import { offlineDM, selectDM } from '../packages/dm/offline.ts';
import type { State } from '../packages/contracts/index.ts';
let seq=0;
const command=(s:State,type:string,extra={})=>({campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`cmd-${seq++}`,type,...extra});
const act=(s:State,type:string,extra={})=>resolveAction(s,command(s,type,extra)).state;
const base=()=>createCampaign('test',42);
function quiet(s:State){s.interruption.delivered=['ferryman-call','keeper-challenge','rising-water'];return s;}
test('pure resolution never mutates input and consumes deterministic randomness',()=>{const s=quiet(base());s.player.x=16;s.player.y=7;const copy=structuredClone(s);const c=command(s,'attack');assert.deepEqual(resolveAction(s,c),resolveAction(s,c));assert.deepEqual(s,copy);assert.notEqual(resolveAction(s,c).state.rng,s.rng);});
test('invalid, stale and cross-campaign commands cannot mutate state',()=>{const s=base(),c=command(s,'move',{x:0,y:0});assert.throws(()=>resolveAction(s,c),/walkable/);assert.throws(()=>resolveAction(s,{...c,expectedRevision:2}),/stale/);assert.throws(()=>resolveAction(s,{...c,branchId:'other'}),/Wrong/);assert.throws(()=>resolveAction(s,{...c,type:'grantGold'}),/Unsupported/);assert.equal(s.revision,0);});
test('movement stops before finishing a path at a new conversation',()=>{const s=act(base(),'move',{x:9,y:7});assert.equal(s.player.x,6);assert.equal(s.interruption.status,'awaitingPlayer');assert.equal(s.interruption.pending?.id,'ferryman-call');assert.equal(s.clock,3);assert.throws(()=>act(s,'move',{x:8,y:7}),/paused/);});
test('questions while paused consume no time, RNG, HP, or interruption',()=>{const s=act(base(),'move',{x:9,y:7});const r=act(s,'utterance',{text:'Could I rescue Tamsin?'});assert.equal(r.clock,s.clock);assert.equal(r.rng,s.rng);assert.deepEqual(r.interruption,s.interruption);assert.equal(r.facts.rescued,false);});
test('UI drafts survive interruptions and do not advance mechanical time',()=>{let s=act(base(),'ui',{draft:'I start to…',addressee:'ferryman'});s=act(s,'move',{x:9,y:7});assert.equal(s.ui.draft,'I start to…');const r=act(s,'ui',{draft:'I start to lift the beam'});assert.equal(r.clock,s.clock);assert.equal(r.ui.addressee,'ferryman');});
test('conversation reply resumes without repeating the trigger',()=>{let s=act(base(),'move',{x:9,y:7});s=act(s,'utterance',{text:'I am here.',addressee:'ferryman'});assert.equal(s.interruption.status,'running');s=act(s,'move',{x:8,y:7});assert.equal(s.player.x,8);assert.equal(s.interruption.pending,null);});
test('duplicate simultaneous interruption triggers queue once and preserve clock',()=>{let s=base();s.clock=11;s.player.x=5;s=act(s,'move',{x:9,y:7});assert.equal(s.interruption.pending?.id,'rising-water');assert.equal(s.interruption.queue.length,1);assert.equal(s.interruption.queue[0].id,'ferryman-call');const time=s.clock;s=act(s,'continue');assert.equal(s.interruption.pending?.id,'ferryman-call');assert.equal(s.clock,time);});
test('supplies have one owner and cannot be duplicated',()=>{let s=quiet(base());s.player.x=4;s.player.y=6;s=act(s,'interact',{target:'crate'});assert.deepEqual(s.inventory,['rope','spade','lantern']);assert.throws(()=>act(s,'interact',{target:'crate'}),/empty/);});
test('distant and tool-free digging are rejected',()=>{assert.throws(()=>act(base(),'utterance',{text:'I start digging.'}),/closer/);const s=base();s.player.x=8;s.player.y=5;assert.throws(()=>act(s,'utterance',{text:'I start digging.'}),/spade/);});
test('language and control digging reach identical mechanical outcomes',()=>{let s=quiet(base());s.player.x=8;s.player.y=5;s.inventory=['spade'];const a=act(s,'interact',{target:'sluice'}),b=act(s,'utterance',{text:'I dig out the sluice.'});for(const field of ['facts','inventory','clock','rng','interruption'] as const)assert.deepEqual(a[field],b[field]);});
test('rescue creates bounded, witnessed trust and cannot farm approval',()=>{let s=quiet(base());s.player.x=6;s.player.y=9;s=act(s,'utterance',{text:'I lever the beam off Tamsin.'});assert.equal(s.facts.rescued,true);assert.equal(s.facts.trust,1);s=act(s,'utterance',{text:'You are wonderful',addressee:'companion'});assert.equal(s.facts.trust,1);assert.throws(()=>act(s,'interact',{target:'ferryman'}),/already free/);});
test('creative diversion persists stakes before consuming randomness',()=>{const s=quiet(base());const p=act(s,'utterance',{text:'I howl like a wounded marsh beast to distract the keeper.'});assert.equal(p.rng,s.rng);assert.equal(p.clock,s.clock);assert.equal(p.interruption.pending?.type,'ruling');const r=act(p,'utterance',{text:'yes'});assert.equal(r.precedents.length,1);assert.notEqual(r.rng,p.rng);assert.equal(r.clock,1);assert.equal(r.log.findLast(e=>e.type==='RulingResolved')?.authority,'campaign-ruling');});
test('ruling cancellation spends no resources',()=>{let s=base();s=act(s,'utterance',{text:'I start screaming like a crazy man.'});assert.equal(s.interruption.pending?.type,'ruling');const r=act(s,'utterance',{text:'no'});assert.equal(r.clock,s.clock);assert.equal(r.rng,s.rng);assert.equal(r.interruption.pending,null);});
test('model proposal validation rejects fabricated effects and stale scope',()=>{const s=base();const evil={id:'test',paid:false,interpret:()=>({kind:'ruling' as const,proposal:{campaignId:'other',branchId:'main',expectedRevision:0,intent:'hack',action:'divert',target:'guardian',basis:'',stakes:'',dc:10}})};assert.throws(()=>resolveAction(s,command(s,'utterance',{text:'hack'}),evil),/timeline/);evil.interpret=()=>({kind:'ruling',proposal:{campaignId:s.campaignId,branchId:s.branchId,expectedRevision:0,intent:'hack',action:'grantGold',target:'guardian',basis:'',stakes:'',dc:10}});assert.throws(()=>resolveAction(s,command(s,'utterance',{text:'hack'}),evil),/Unsupported/);});
test('failed adapter leaves input entirely recoverable',()=>{const s=base();s.ui.draft='Something unusual';const before=structuredClone(s);assert.throws(()=>resolveAction(s,command(s,'utterance',{text:s.ui.draft}),{id:'outage',paid:false,interpret(){throw new Error('offline');}}),/offline/);assert.deepEqual(s,before);});
test('questions, hypotheticals, negations, speech and compound actions do not execute',()=>{for(const text of ['Could I attack the keeper?','If I take the bell','I do not attack the keeper','I tell the keeper I will attack','I open the door and then I attack']){const s=base();const r=act(s,'utterance',{text});assert.equal(r.clock,0,text);assert.equal(r.guardianHp,12,text);assert.equal(r.facts.bellTaken,false,text);}});
test('offers and claims never transfer assets or establish world truth',()=>{let s=base();s=act(s,'utterance',{text:'I offer twenty gold for the bell',addressee:'guardian'});assert.deepEqual(s.inventory,[]);assert.equal(s.facts.guardianFriendly,false);s=act(s,'utterance',{text:'I tell the keeper that Tamsin is my brother',addressee:'guardian'});assert.equal(s.facts.rescued,false);});
test('three materially different endings preserve their causal facts',()=>{const outcomes=[];for(const variation of ['rescue','channel','theft']){let s=quiet(base());if(variation==='rescue'){s.player.x=6;s.player.y=9;s=act(s,'interact',{target:'ferryman'});s=act(s,'utterance',{text:'Thank you',addressee:'ferryman'});}if(variation==='channel'){s.player.x=8;s.player.y=5;s.inventory=['spade'];s=act(s,'interact',{target:'sluice'});s=act(s,'utterance',{text:'We can talk',addressee:'guardian'});}if(variation==='theft'){s.player.x=19;s.player.y=8;s.facts.diverted=true;s=act(s,'interact',{target:'bell'});s=act(s,'continue');}s.player.x=2;s.player.y=11;s=act(s,'interact',{target:'exit'});outcomes.push(s.outcome);assert.equal(s.combat,false);}assert.equal(new Set(outcomes).size,3);});
test('negotiated path can resolve bell objective without attacking',()=>{let s=quiet(base());s.player.x=8;s.player.y=5;s.inventory=['spade'];s=act(s,'interact',{target:'sluice'});s=act(s,'utterance',{text:'I hear you.',addressee:'guardian'});s.player.x=15;s.player.y=7;s=act(s,'utterance',{text:'Let us protect the village together.',addressee:'guardian'});assert.equal(s.facts.guardianFriendly,true);s.player.x=19;s.player.y=8;s=act(s,'interact',{target:'bell'});assert.equal(s.guardianHp,12);assert.equal(s.facts.bellTaken,true);});
test('combat retaliation happens in the same atomic command',()=>{let s=quiet(base());s.player.x=16;s.player.y=7;const r=resolveAction(s,command(s,'attack'));assert.ok(r.events.some(e=>e.type==='TurnStarted'));assert.ok(r.events.filter(e=>e.type==='DiceRolled').length>=2);assert.equal(r.state.clock,1);});
test('1,000 seeded maps keep objectives and exits reachable with structural diversity',()=>{const fingerprints=new Set();for(let seed=0;seed<1000;seed++){const s=createCampaign('generation',seed);fingerprints.add(s.map.join(''));for(const e of s.entities)assert.ok(pathTo(s,e.x,e.y).length,`seed ${seed}: ${e.id}`);}assert.equal(fingerprints.size,3);});
test('paid adapter selection is fail-closed',()=>{assert.equal(selectDM().paid,false);assert.throws(()=>selectDM('paid'),/approval/);});
test('playtest: plain and quoted acknowledgements answer the initiating NPC',()=>{
  for(const text of ['I hear you','I say "I hear you"','I say "Indeed"']){
    const s=act(base(),'move',{x:9,y:7}),r=act(s,'utterance',{text});
    assert.equal(r.interruption.pending,null);assert.equal(r.clock,s.clock);assert.equal(r.rng,s.rng);
    assert.equal(r.log.findLast(e=>e.type==='PlayerUtterance')?.data.addressee,'ferryman');
    assert.equal(r.log.findLast(e=>e.type==='NPCSpoke')?.data.speaker,'ferryman');
    assert.match(r.log.findLast(e=>e.type==='NPCSpoke')!.text,/Tamsin/);
    assert.equal(r.log.some(e=>e.text.includes('recorded as speech')),false);
  }
});
test('explicit addressees remain respected while a question leaves the conversation pending',()=>{
  const s=act(base(),'move',{x:9,y:7});
  const r=act(s,'utterance',{text:'I hear you',addressee:'companion'});
  assert.equal(r.log.findLast(e=>e.type==='NPCSpoke')?.data.speaker,'companion');
  const question=act(s,'utterance',{text:'Could I lift the beam?'});
  assert.deepEqual(question.interruption,s.interruption);assert.equal(question.facts.rescued,false);
});
test('playtest: keeper acknowledges an open channel and does not demand it again',()=>{
  let s=quiet(base());s.player.x=8;s.player.y=5;s.inventory=['spade'];
  s=act(s,'interact',{target:'sluice'});s=act(s,'utterance',{text:'I say "Indeed"'});
  assert.equal(s.interruption.pending,null);
  assert.equal(s.log.findLast(e=>e.type==='NPCSpoke')?.data.speaker,'guardian');
  assert.match(s.log.findLast(e=>e.type==='NPCSpoke')!.text,/village is safe/);
  s.interruption.delivered=s.interruption.delivered.filter(id=>id!=='keeper-challenge');
  s.player.x=13;s.player.y=7;s=act(s,'move',{x:15,y:7});
  assert.equal(s.interruption.pending,null);assert.equal(s.player.x,15);
  assert.equal(s.log.some(e=>e.type==='DMInterrupted'&&e.data.trigger==='keeper-challenge'),false);
});
