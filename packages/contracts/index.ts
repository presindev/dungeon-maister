export const VERSION = 'slice-0.1.0';
export const RULEPACK = 'experimental-situation-v1';
export type Point = { x: number; y: number };
export type Actor = Point & { id: string; name: string; hp: number; maxHp: number; appearance: { body: string; hair: string; outfit: string; weapon: string }; facing: string };
export type Entity = Point & { id: string; name: string; kind: string; description: string };
export type Event = { id: string; type: string; text: string; data: Record<string, unknown>; cause: string; authority: 'platform' | 'campaign-ruling' };
export type Pending = { id: string; type: 'announcement' | 'conversation' | 'ruling'; text: string; proposal?: Proposal };
export type Proposal = { campaignId: string; branchId: string; expectedRevision: number; intent: string; action: string; target?: string; basis: string; stakes: string; dc?: number };
export type Command = { campaignId: string; branchId: string; expectedRevision: number; commandId: string; type: string; target?: string; x?: number; y?: number; text?: string; addressee?: string; draft?: string; action?: 'interact'|'inspect'|'talk'|'attack' };
export type State = {
  version: string; rulepack: string; campaignId: string; branchId: string; worldId: string; partyId: string; adventureId: string;
  title: string; premise: string; tone: string; seed: number; rng: number; revision: number; clock: number; pack: string;
  map: string[]; player: Actor; companion: Actor; entities: Entity[]; variant: number;
  facts: { rescued: boolean; diverted: boolean; guardianFriendly: boolean; guardianDefeated: boolean; bellTaken: boolean; channelOpen: boolean; clue: boolean; trust: number; alarm: number };
  navigation?: {x:number;y:number;target?:string;action?:'interact'|'inspect'|'talk'|'attack'} | null;
  explored?: string[]; lanternLit?: boolean;
  inventory: string[]; guardianHp: number; combat: boolean; outcome: string | null;
  interruption: { status: 'running' | 'pauseRequested' | 'announcing' | 'awaitingPlayer' | 'resuming'; pending: Pending | null; queue: Pending[]; delivered: string[] };
  ui: { draft: string; addressee: string }; log: Event[]; precedents: Proposal[];
};
export class GameError extends Error { status: number; constructor(message: string, status = 400) { super(message); this.status = status; } }
export function assert(value: unknown, message: string, status = 400): asserts value { if (!value) throw new GameError(message, status); }
export function boundedText(value: unknown, max: number, label: string): string { assert(typeof value === 'string' && value.length <= max, `Invalid ${label}.`); return value; }
export function validateCommand(c: Command) {
  assert(c && typeof c === 'object', 'Command required.');
  for (const key of ['campaignId', 'branchId', 'commandId'] as const) assert(typeof c[key] === 'string' && /^[a-zA-Z0-9_-]{1,100}$/.test(c[key]), `Invalid ${key}.`);
  assert(Number.isSafeInteger(c.expectedRevision) && c.expectedRevision >= 0, 'Invalid revision.');
  assert(['move', 'inspect', 'interact', 'attack', 'utterance', 'continue', 'ui', 'acceptRuling', 'cancelRuling', 'navigate', 'advance', 'stop', 'lantern'].includes(c.type), 'Unsupported command.');
  if (c.target !== undefined) boundedText(c.target, 80, 'target');
  if (c.type === 'utterance') assert(boundedText(c.text, 2000, 'utterance').trim(), 'Write something first.');
  if(c.type==='navigate'){assert(c.target!==undefined||(Number.isFinite(c.x)&&Number.isFinite(c.y)),'Choose a destination.');if(c.action!==undefined)assert(['interact','inspect','talk','attack'].includes(c.action),'Invalid approach action.');}
  if (c.type === 'move') assert(Number.isInteger(c.x) && Number.isInteger(c.y), 'A grid destination is required.');
  if (c.draft !== undefined) boundedText(c.draft, 2000, 'draft');
  if (c.addressee !== undefined) boundedText(c.addressee, 80, 'addressee');
}

/** Validate untrusted archive state before it can reach the engine or renderer. */
export function validateState(s: State) {
  assert(s && typeof s==='object' && s.version===VERSION && s.rulepack===RULEPACK,'Unsupported state version.');
  for(const key of ['campaignId','branchId','worldId','partyId','adventureId'] as const)assert(typeof s[key]==='string'&&/^[a-zA-Z0-9_-]{1,100}$/.test(s[key]),`Invalid ${key}.`);
  boundedText(s.title,200,'title');boundedText(s.premise,500,'premise');boundedText(s.tone,60,'tone');
  for(const key of ['seed','rng','revision','clock','guardianHp'] as const)assert(Number.isSafeInteger(s[key])&&s[key]>=0,`Invalid ${key}.`);
  assert(s.seed<=0xffffffff && s.rng<=0xffffffff && s.guardianHp<=12 && [0,1,2].includes(s.variant),'Invalid mechanics counters.');
  assert(['marsh-v1','ember-v1'].includes(s.pack),'Unsupported art pack.');
  assert(Array.isArray(s.map)&&s.map.length===15&&s.map.every(row=>typeof row==='string'&&/^[#.~=]{23}$/.test(row)),'Invalid map.');
  for(const [actor,id,maxHp] of [[s.player,'hero',16],[s.companion,'companion',12]] as const){
    assert(actor&&actor.id===id&&actor.maxHp===maxHp&&Number.isInteger(actor.hp)&&actor.hp>=0&&actor.hp<=maxHp,'Invalid actor resources.');
    assert(Number.isFinite(actor.x)&&Number.isFinite(actor.y)&&['.','='].includes(s.map[Math.round(actor.y)]?.[Math.round(actor.x)]),'Invalid actor position.');
    boundedText(actor.name,60,'actor name');assert(['north','east','south','west'].includes(actor.facing),'Invalid facing.');
    const a=actor.appearance;assert(a&&['warm','deep'].includes(a.body)&&['short','long'].includes(a.hair)&&['ranger','scholar','keeper'].includes(a.outfit)&&['sword','staff','none'].includes(a.weapon),'Invalid appearance.');
  }
  const ids=['ferryman','guardian','bell','sluice','crate','inscription','exit'];
  assert(Array.isArray(s.entities)&&s.entities.length===ids.length&&new Set(s.entities.map(e=>e?.id)).size===ids.length,'Invalid entities.');
  for(const e of s.entities){assert(e&&ids.includes(e.id)&&Number.isInteger(e.x)&&Number.isInteger(e.y)&&['.','='].includes(s.map[e.y]?.[e.x]),'Invalid scene entity.');boundedText(e.name,100,'entity name');boundedText(e.description,1000,'entity description');assert(['npc','guardian','bell','sluice','crate','inscription','exit'].includes(e.kind),'Unknown entity kind.');}
  if(s.explored!==undefined)assert(Array.isArray(s.explored)&&s.explored.length===15&&s.explored.every(row=>typeof row==='string'&&/^[#.~=?]{23}$/.test(row)),'Invalid explored terrain.');
  if(s.lanternLit!==undefined)assert(typeof s.lanternLit==='boolean','Invalid lantern.');
  if(s.navigation){const n=s.navigation;assert(Number.isFinite(n.x)&&Number.isFinite(n.y)&&n.x>=0&&n.x<23&&n.y>=0&&n.y<15&&(!n.target||ids.includes(n.target))&&(!n.action||['interact','inspect','talk','attack'].includes(n.action)),'Invalid journey.');}
  assert(s.facts && typeof s.combat==='boolean'&&(s.outcome===null||typeof s.outcome==='string'),'Invalid campaign facts.');
  for(const key of ['rescued','diverted','guardianFriendly','guardianDefeated','bellTaken','channelOpen','clue'] as const)assert(typeof s.facts[key]==='boolean',`Invalid ${key} fact.`);
  assert([0,1].includes(s.facts.trust)&&Number.isSafeInteger(s.facts.alarm)&&s.facts.alarm>=0,'Invalid relationship/alarm.');
  assert(Array.isArray(s.inventory)&&s.inventory.length<=4&&new Set(s.inventory).size===s.inventory.length&&s.inventory.every(id=>['rope','spade','lantern','tide bell'].includes(id)),'Invalid inventory.');
  assert(s.facts.bellTaken===s.inventory.includes('tide bell')&&s.facts.guardianDefeated===(s.guardianHp===0),'Inconsistent campaign consequences.');
  assert(s.ui&&['dm','ferryman','guardian','companion'].includes(s.ui.addressee),'Invalid conversation addressee.');boundedText(s.ui.draft,2000,'draft');
  assert(s.interruption&&['running','pauseRequested','announcing','awaitingPlayer','resuming'].includes(s.interruption.status)&&Array.isArray(s.interruption.queue)&&Array.isArray(s.interruption.delivered),'Invalid interruption.');
  assert(s.interruption.queue.length<=20&&s.interruption.delivered.every(id=>typeof id==='string'&&id.length<=150),'Invalid trigger history.');
  for(const p of [...s.interruption.queue,...(s.interruption.pending?[s.interruption.pending]:[])]){assert(p&&['announcement','conversation','ruling'].includes(p.type),'Invalid pending decision.');boundedText(p.id,150,'decision ID');boundedText(p.text,3000,'decision text');if(p.type==='ruling')assert(p.proposal&&['swing','divert'].includes(p.proposal.action)&&p.proposal.dc===10&&p.proposal.campaignId===s.campaignId&&p.proposal.branchId===s.branchId,'Invalid pending ruling.');}
  assert((s.interruption.status==='running')===!s.interruption.pending,'Inconsistent pause state.');
  assert(Array.isArray(s.precedents)&&Array.isArray(s.log)&&s.log.length<=100000,'Invalid event history.');
  for(const e of s.log){assert(e&&typeof e.id==='string'&&typeof e.type==='string'&&['platform','campaign-ruling'].includes(e.authority)&&typeof e.cause==='string'&&e.data&&typeof e.data==='object','Invalid event.');boundedText(e.text,6000,'event text');}
}
