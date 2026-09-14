import test from 'node:test';
import assert from 'node:assert/strict';
import {createCampaign} from '../packages/worldgen/index.ts';
import {resolveAction} from '../packages/rules/engine.ts';
import {canSee,publicScene,rememberVisible} from '../packages/scene/visibility.ts';
import {routePath,clearSegment,length} from '../packages/scene/geometry.js';
import {Store} from '../apps/service/store.ts';
import {validateState,type State} from '../packages/contracts/index.ts';
let seq=0;
const command=(s:State,type:string,extra={})=>({campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`explore-${seq++}`,type,...extra});
const act=(s:State,type:string,extra={})=>resolveAction(s,command(s,type,extra)).state;
const quiet=()=>{const s=createCampaign('explore',0);s.interruption.delivered=['rising-water','ferryman-call','keeper-challenge'];return s;};
const finish=(s:State)=>{for(let i=0;s.navigation&&i<60;i++)s=act(s,'advance');assert.equal(s.navigation,null);return s;};
test('continuous navigation routes around walls, cuts no corners, and reaches an exact point',()=>{
 const map=['########','#..#...#','#..#...#','#......#','########'],start={x:1,y:1},end={x:5.2,y:1.1};
 const path=routePath(map,start,end);assert.ok(path.length>1);assert.deepEqual(path.at(-1),end);let from=start;for(const p of path){assert.ok(clearSegment(map,from,p,.18));from=p;}
 assert.equal(clearSegment(['####','#.##','##.#','####'],{x:1,y:1},{x:2,y:2},.18),false);
 let s=quiet();s=finish(act(s,'navigate',{x:3.37,y:8.23}));assert.ok(length(s.player,{x:3.37,y:8.23})<.001);validateState(s);
});
test('one-click approach collects supplies and exact retries never duplicate arrival',()=>{
 const store=new Store(':memory:');try{let s=store.create({seed:0});const c=command(s,'navigate',{target:'crate',action:'interact'});s=store.command(c);assert.deepEqual(store.command(c),s);while(s.navigation)s=store.command(command(s,'advance'));assert.deepEqual(s.inventory,['rope','spade','lantern']);assert.equal(s.log.filter(e=>e.type==='ItemsTransferred').length,1);}finally{store.close();}
});
test('conversation interruption cancels the entire approach before its action',()=>{
 let s=createCampaign('explore',0);s.player.x=5;s.player.y=9;s.ui.draft='I was going to say…';
 s=act(s,'navigate',{target:'ferryman',action:'interact'});for(let i=0;s.navigation&&i<10;i++)s=act(s,'advance');
 assert.equal(s.interruption.pending?.id,'ferryman-call');assert.equal(s.navigation,null);assert.equal(s.facts.rescued,false);assert.equal(s.ui.draft,'I was going to say…');
 s=act(s,'utterance',{text:'I hear you'});const position={...s.player};s=act(s,'advance');assert.deepEqual(s.player,position);assert.equal(s.facts.rescued,false);
});
test('combat stops automatic movement after one response instead of spending successive turns',()=>{
 let s=quiet();s.player.x=15;s.player.y=7;s.combat=true;s=act(s,'navigate',{x:15,y:10});assert.equal(s.navigation,null);assert.equal(s.clock,1);assert.ok(length(s.player,{x:15,y:7})<=1.001);
});
test('walls and closed corners occlude vision independently of distance and light',()=>{
 const s=quiet();s.player.x=3;s.player.y=3;s.inventory=['lantern'];assert.equal(canSee(s,{x:5,y:3}),false);assert.equal(canSee(s,{x:3,y:5}),true);
 s.map[4]=s.map[4].slice(0,3)+'#'+s.map[4].slice(4);assert.equal(canSee(s,{x:4,y:4}),false);
});
test('carried illumination reveals distant detail and cannot shine through stone',()=>{
 const s=quiet();s.player.x=2;s.player.y=12;const target={x:8,y:12};s.inventory=['lantern'];s.lanternLit=false;const dark=canSee(s,target);s.lanternLit=true;assert.equal(dark,false);assert.equal(canSee(s,target),true);
 s.map[12]=s.map[12].slice(0,4)+'#'+s.map[12].slice(5);assert.equal(canSee(s,target),false);
});
test('normal projection excludes hidden actors, internal RNG, future queues and event payloads',()=>{
 const s=quiet();s.entities.find(e=>e.id==='guardian')!.x=21;s.entities.find(e=>e.id==='guardian')!.y=13;
 s.interruption.queue.push({id:'secret',type:'announcement',text:'UNDELIVERED SECRET'});s.log.push({id:'payload',type:'Moved',text:'',data:{secret:'UNDELIVERED SECRET'},cause:'test',authority:'platform'});
 const view=publicScene(s),json=JSON.stringify(view);assert.equal(view.entities.some(e=>e.id==='guardian'),false);assert.equal(json.includes('UNDELIVERED SECRET'),false);assert.equal('rng' in view,false);assert.equal('seed' in view,false);assert.equal('precedents' in view,false);assert.equal(view.guardianHp,null);
 assert.throws(()=>act(s,'navigate',{target:'guardian',action:'attack'}),/cannot see/);assert.throws(()=>act(s,'inspect',{target:'guardian'}),/cannot see/);
});
test('explored terrain survives losing line of sight but unseen people do not',()=>{
 const s=quiet();s.player.x=17;s.player.y=7;s.inventory=['lantern'];rememberVisible(s);assert.ok(publicScene(s).entities.some(e=>e.id==='guardian'));
 s.player.x=2;s.player.y=12;rememberVisible(s);const view=publicScene(s);assert.equal(view.map[7][17],'.');assert.equal(view.visibility[7][17],false);assert.equal(view.entities.some(e=>e.id==='guardian'),false);
});
test('fractional positions, explored map and pending journey survive archive roundtrip',()=>{
 const a=new Store(':memory:'),b=new Store(':memory:');try{let s=a.create({seed:0});s=a.command(command(s,'navigate',{x:3.3,y:10.2}));assert.ok(s.navigation);const imported=b.import(a.export(s.campaignId,s.branchId));assert.deepEqual(imported,s);assert.deepEqual(b.replay(s.campaignId,s.branchId),s);s=b.command(command(s,'stop'));assert.equal(s.navigation,null);}finally{a.close();b.close();}
});

test('delivered dialogue exposes only an allowlisted speaker, never the event payload',()=>{
 const s=quiet();s.log.push({id:'speech',type:'NPCSpoke',text:'I hear you.',data:{speaker:'companion',secret:'PRIVATE'},cause:'test',authority:'platform'});
 const event=publicScene(s).log.find(e=>e.id==='speech')!;assert.equal(event.speaker,'companion');assert.equal('data' in event,false);assert.equal(JSON.stringify(event).includes('PRIVATE'),false);
 s.log.at(-1)!.data.speaker='PRIVATE';assert.equal('speaker' in publicScene(s).log.at(-1)!,false);
});
test('a yielded keeper acknowledges defeat without reopening negotiation',()=>{
 let s=quiet();s.facts.guardianDefeated=true;s.guardianHp=0;s.facts.channelOpen=true;
 s=act(s,'utterance',{text:'hi',addressee:'guardian'});assert.match(s.log.findLast(e=>e.type==='NPCSpoke')!.text,/I have yielded/);assert.equal(s.facts.guardianFriendly,false);assert.equal(s.combat,false);
});
