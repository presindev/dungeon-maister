import { writeFileSync } from 'node:fs';
import { createCampaign, nextRandom } from '../../packages/worldgen/index.ts';
import { resolveAction } from '../../packages/rules/engine.ts';
import { routePath, clearSegment } from '../../packages/scene/geometry.js';
import { publicScene } from '../../packages/scene/visibility.ts';
import type { Command, State } from '../../packages/contracts/index.ts';

// Synthetic states only. This never opens the player's database.
const random = [0, 1, 42, 0x7fffffff, 0x80000000, 0xffffffff].map(seed => {
  let rng=seed;
  return {seed, draws:Array.from({length:128},()=>{rng=nextRandom(rng);return {rng,d20:1+Math.floor(rng/4294967296*20)};})};
});
const cases: unknown[]=[];
function capture(name:string,input:State,actions:Partial<Command>[]){
  let state=structuredClone(input);const steps=[];
  for(const [index,action] of actions.entries()){
    const command={campaignId:state.campaignId,branchId:state.branchId,expectedRevision:state.revision,commandId:`${name}-${index}`,type:'inspect',...action};
    const original=state; const before=JSON.stringify(state);
    try {const result=resolveAction(state,command);steps.push({command,result,publicScene:publicScene(result.state)});state=result.state;}
    catch(error){steps.push({command,error:{message:(error as Error).message,status:(error as {status?:number}).status}});}
    if(JSON.stringify(original)!==before)throw new Error('Resolver mutated reference input');
  }
  cases.push({name,input,steps});
}
for(const seed of [0,1,2,42,0xffffffff]){
  const state=createCampaign(`fixture-${seed}`,seed);
  capture(`journey-${seed}`,state,[{type:'ui',draft:'I start to…',addressee:'ferryman'},{type:'move',x:9,y:7},{type:'utterance',text:'Could I rescue Tamsin?'},{type:'utterance',text:'I hear you'},{type:'navigate',x:7.25,y:7.5},{type:'advance'},{type:'stop'}]);
  capture(`diversion-${seed}`,state,[{type:'utterance',text:'I start screaming like a crazy man.'},{type:'utterance',text:'yes'}]);
  const combat=structuredClone(state);combat.player.x=16;combat.player.y=7;combat.interruption.delivered=['ferryman-call','keeper-challenge','rising-water'];
  capture(`combat-${seed}`,combat,Array.from({length:8},()=>({type:'attack'})));
}
const quiet=(seed:number)=>{const s=createCampaign(`extended-${seed}`,seed);s.interruption.delivered=['ferryman-call','keeper-challenge','rising-water'];return s;};
for(const seed of [0,1,2,42,0xffffffff]){
 const supplies=quiet(seed);supplies.player.x=4;supplies.player.y=6;
 capture(`supplies-${seed}`,supplies,[{type:'interact',target:'crate'},{type:'interact',target:'crate'},{type:'lantern'},{type:'lantern'},{type:'inspect',target:'crate'},{type:'ui',draft:'A promise survives…',addressee:'companion'},{type:'utterance',text:'Thank you'},{type:'navigate',target:'ferryman',action:'interact'},...Array.from({length:8},()=>({type:'advance'})),{type:'utterance',text:'I hear you'}]);
 const peaceful=quiet(seed);peaceful.player.x=8;peaceful.player.y=5;peaceful.inventory=['rope','spade','lantern'];
 capture(`peaceful-${seed}`,peaceful,[{type:'interact',target:'sluice'},{type:'utterance',text:'I hear you'},{type:'move',x:15,y:7},{type:'utterance',text:'Let us protect the village together.',addressee:'guardian'},{type:'move',x:19,y:8},{type:'interact',target:'bell'},{type:'move',x:2,y:11},{type:'interact',target:'exit'},{type:'move',x:3,y:11}]);
 const rope=quiet(seed);rope.player.x=18;rope.player.y=8;rope.inventory=['rope'];
 capture(`rope-${seed}`,rope,[{type:'utterance',text:'I swing past the keeper using the rope'},{type:'cancelRuling'},{type:'utterance',text:'I swing past the keeper using the rope'},{type:'acceptRuling'},{type:'inspect',target:'bell'}]);
 const queue=quiet(seed);queue.interruption.delivered=[];queue.clock=11;queue.player.x=5;
 capture(`queue-${seed}`,queue,[{type:'move',x:9,y:7},{type:'ui',draft:'Wait…'},{type:'utterance',text:'Could I rescue Tamsin?'},{type:'continue'},{type:'utterance',text:'I hear you'},{type:'utterance',text:'I offer twenty gold for the bell',addressee:'guardian'},{type:'utterance',text:'I do not attack'},{type:'utterance',text:'I open the door and then I attack'},{type:'utterance',text:'I say hello',addressee:'companion'},{type:'utterance',text:'I dance with the moon'}]);
 const stale=quiet(seed);capture(`invalid-${seed}`,stale,[{type:'move',x:0,y:0},{type:'stop',expectedRevision:999},{type:'stop',branchId:'other'},{type:'grantGold'},{type:'lantern'},{type:'ui',addressee:'villain'},{type:'utterance',text:''}]);
 // F7 coverage (deep-review-01): an already-illegal destination action is refused at navigate time; a legal one starts a journey.
 const wedge=quiet(seed);wedge.player.x=4;wedge.player.y=7;wedge.inventory=['rope','spade','lantern'];
 capture(`wedge-${seed}`,wedge,[{type:'navigate',target:'crate'},{type:'navigate',target:'ferryman'},{type:'advance'},{type:'stop'}]);
 // F7 coverage: a journey whose arrival action became illegal after departure commits the step and stops with the act's reason.
 const arrival=quiet(seed);arrival.player.x=2;arrival.player.y=10;arrival.inventory=['spade'];arrival.navigation={x:5,y:6,target:'crate',action:'interact'};
 capture(`arrival-${seed}`,arrival,Array.from({length:5},()=>({type:'advance'})));
}
const geometry=[];
for(const seed of [0,1,2]){
 const s=createCampaign('geometry',seed);
 for(const end of [{x:7.25,y:7.5},{x:19,y:8},{x:4,y:3},{x:12,y:7},{x:2,y:12}]){
  const start={x:3,y:7},occupied=s.entities.map(({x,y})=>({x,y}));
  geometry.push({map:s.map,start,end,occupied,path:routePath(s.map,start,end,occupied),clear:clearSegment(s.map,start,end,.18),vision:clearSegment(s.map,start,end,0,true)});
 }
}
writeFileSync('tests/migration/reference-v1.json',JSON.stringify({version:1,rulepack:'experimental-situation-v1',random,geometry,cases},null,2)+'\n');
console.log(`Captured ${cases.length} synthetic command traces and ${random.length*128} RNG draws.`);
