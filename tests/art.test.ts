import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { validatePack,drawActor,drawPortrait,drawWorld,drawMenuScene } from '../apps/game/art.js';
import { createCampaign } from '../packages/worldgen/index.ts';
import { hash } from '../apps/service/store.ts';
const load=(name:string)=>validatePack(JSON.parse(readFileSync(new URL(`../assets/packs/${name}.json`,import.meta.url),'utf8')));
function context(){let count=0;return {ctx:new Proxy({canvas:{width:920,height:600},measureText:(s:string)=>({width:s.length*7}),createRadialGradient:()=>({addColorStop(){}})},{get(target:any,key){return key in target?target[key]:(..._args:unknown[])=>{count++;};},set(target:any,key,value){target[key]=value;return true;}}),count:()=>count};}
test('both original packs render every direction and animation without changing the game',()=>{
  const old=globalThis.matchMedia;globalThis.matchMedia=(()=>({matches:false})) as any;
  try{const s=createCampaign('art-test',21),before=hash(s);for(const name of ['marsh-v1','ember-v1']){const pack=load(name),{ctx,count}=context();for(const facing of pack.directions)for(const state of Object.keys(pack.states)){drawActor(ctx,{...s.player,facing},pack,0,0,32,1000,state);drawActor(ctx,{...s.companion,facing},pack,0,0,32,1160,state);}drawWorld(ctx,s,pack,1000,'bell');drawPortrait(ctx,s.player,pack,96,96);drawPortrait(ctx,s.companion,pack,96,96);drawMenuScene(ctx,pack);assert.ok(count()>1000);}assert.equal(hash(s),before);}finally{globalThis.matchMedia=old;}
});
test('invalid art metadata is refused',()=>{const p=load('marsh-v1');p.states.walk=null;assert.throws(()=>validatePack(p),/Unsupported/);});
