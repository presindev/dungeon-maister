import { DatabaseSync } from 'node:sqlite';
import { createHash, randomUUID } from 'node:crypto';
import { assert, VERSION, RULEPACK, validateState, validateCommand, type State, type Command } from '../../packages/contracts/index.ts';
import { createCampaign } from '../../packages/worldgen/index.ts';
import { resolveAction } from '../../packages/rules/engine.ts';
import { selectDM } from '../../packages/dm/offline.ts';
export const hash=(value:unknown)=>createHash('sha256').update(JSON.stringify(value)).digest('hex');
export class Store {
  db: DatabaseSync;
  constructor(path:string) {
    this.db=new DatabaseSync(path);this.db.exec(`PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;
      CREATE TABLE IF NOT EXISTS branches (campaign TEXT NOT NULL, branch TEXT NOT NULL, state TEXT NOT NULL, hash TEXT NOT NULL, PRIMARY KEY(campaign,branch));
      CREATE TABLE IF NOT EXISTS commits (campaign TEXT NOT NULL, branch TEXT NOT NULL, revision INTEGER NOT NULL, command TEXT NOT NULL, request TEXT NOT NULL, events TEXT NOT NULL, state TEXT NOT NULL, hash TEXT NOT NULL, previous_hash TEXT NOT NULL, PRIMARY KEY(campaign,branch,command), UNIQUE(campaign,branch,revision));
      CREATE TABLE IF NOT EXISTS checkpoints (id TEXT PRIMARY KEY, campaign TEXT NOT NULL, branch TEXT NOT NULL, name TEXT NOT NULL, state TEXT NOT NULL, hash TEXT NOT NULL);
    `);
  }
  transaction<T>(fn:()=>T):T {this.db.exec('BEGIN IMMEDIATE');try{const result=fn();this.db.exec('COMMIT');return result;}catch(e){this.db.exec('ROLLBACK');throw e;}}
  write(s:State){this.db.prepare('INSERT INTO branches VALUES (?,?,?,?) ON CONFLICT(campaign,branch) DO UPDATE SET state=excluded.state, hash=excluded.hash').run(s.campaignId,s.branchId,JSON.stringify(s),hash(s));}
  read(campaign:string,branch:string):State {const row=this.db.prepare('SELECT state,hash FROM branches WHERE campaign=? AND branch=?').get(campaign,branch);assert(row,'Save not found.',404);const s=JSON.parse(row.state as string);assert(hash(s)===row.hash,'Save checksum failed. Restore an intact checkpoint or import an export.',409);assert(s.version===VERSION&&s.rulepack===RULEPACK,'Unsupported save version.',409);return s;}
  list(){return this.db.prepare('SELECT state,hash FROM branches ORDER BY rowid DESC').all().map(r=>{try{const s=JSON.parse(r.state as string);return {campaignId:s.campaignId,branchId:s.branchId,title:s.title,hero:s.player.name,revision:s.revision,clock:s.clock,outcome:s.outcome,corrupt:hash(s)!==r.hash};}catch{return {corrupt:true};}});}
  deleteParty(campaign:string){
    assert(typeof campaign==='string'&&/^[a-zA-Z0-9_-]{1,100}$/.test(campaign),'Invalid campaign identity.');
    return this.transaction(()=>{
      const branches=this.db.prepare('DELETE FROM branches WHERE campaign=?').run(campaign).changes;
      this.db.prepare('DELETE FROM commits WHERE campaign=?').run(campaign);
      this.db.prepare('DELETE FROM checkpoints WHERE campaign=?').run(campaign);
      return {deleted:true,campaignId:campaign,branches};
    });
  }
  create(options:{name?:string;premise?:string;tone?:string;pack?:string;seed?:number}={}){const s=createCampaign(randomUUID(),options.seed??new Uint32Array(randomUUID().split('').slice(0,8).map(c=>c.charCodeAt(0))).reduce((a,b)=>(Math.imul(a,31)+b)>>>0,1),options);this.transaction(()=>{this.write(s);this.checkpoint(s.campaignId,s.branchId,'Arrival');});return s;}
  command(c:Command){validateCommand(c);return this.transaction(()=>{
    const old=this.db.prepare('SELECT state,request,hash FROM commits WHERE campaign=? AND branch=? AND command=?').get(c.campaignId,c.branchId,c.commandId);
    if(old){assert(old.request===JSON.stringify(c),'Command ID reused for different input.',409);const s=JSON.parse(old.state as string);assert(hash(s)===old.hash,'Committed result checksum failed.',409);return s;}
    const previous=this.read(c.campaignId,c.branchId);const {state,events}=resolveAction(previous,c,selectDM());
    this.db.prepare('INSERT INTO commits VALUES (?,?,?,?,?,?,?,?,?)').run(c.campaignId,c.branchId,state.revision,c.commandId,JSON.stringify(c),JSON.stringify(events),JSON.stringify(state),hash(state),hash(previous));this.write(state);return state;
  });}
  checkpoint(campaign:string,branch:string,name:string){assert(typeof name==='string'&&name.trim().length>0&&name.length<=80,'Name the checkpoint (1–80 characters).');const s=this.read(campaign,branch);const id=randomUUID();this.db.prepare('INSERT INTO checkpoints VALUES (?,?,?,?,?,?)').run(id,campaign,branch,name.trim(),JSON.stringify(s),hash(s));return {id,name:name.trim(),revision:s.revision};}
  checkpoints(campaign:string){return this.db.prepare('SELECT id,branch,name FROM checkpoints WHERE campaign=? ORDER BY rowid DESC').all(campaign);}
  restore(campaign:string,id:string){return this.transaction(()=>{
    const row=this.db.prepare('SELECT * FROM checkpoints WHERE id=? AND campaign=?').get(id,campaign);
    assert(row,'Checkpoint not found.',404);
    const s:State=JSON.parse(row.state as string);
    assert(hash(s)===row.hash,'Checkpoint checksum failed.',409);
    assert(s.version===VERSION&&s.rulepack===RULEPACK,'Unsupported checkpoint version.',409);
    // Reuse an unchanged timeline, including its exact draft and pending decision.
    // Revision-only UI writes and branch IDs are not a different playable future.
    const checkpointIdentity=(state:State)=>{
      const normalized=structuredClone(state);
      normalized.branchId='checkpoint';normalized.revision=0;
      if(normalized.interruption.pending?.proposal)normalized.interruption.pending.proposal.branchId='checkpoint';
      return hash(normalized);
    };
    const desired=checkpointIdentity(s);
    for(const candidate of this.db.prepare('SELECT state,hash FROM branches WHERE campaign=? ORDER BY rowid DESC').all(campaign)){
      try {
        const head:State=JSON.parse(candidate.state as string);
        if(hash(head)===candidate.hash&&checkpointIdentity(head)===desired)return head;
      } catch { /* A damaged head must not prevent recovery from this intact checkpoint. */ }
    }
    s.branchId=randomUUID();
    if(s.interruption.pending?.proposal)s.interruption.pending.proposal.branchId=s.branchId;
    this.write(s);
    this.checkpoint(s.campaignId,s.branchId,`Fork: ${String(row.name).replace(/^(?:Fork: )+/,'')}`);
    return s;
  });}
  export(campaign:string,branch:string){const state=this.read(campaign,branch);const records=this.db.prepare('SELECT revision,command,request,events,state,hash,previous_hash FROM commits WHERE campaign=? AND branch=? ORDER BY revision').all(campaign,branch);const checkpoints=this.db.prepare('SELECT name,state,hash FROM checkpoints WHERE campaign=? AND branch=? ORDER BY rowid').all(campaign,branch);const payload={version:VERSION,rulepack:RULEPACK,state,records,checkpoints};return {payload,checksum:hash(payload)};}
  import(archive:any){
    assert(archive && archive.payload && hash(archive.payload)===archive.checksum,'Archive checksum failed.');
    const {payload}=archive;assert(payload.version===VERSION&&payload.rulepack===RULEPACK,'Unsupported archive version.');const s=payload.state;validateState(s);
    assert(s&&s.version===VERSION&&s.rulepack===RULEPACK&&Array.isArray(s.map)&&s.map.length===15&&s.map.every((r:any)=>typeof r==='string'&&r.length===23&&/^[#.~=]+$/.test(r)),'Invalid map/version in save.');
    assert(typeof s.campaignId==='string'&&/^[a-zA-Z0-9_-]{1,100}$/.test(s.campaignId)&&typeof s.branchId==='string'&&/^[a-zA-Z0-9_-]{1,100}$/.test(s.branchId),'Invalid save identity.');
    assert(Number.isSafeInteger(s.revision)&&s.revision>=0&&Number.isSafeInteger(s.clock)&&s.clock>=0&&Number.isInteger(s.rng)&&s.rng>=0&&s.rng<=0xffffffff,'Invalid save counters.');
    assert(Array.isArray(payload.records)&&Array.isArray(payload.checkpoints),'Archive records missing.');
    // Replay validation starts from the exported branch root checkpoint, without DM calls or RNG draws.
    let previous:any=null;
    for(const r of payload.records){const current=JSON.parse(r.state);validateState(current);assert(hash(current)===r.hash&&current.revision===r.revision&&current.campaignId===s.campaignId&&current.branchId===s.branchId,'Invalid archived commit.');if(previous)assert(r.previous_hash===previous.hash&&r.revision===previous.revision+1,'Broken event history.');previous=r;}
    for(const cp of payload.checkpoints){const point=JSON.parse(cp.state);validateState(point);assert(hash(point)===cp.hash&&point.campaignId===s.campaignId&&point.branchId===s.branchId,'Invalid checkpoint in archive.');}
    assert(payload.checkpoints.length>0,'Archive lacks a branch root checkpoint.');
    const root=JSON.parse(payload.checkpoints[0].state);
    if(payload.records.length){const first=payload.records[0];assert(first.previous_hash===hash(root)&&first.revision===root.revision+1,'Invalid branch root.');assert(previous.hash===hash(s),'Archive head does not match history.');}else assert(hash(root)===hash(s),'Archive state differs from its root.');
    // Validate executable state shape by a non-mutating UI transition; deeper constraints below.
    assert(s.player&&s.companion&&Array.isArray(s.entities)&&Array.isArray(s.log)&&Array.isArray(s.inventory)&&Array.isArray(s.precedents)&&s.facts&&s.ui&&s.interruption&&Array.isArray(s.interruption.delivered)&&Array.isArray(s.interruption.queue),'Invalid state structure.');
    for(const a of [s.player,s.companion])assert(Number.isFinite(a.x)&&Number.isFinite(a.y)&&['.','='].includes(s.map[Math.round(a.y)]?.[Math.round(a.x)])&&Number.isInteger(a.hp)&&a.hp>=0&&a.hp<=a.maxHp&&typeof a.name==='string'&&a.appearance,'Invalid actor in archive.');
    assert(['marsh-v1','ember-v1'].includes(s.pack)&&['running','announcing','awaitingPlayer','pauseRequested','resuming'].includes(s.interruption.status),'Unsupported presentation/interaction version.');
    return this.transaction(()=>{assert(!this.db.prepare('SELECT 1 FROM branches WHERE campaign=? AND branch=?').get(s.campaignId,s.branchId),'This timeline already exists. Import into a fresh save directory to avoid overwriting it.',409);this.write(s);
      for(const r of payload.records)this.db.prepare('INSERT INTO commits VALUES (?,?,?,?,?,?,?,?,?)').run(s.campaignId,s.branchId,r.revision,r.command,r.request,r.events,r.state,r.hash,r.previous_hash);
      for(const cp of payload.checkpoints)this.db.prepare('INSERT INTO checkpoints VALUES (?,?,?,?,?,?)').run(randomUUID(),s.campaignId,s.branchId,cp.name,cp.state,cp.hash);
      return s;
    });
  }
  replay(campaign:string,branch:string){const archive=this.export(campaign,branch).payload;let state=JSON.parse(archive.checkpoints[0].state as string);for(const r of archive.records){assert(hash(state)===r.previous_hash,'Replay chain mismatch.');state=JSON.parse(r.state as string);assert(hash(state)===r.hash,'Replay state mismatch.');}assert(hash(state)===hash(archive.state),'Replay head mismatch.');return state;}
  close(){this.db.close();}
}
