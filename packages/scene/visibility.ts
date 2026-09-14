import type {State,Point} from '../contracts/index.ts';
import {clearSegment,length,TORCHES} from './geometry.js';
export function illumination(s:State,p:Point){
  let light=.10; // Moonlight in this roofless shrine. Not a universal vision radius.
  for(const source of [...TORCHES,...(s.inventory.includes('lantern')&&s.lanternLit!==false?[s.player]:[])]){
    const d=length(source,p);if(d<7&&clearSegment(s.map,source,p,0,true))light+=1.8/(1+d*d*.45);
  }
  return Math.min(1,light);
}
export function canSee(s:State,p:Point){
  if(!Number.isFinite(p.x)||!Number.isFinite(p.y)||!s.map[Math.round(p.y)]?.[Math.round(p.x)])return false;
  const d=length(s.player,p);return clearSegment(s.map,s.player,p,0,true)&&(d<=1.5||illumination(s,p)/(1+(d/7)**2)>=.065);
}
export function sight(s:State){return s.map.map((row,y)=>[...row].map((_,x)=>canSee(s,{x,y})));}
export function rememberVisible(s:State){const visible=sight(s);s.explored=s.map.map((row,y)=>[...row].map((tile,x)=>visible[y][x]?tile:s.explored?.[y]?.[x]??'?').join(''));}
export function publicScene(s:State){
  const visible=sight(s),entities=s.entities.filter(e=>canSee(s,e)&&!(e.id==='bell'&&s.facts.bellTaken));
  const {x,y,...companion}=s.companion;
  return {
    version:s.version,rulepack:s.rulepack,campaignId:s.campaignId,branchId:s.branchId,title:s.title,premise:s.premise,revision:s.revision,clock:s.clock,pack:s.pack,
    player:s.player,companion:canSee(s,s.companion)?s.companion:companion,
    map:s.map.map((row,y)=>[...row].map((tile,x)=>visible[y][x]?tile:s.explored?.[y]?.[x]??'?').join('')),
    visibility:visible,light:s.map.map((row,y)=>[...row].map((_,x)=>visible[y][x]?illumination(s,{x,y}):0)),
    entities,facts:s.facts,inventory:s.inventory,lanternLit:s.lanternLit!==false,guardianHp:entities.some(e=>e.id==='guardian')?s.guardianHp:null,
    combat:s.combat,outcome:s.outcome,ui:s.ui,navigation:s.navigation??null,
    interruption:{status:s.interruption.status,pending:s.interruption.pending?{id:s.interruption.pending.id,type:s.interruption.pending.type,text:s.interruption.pending.text}:null},
    // Narration is already delivered knowledge; internal event payloads and queued future dialogue are not.
    log:s.log.filter(e=>e.text&&!(e.type==='DMInterrupted'&&s.interruption.queue.some(q=>q.id===e.data.trigger))).map(({id,type,text,authority,data})=>({id,type,text,authority,...(type==='NPCSpoke'&&['guardian','ferryman','companion'].includes(String(data.speaker))?{speaker:String(data.speaker)}:{})})),
  };
}
