import { VERSION, RULEPACK, type State } from '../contracts/index.ts';
export function nextRandom(seed: number) { return (Math.imul(seed, 1664525) + 1013904223) >>> 0; }
export function createCampaign(id: string, seed: number, options: {name?: string; premise?: string; tone?: string; pack?: string} = {}): State {
  const variant = seed % 3;
  const map: string[][] = Array.from({length: 15}, (_, y) => Array.from({length: 23}, (_, x) => x === 0 || y === 0 || x === 22 || y === 14 ? '#' : '.'));
  for (let y = 1; y < 14; y++) map[y][11] = '~';
  for (const y of [4, 10]) map[y][11] = '=';
  for (const [x,y] of [[4,3],[4,11],[8,3],[8,11],[16,3],[16,11],[20,3],[20,11]]) map[y][x] = '#';
  if (variant === 1) { map[4][11] = '~'; map[7][11] = '='; }
  if (variant === 2) { map[10][11] = '~'; map[6][11] = '='; }
  const situations = [
    {title:'The Bell That Borrowed Tomorrow', premise:'A drowned shrine rings one day ahead. A ferryman is trapped beneath its landing; its keeper refuses to let the bell fall silent.'},
    {title:'A Debt to the River', premise:'The shrine keeper holds the flood back for an unpaid village. A ferryman has come to steal the bell that seals their debt.'},
    {title:'The Last Light of Mere', premise:'The river is swallowing the old road. A keeper guards the only bell that can guide the missing villagers home.'}
  ];
  const s = situations[variant];
  const branchId = 'main';
  return {
    version: VERSION, rulepack: RULEPACK, campaignId:id, branchId, worldId:`world-${id}`, partyId:`party-${id}`, adventureId:`adventure-${id}`,
    title:s.title, premise: options.premise?.trim() || s.premise, tone:options.tone || 'Wonder & wit', seed, rng:nextRandom(seed), revision:0, clock:0, pack:options.pack || 'marsh-v1',
    map:map.map(row=>row.join('')), variant,
    player:{id:'hero',name:options.name?.trim() || 'Rowan',x:3,y:7,hp:16,maxHp:16,facing:'east',appearance:{body:'warm',hair:'short',outfit:'ranger',weapon:'sword'}},
    companion:{id:'companion',name:'Iona',x:2,y:7,hp:12,maxHp:12,facing:'east',appearance:{body:'deep',hair:'long',outfit:'scholar',weapon:'staff'}},
    entities:[
      {id:'ferryman',name:'Tamsin',kind:'npc',x:7,y:9,description:'A ferryman pinned under a beam beside the water. A loose rope trails from the landing.'},
      {id:'guardian',name:'The Reed Keeper',kind:'guardian',x:17,y:7,description:'An armored keeper stands before the bell. They watch the water, not your purse.'},
      {id:'bell',name:'The tide bell',kind:'bell',x:19,y:7,description:'A bronze bell hangs on a timber frame. Its rope reaches the floor; the frame could carry a person.'},
      {id:'sluice',name:'Silted sluice',kind:'sluice',x:9,y:5,description:'Soft silt blocks a narrow drainage channel. A spade could open it, changing the current.'},
      {id:'crate',name:'Supply crate',kind:'crate',x:5,y:6,description:'An open crate holds a rope, a spade and an oil lantern. Supplies are yours to take once.'},
      {id:'inscription',name:'Weathered inscription',kind:'inscription',x:15,y:5,description:'Words cut into stone, low enough to read. Someone has scraped away the final line.'},
      {id:'exit',name:'Road to Mere',kind:'exit',x:2,y:12,description:'The road back to the village. You can leave with the consequences of your choices.'}
    ],
    facts:{rescued:false,diverted:false,guardianFriendly:false,guardianDefeated:false,bellTaken:false,channelOpen:false,clue:false,trust:0,alarm:0},
    inventory:[],guardianHp:12,combat:false,outcome:null,
    interruption:{status:'running',pending:null,queue:[],delivered:[]},ui:{draft:'',addressee:'dm'},precedents:[],
    log:[{id:'opening',type:'SceneOpened',text:`${s.premise} Iona lowers her lantern. “We should decide what we came here to save.”`,data:{},cause:'creation',authority:'platform'}]
  };
}
export function walkable(s: State, x: number, y: number) { return Number.isInteger(x) && Number.isInteger(y) && ['.','='].includes(s.map[y]?.[x]); }
export function pathTo(s: State, x: number, y: number) {
  if (!walkable(s,x,y)) return [];
  const start={x:Math.round(s.player.x),y:Math.round(s.player.y)};
  const queue = [{...start,path:(start.x===s.player.x&&start.y===s.player.y?[]:[start]) as {x:number;y:number}[]}]; const seen = new Set([`${start.x},${start.y}`]);
  for (let i=0;i<queue.length;i++) {
    const p=queue[i]; if (p.x===x && p.y===y) return p.path;
    for (const [dx,dy] of [[1,0],[0,1],[-1,0],[0,-1]]) {
      const nx=p.x+dx,ny=p.y+dy,key=`${nx},${ny}`;
      if (walkable(s,nx,ny) && !seen.has(key)) {seen.add(key);queue.push({x:nx,y:ny,path:[...p.path,{x:nx,y:ny}]});}
    }
  }
  return [];
}
