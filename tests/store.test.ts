import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { Store,hash } from '../apps/service/store.ts';
const cmd=(s:any,type:string,extra={})=>({campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`id-${s.revision}`,type,...extra});
test('atomic commits deduplicate exact retries and reject ID reuse',()=>{const store=new Store(':memory:');try{const s=store.create({seed:1}),c=cmd(s,'move',{x:4,y:7});const one=store.command(c),two=store.command(c);assert.deepEqual(one,two);assert.equal(store.read(s.campaignId,s.branchId).clock,1);assert.throws(()=>store.command({...c,x:5}),/reused/);assert.throws(()=>store.command({...c,commandId:'new'}),/stale/);}finally{store.close();}});
test('invalid command rolls back the whole write',()=>{const store=new Store(':memory:');try{const s=store.create({seed:1});assert.throws(()=>store.command(cmd(s,'interact',{target:'bell'})),/closer/);assert.deepEqual(store.read(s.campaignId,s.branchId),s);assert.equal(store.db.prepare('SELECT count(*) AS n FROM commits').get()!.n,0);}finally{store.close();}});
test('disk restart restores pending conversation, draft, RNG, clock and evidence exactly',()=>{const path=join(mkdtempSync(join(tmpdir(),'dm-save-')),'save.sqlite');let store=new Store(path);let s=store.create({seed:21});s=store.command(cmd(s,'ui',{draft:'I bring a rope',addressee:'ferryman'}));s=store.command(cmd(s,'move',{x:9,y:7}));store.close();store=new Store(path);try{assert.deepEqual(store.read(s.campaignId,s.branchId),s);assert.deepEqual(store.replay(s.campaignId,s.branchId),s);}finally{store.close();}});
test('three campaigns stay isolated even when character names match',()=>{const store=new Store(':memory:');try{const a=store.create({name:'Rowan',seed:1}),b=store.create({name:'Rowan',seed:2}),c=store.create({name:'Rowan',seed:3});store.command(cmd(a,'ui',{draft:'private A'}));store.command(cmd(b,'ui',{draft:'private B'}));assert.equal(store.read(a.campaignId,'main').ui.draft,'private A');assert.equal(store.read(b.campaignId,'main').ui.draft,'private B');assert.equal(store.read(c.campaignId,'main').ui.draft,'');assert.equal(store.list().length,3);}finally{store.close();}});
test('checkpoint fork excludes abandoned future and invalidates old commands',()=>{const store=new Store(':memory:');try{let s=store.create({seed:3});const cp=store.checkpoint(s.campaignId,s.branchId,'Before promise');s=store.command(cmd(s,'utterance',{text:'I promise to return',addressee:'companion'}));const fork=store.restore(s.campaignId,cp.id);assert.notEqual(fork.branchId,s.branchId);assert.equal(fork.log.some((e:any)=>e.text==='I promise to return'),false);assert.equal(store.read(s.campaignId,s.branchId).log.some(e=>e.text==='I promise to return'),true);assert.deepEqual(store.replay(fork.campaignId,fork.branchId),fork);assert.throws(()=>store.command({...cmd(s,'ui',{draft:'bad'}),branchId:fork.branchId}),/stale/);}finally{store.close();}});
test('pending contextual ruling can be resumed on a checkpoint branch',()=>{const store=new Store(':memory:');try{let s=store.create({seed:3});s=store.command(cmd(s,'utterance',{text:'I howl to distract the keeper'}));const cp=store.checkpoint(s.campaignId,s.branchId,'Before roll');store.command(cmd(s,'utterance',{text:'yes'}));const fork=store.restore(s.campaignId,cp.id);assert.equal(fork.interruption.pending?.proposal?.branchId,fork.branchId);const done=store.command(cmd(fork,'utterance',{text:'yes'}));assert.equal(done.precedents.length,1);assert.deepEqual(store.replay(done.campaignId,done.branchId),done);}finally{store.close();}});
test('export/import restores in a fresh store, including idempotency and checkpoints',()=>{const a=new Store(':memory:'),b=new Store(':memory:');try{let s=a.create({seed:1});const c=cmd(s,'move',{x:4,y:7});s=a.command(c);a.checkpoint(s.campaignId,s.branchId,'One step');const archive=a.export(s.campaignId,s.branchId);assert.deepEqual(b.import(archive),s);assert.deepEqual(b.command(c),s);assert.deepEqual(b.replay(s.campaignId,s.branchId),s);assert.equal(b.checkpoints(s.campaignId).length,2);assert.throws(()=>b.import(archive),/already exists/);}finally{a.close();b.close();}});
test('corrupt archive, future version, and broken history are rejected',()=>{const a=new Store(':memory:'),b=new Store(':memory:');try{let s=a.create({seed:1});s=a.command(cmd(s,'ui',{draft:'durable'}));const bad=a.export(s.campaignId,s.branchId);bad.payload.state.player.hp=999;assert.throws(()=>b.import(bad),/checksum/);const future=a.export(s.campaignId,s.branchId);future.payload.version='future';future.checksum=hash(future.payload);assert.throws(()=>b.import(future),/version/);const broken=a.export(s.campaignId,s.branchId);broken.payload.records[0].previous_hash='bad';broken.checksum=hash(broken.payload);assert.throws(()=>b.import(broken),/root/);assert.equal(b.list().length,0);}finally{a.close();b.close();}});
test('corrupted head fails closed; an intact checkpoint remains recoverable',()=>{const store=new Store(':memory:');try{const s=store.create({seed:1}),cp=store.checkpoint(s.campaignId,s.branchId,'Good');store.db.prepare('UPDATE branches SET hash=? WHERE campaign=?').run('corrupt',s.campaignId);assert.throws(()=>store.read(s.campaignId,s.branchId),/checksum/);const fork=store.restore(s.campaignId,cp.id);assert.equal(fork.player.hp,s.player.hp);}finally{store.close();}});
test('100 repeated restores reuse the unchanged timeline without adding forks',()=>{
  const store=new Store(':memory:');try{
    let s=store.create({seed:3});const cp=store.checkpoint(s.campaignId,s.branchId,'Before choice');
    assert.equal(store.restore(s.campaignId,cp.id).branchId,s.branchId);
    s=store.command(cmd(s,'utterance',{text:'I promise to return',addressee:'companion'}));
    const fork=store.restore(s.campaignId,cp.id),count=store.checkpoints(s.campaignId).length;
    for(let i=0;i<100;i++)assert.equal(store.restore(s.campaignId,cp.id).branchId,fork.branchId);
    assert.equal(store.list().length,2);assert.equal(store.checkpoints(s.campaignId).length,count);
    assert.equal(store.read(s.campaignId,s.branchId).log.some(e=>e.text==='I promise to return'),true);
  }finally{store.close();}
});
test('reusing an unchanged branch survives reopening the database',()=>{
  const path=join(mkdtempSync(join(tmpdir(),'dm-restore-')),'save.sqlite');let store=new Store(path);
  let s=store.create({seed:2});const cp=store.checkpoint(s.campaignId,s.branchId,'Start');
  s=store.command(cmd(s,'move',{x:4,y:7}));const fork=store.restore(s.campaignId,cp.id);store.close();store=new Store(path);
  try{assert.equal(store.restore(s.campaignId,cp.id).branchId,fork.branchId);assert.equal(store.list().length,2);}finally{store.close();}
});
test('restore reuses a pending-ruling branch but never discards later progress or changed draft',()=>{
  const store=new Store(':memory:');try{
    let s=store.create({seed:3});s=store.command(cmd(s,'utterance',{text:'I scream to distract the keeper'}));
    const cp=store.checkpoint(s.campaignId,s.branchId,'Before roll');s=store.command(cmd(s,'utterance',{text:'yes'}));
    let fork=store.restore(s.campaignId,cp.id);assert.notEqual(fork.branchId,s.branchId);
    assert.equal(store.restore(s.campaignId,cp.id).branchId,fork.branchId);
    fork=store.command(cmd(fork,'ui',{draft:'An unfinished idea'}));
    const next=store.restore(s.campaignId,cp.id);assert.notEqual(next.branchId,fork.branchId);
    assert.equal(store.read(fork.campaignId,fork.branchId).ui.draft,'An unfinished idea');
    assert.equal(next.ui.draft,'');assert.deepEqual(store.replay(next.campaignId,next.branchId),next);
  }finally{store.close();}
});

test('party deletion removes every timeline and checkpoint, preserves other parties, and safely retries',()=>{
 const store=new Store(':memory:');try{
  const a=store.create({seed:0}),b=store.create({seed:1});const bookmark=store.checkpoint(a.campaignId,'main','Before');
  const c=cmd(a,'ui',{draft:'Later'});store.command(c);const fork=store.restore(a.campaignId,bookmark.id);assert.notEqual(fork.branchId,'main');
  store.deleteParty(a.campaignId);assert.deepEqual(store.read(b.campaignId,'main'),b);assert.equal(store.list().length,1);assert.equal(store.checkpoints(a.campaignId).length,0);
  assert.equal(store.db.prepare('SELECT COUNT(*) AS n FROM commits WHERE campaign=?').get(a.campaignId)!.n,0);assert.throws(()=>store.command(c),/not found/);assert.throws(()=>store.restore(a.campaignId,bookmark.id),/not found/);
  assert.equal(store.deleteParty(a.campaignId).branches,0);assert.equal(store.checkpoints(b.campaignId).length,1);
 }finally{store.close();}
});
