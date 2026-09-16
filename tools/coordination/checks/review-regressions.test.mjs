// Codex-authored regression checks. These supplement, never replace, Claude's independent suite.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { createSupervisor } from '../supervisor.mjs';

async function setup(options = {}) {
  const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-coord-review-'));
  const fake=path.join(root,'fake.mjs');
  await fs.writeFile(fake, `import fs from 'node:fs';
const c=JSON.parse(fs.readFileSync(process.env.DM_COORD_CONTEXT));
if(process.env.OUTCOME==='crashed') process.exit(134);
console.log(JSON.stringify({status:'yielded',goal:c.goal,task:c.task,attempt:c.attempt,generation:c.generation,next_action:'implement',messages_written:[],evidence:[]}));`);
  let now=0, id=0;
  const adapters={codex:{kind:'fake',command:process.execPath,args:[fake],env:{OUTCOME:options.outcome??'completed'}}};
  if(options.partner) adapters.claude={kind:'fake',command:process.execPath,args:[fake]};
  const open=()=>createSupervisor({root,clock:()=>now,adapters,processStatus:options.processStatus});
  const ctx={root, now:()=>now, advance:ms=>{now+=ms}, s:await open(),
    async request(actor,op,data={},scope={}) {const g=ctx.s.status().goal;return ctx.s.request({id:`R${++id}`,actor,op,data,goal:g?.id,version:g?.version,...scope});},
    async task(name='T1') { return ctx.request('codex','task.propose',{id:name,title:name,tier:'B',impact:'documentation',deps:[],criteria:['check'],requiredChecks:[]}); },
    async round(){await ctx.s.tick();await ctx.s.drain();return ctx.s.status();},
    async reopen(){await ctx.s.close();ctx.s=await open();await ctx.s.tick();},
    async close(){await ctx.s.close();await fs.rm(root,{recursive:true,force:true});}
  };
  assert.equal((await ctx.request('owner','goal.set',{id:'G1',criteria:['C1'],provenance:'Codex-authored regression'})).ok,true);
  await ctx.s.tick();
  return ctx;
}

test('allowance is journaled, paced, preserved on restart, and extends without resetting use',async()=>{
  const c=await setup();try{
    assert.equal((await c.request('owner','allowance.set',{turnsPerWorker:2,windowMs:10000,minIntervalMs:1000,provenance:'test owner budget'})).ok,true);
    await c.task();await c.round();await c.round();assert.equal(c.s.status().launches,1,'same-clock tick cannot relaunch');
    c.advance(1000);await c.round();assert.equal(c.s.status().launches,2);
    await c.reopen();c.advance(1000);await c.round();assert.equal(c.s.status().launches,2,'restart does not reset turn budget');
    assert.ok(Object.keys(c.s.status().ownerRequests).some(id=>id.startsWith('allowance-')));
    assert.equal((await c.request('owner','allowance.extend',{turnsPerWorker:3,windowMs:10000,provenance:'owner extension'})).ok,true);
    await c.round();assert.equal(c.s.status().allowance.used.codex,3);
  }finally{await c.close();}
});

test('elapsed allowance stops both providers even with unused turns',async()=>{
  const c=await setup({partner:true});try{
    assert.equal((await c.request('owner','allowance.set',{turnsPerWorker:20,windowMs:1000,minIntervalMs:10,provenance:'test window'})).ok,true);
    await c.task('T1');await c.task('T2');await c.round();assert.equal(c.s.status().launches,2);
    c.advance(1000);await c.round();assert.equal(c.s.status().launches,2);assert.ok(c.s.status().ownerRequests['allowance-1-window']);
  }finally{await c.close();}
});

test('goal revision releases confirmed-dead claims; explicit adopt/cancel resumes kept work',async()=>{
  const c=await setup({partner:true});try{
    await c.task('T1');await c.task('T2');await c.round();const before=c.s.status();
    assert.equal((await c.request('owner','goal.revise',{criteria:['C1','C2'],provenance:'revised owner goal'})).ok,true);
    await c.round();assert.deepEqual(c.s.status().claims,{});assert.equal(c.s.status().paused,true);
    assert.equal((await c.request('owner','resume')).ok,false,'pending adoption blocks resume');
    assert.equal((await c.request('owner','task.adopt',{task:'T1'})).ok,true);
    assert.equal((await c.request('owner','task.cancel',{task:'T2'})).ok,true);
    assert.equal((await c.request('owner','resume')).ok,true);
    await c.round();const after=c.s.status();assert.equal(after.tasks.T1.version,2);assert.equal(after.tasks.T2.state,'cancelled');
    assert.equal(after.tasks.T1.attempt,2);assert.equal(after.tasks.T1.generation,2);
    assert.ok(await fs.stat(before.tasks.T1.worktree));assert.ok(await fs.stat(before.tasks.T2.worktree));
    const old=before.claims.T1;assert.equal((await c.request('codex','lock',{resources:['unity']},{task:'T1',attempt:old.attempt,generation:old.generation})).ok,false);
  }finally{await c.close();}
});

test('crash fails an attempt; automatic partner recovery does not disable the first provider',async()=>{
  const c=await setup({outcome:'crashed',partner:true});try{
    await c.task();await c.round();const old=c.s.status().tasks.T1.worktree;
    assert.equal(c.s.status().workers.codex.state,'available');assert.equal(c.s.status().tasks.T1.attemptState,'failed');
    await c.round();const t=c.s.status().tasks.T1;assert.equal(t.owner,'claude');assert.equal(t.generation,2);assert.ok(await fs.stat(old));
  }finally{await c.close();}
});

test('unknown process quarantines locks; refused takeover replays, later confirmed exit recovers',async()=>{
  let state='unknown';const c=await setup({outcome:'crashed',partner:true,processStatus:async()=>state});try{
    await c.task();const claim=await c.request('codex','claim',{task:'T1'});assert.equal(claim.ok,true);
    assert.equal((await c.request('codex','lock',{resources:['unity']},claim.value)).ok,true);
    await c.round();assert.match(c.s.status().quarantine.unity,/unknown/);
    const r={id:'fixed-refusal',actor:'claude',op:'takeover',data:{task:'T1'},goal:'G1',version:1};
    const refusal=await c.s.request(r);assert.equal(refusal.error.code,'PROCESS_UNCONFIRMED');assert.deepEqual(await c.s.request(r),refusal);
    state='exited';await c.round();assert.equal(c.s.status().tasks.T1.owner,'claude');assert.equal(c.s.status().quarantine.unity,undefined);
    assert.deepEqual(await c.s.request(r),refusal,'same request ID retains prior refusal after external state changes');
  }finally{await c.close();}
});


test('a turn finishing after goal revision cannot revive its obsolete task',async()=>{
  const c=await setup();try{
    const fake=path.join(c.root,'fake.mjs');
    await fs.writeFile(fake, `import fs from 'node:fs'; const c=JSON.parse(fs.readFileSync(process.env.DM_COORD_CONTEXT)); const gate=${JSON.stringify(path.join(c.root,'finish-turn'))}; const timer=setInterval(()=>{if(!fs.existsSync(gate))return;clearInterval(timer);console.log(JSON.stringify({status:'review_requested',goal:c.goal,task:c.task,attempt:c.attempt,generation:c.generation,next_action:'old review',messages_written:[],evidence:[]}));},10);`);
    await c.task();await c.s.tick();
    assert.equal((await c.request('owner','goal.revise',{criteria:['C2'],provenance:'changed during turn'})).ok,true);
    await fs.writeFile(path.join(c.root,'finish-turn'),'ready');
    await c.s.drain();assert.equal(c.s.status().workers.codex.lastOutcome,'stale_goal');assert.equal(c.s.status().tasks.T1.revisionPending,true);
    await c.s.tick();assert.equal(c.s.status().claims.T1,undefined);assert.equal(c.s.status().paused,true);
  }finally{await c.close();}
});


test('explicit takeover after confirmed exit clears the prior worker and resource quarantine',async()=>{
  let state='unknown';const c=await setup({outcome:'crashed',partner:true,processStatus:async()=>state});try{
    await c.task();const claim=await c.request('codex','claim',{task:'T1'});
    await c.request('codex','lock',{resources:['unity']},claim.value);await c.round();
    assert.ok(c.s.status().quarantine['worker-codex']);state='exited';
    assert.equal((await c.request('claude','takeover',{task:'T1'})).ok,true);
    assert.equal(c.s.status().quarantine['worker-codex'],undefined);assert.equal(c.s.status().quarantine.unity,undefined);
  }finally{await c.close();}
});
