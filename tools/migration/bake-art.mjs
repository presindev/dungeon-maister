// Rasterize the existing original artwork; no generated or third-party game art.
import {createRequire} from 'node:module';
import {mkdirSync,readFileSync,writeFileSync} from 'node:fs';
import {drawWorld,drawActor,drawPortrait,drawMenuScene} from '../../apps/game/art.js';
import {createCampaign} from '../../packages/worldgen/index.ts';
const require=createRequire(import.meta.url);
const {createCanvas}=require('../../var/art-toolchain/node_modules/@napi-rs/canvas');
globalThis.matchMedia=()=>({matches:false});
const output='apps/unity/Assets/Resources/Art';mkdirSync(output,{recursive:true});
const save=(name,canvas)=>writeFileSync(`${output}/${name}.png`,canvas.toBuffer('image/png'));
for(const packId of ['marsh-v1','ember-v1']){
 const pack=JSON.parse(readFileSync(`assets/packs/${packId}.json`,'utf8'));
 for(let variant=0;variant<3;variant++)for(const drained of [false,true]){
  const s=createCampaign('bake',variant);s.facts.channelOpen=drained;
  const c=createCanvas(736,480);drawWorld(c.getContext('2d'),s,pack,0,null,{}, {bake:'terrain'});save(`${packId}-terrain-${variant}-${drained?1:0}`,c);
 }
 const s=createCampaign('bake',0);
 const actors=[s.player,s.companion,{id:'ferryman',appearance:{body:'warm',hair:'short',outfit:'scholar',weapon:'none'}},{id:'guardian',appearance:{body:'warm',hair:'short',outfit:'keeper',weapon:'staff'}}];
 for(const actor of actors){
  const portrait=createCanvas(192,192);drawPortrait(portrait.getContext('2d'),actor,pack,192,192);save(`${packId}-portrait-${actor.id}`,portrait);
  for(const facing of ['north','east','south','west'])for(const state of ['idle','walk','attack','hit','interact','incapacitated'])for(let frame=0;frame<(state==='walk'?2:1);frame++){
   const c=createCanvas(40,40);drawActor(c.getContext('2d'),{...actor,facing},pack,4,4,32,frame*160,state);save(`${packId}-actor-${actor.id}-${facing}-${state}-${frame}`,c);
  }
 }
 for(const entity of s.entities.filter(e=>!['ferryman','guardian'].includes(e.id)))for(const changed of [false,true]){
  const c=createCanvas(736,480),ctx=c.getContext('2d');const input=structuredClone(s);input.entities=[{...entity,x:2,y:2}];input.facts.channelOpen=changed;input.facts.bellTaken=changed;input.inventory=changed?['spade']:[];
  drawWorld(ctx,input,pack,0,null,{}, {bake:'props'});
  const cropped=createCanvas(96,96);cropped.getContext('2d').drawImage(c,32,16,96,96,0,0,96,96);save(`${packId}-prop-${entity.id}-${changed?1:0}`,cropped);
 }
 const menu=createCanvas(960,600);drawMenuScene(menu.getContext('2d'),pack);save(`${packId}-menu`,menu);
}
console.log('Exported original terrain, props, actor animations, portraits and menu art for both packs.');
