import {test} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import {prepareEnvironment,validateIdentity,inspectLauncher,sanitize} from '../launcher.mjs';
import {selectPilot} from '../pilot.mjs';
import {createSupervisor} from '../supervisor.mjs';
import * as codex from '../adapters/codex.mjs';
import * as claude from '../adapters/claude.mjs';
const environment={HOME:'/users/fixture',PATH:'/usr/bin',UNRELATED_TOKEN:'do-not-forward'};
const identity=(root='/tmp/root')=>({provider:'codex',command:'/fake/codex',version:'0.154.0',uid:process.getuid(),root,worktree:root,model:'current-model',configuredModel:'current-model',authMode:'subscription',configFingerprint:'a'.repeat(64),checkedAt:0,evidence:['fixture:subscription']});
test('fallback selectors refuse before filtering; unrelated secrets are omitted',()=>{
 assert.deepEqual(prepareEnvironment(environment),{HOME:environment.HOME,PATH:environment.PATH});
 for(const key of ['OPENAI_API_KEY','CODEX_API_KEY','ANTHROPIC_API_KEY','ANTHROPIC_AUTH_TOKEN','OPENAI_BASE_URL','CLAUDE_CODE_USE_BEDROCK']) assert.throws(()=>prepareEnvironment({...environment,[key]:'hidden'}),{code:'BILLING_FALLBACK'});
});
test('identity refuses absent metadata, uncertain auth and changed model',()=>{
 for(const key of Object.keys(identity())) {const value=identity();delete value[key];assert.throws(()=>validateIdentity(value),{code:'LAUNCHER_IDENTITY'});}
 assert.throws(()=>validateIdentity({...identity(),authMode:'unknown'}),{code:'AUTH_UNCERTAIN'});
 assert.throws(()=>validateIdentity({...identity(),model:'another'}),{code:'MODEL_MISMATCH'});
});
test('fixture inspection is marked and cannot certify production mode',async()=>{
 const config={...identity(),environment,mode:'fixture'};
 const result=await inspectLauncher(config,{probe:async()=>identity(),clock:()=>123});
 assert.equal(result.mode,'fixture');assert.equal(result.checkedAt,123);
 await assert.rejects(inspectLauncher({...config,mode:'production'},{probe:async()=>identity()}),{code:'LAUNCHER_PROBE_REQUIRED'});
});
test('sanitizer removes keyed credentials, known values and recognizable bearer tokens',()=>{
 const value=sanitize({access_token:'plain',text:'Bearer abcdef token=secret sk-ant-FAKE123456 and known-secret'},['known-secret']);
 assert.ok(!JSON.stringify(value).match(/plain|abcdef|secret|sk-ant|known-secret/));
});
test('large prompt has explicit stdin transport while argv stays bounded',()=>{
 for(const adapter of [codex,claude]) {
  const opts={command:'/fake/cli',model:'current',cwd:'/tmp',schemaPath:'/tmp/schema',context:{},prompt:'x'.repeat(32000)};
  assert.throws(()=>adapter.buildInvocation(opts),/PROMPT_SIZE/);
  const invocation=adapter.buildInvocation({...opts,promptTransport:'stdin'});
  assert.equal(invocation.input,opts.prompt);assert.ok(invocation.args.join(' ').length<500);
 }
});
test('pilot and fixture identity persist; repeat selection cannot replenish allowance',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-launcher-pilot-'));let now=100,s;
 const request=(id,actor,op,data)=>s.request({id,actor,op,data,goal:'G1',version:1});
 try {
  s=await createSupervisor({root,clock:()=>now});
  await request('goal','owner','goal.set',{id:'G1',criteria:['done'],provenance:'author test'});
  assert.equal((await selectPilot(s,{requestId:'pilot',id:'pilot-1',goal:'G1',version:1,provenance:'O4 author fixture'})).ok,true);
  const original=s.status().allowance;assert.equal(original.turnsPerWorker,20);assert.equal(original.windowMs,14400000);assert.equal(original.minIntervalMs,60000);
  now=200;await selectPilot(s,{requestId:'pilot-again',id:'pilot-1',goal:'G1',version:1,provenance:'repeat'});assert.deepEqual(s.status().allowance,original);
  assert.equal((await request('worker','codex','pilot.select',{id:'pilot-2',provenance:'worker'})).error.code,'OWNER_REQUIRED');
  const config={...identity(root),environment,mode:'fixture'};
  assert.equal((await s.inspectLauncher(config,{probe:async()=>identity(root)})).ok,true);
  assert.equal(JSON.parse(await fs.readFile(path.join(root,'var/coordination/workers/codex.json'),'utf8')).mode,'fixture');
  await s.close();s=await createSupervisor({root,clock:()=>now});assert.deepEqual(s.status().allowance,original);assert.equal(s.status().launcher.workers.codex.mode,'fixture');
  assert.equal((await s.inspectLauncher(config,{probe:async()=>{throw new Error('token=private-value');}})).ok,false);
  assert.equal(s.status().launcher.workers.codex,undefined);
  assert.ok(!JSON.stringify(s.status()).includes('private-value'));
 } finally {await s?.close();await fs.rm(root,{recursive:true,force:true});}
});
test('selected pilot drives actual fake launches and preserves consumed turns on restart',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-pilot-launches-'));let now=0,s;
 const fake=path.join(root,'fake.mjs');
 await fs.writeFile(fake,`import fs from 'node:fs'; const c=JSON.parse(fs.readFileSync(process.env.DM_COORD_CONTEXT)); console.log(JSON.stringify({status:'yielded',goal:c.goal,task:c.task,attempt:c.attempt,generation:c.generation,next_action:'continue',messages_written:[],evidence:[]}));`);
 const adapters={codex:{kind:'fake',command:process.execPath,args:[fake]}};
 const open=()=>createSupervisor({root,clock:()=>now,adapters});
 try {
  s=await open();
  await s.request({id:'goal',actor:'owner',op:'goal.set',data:{id:'G1',criteria:['C1'],provenance:'test'}});
  await selectPilot(s,{requestId:'pilot',id:'pilot-1',goal:'G1',version:1,provenance:'test O4'});
  await s.request({id:'task',actor:'codex',goal:'G1',version:1,op:'task.propose',data:{id:'T1',title:'test',deps:[],criteria:['C1'],requiredChecks:[],impact:'documentation'}});
  await s.tick();await s.tick();await s.drain();assert.equal(s.status().allowance.used.codex,1);
  await s.tick();assert.equal(s.status().launches,1,'pilot pacing enforced');
  await s.close();now=60000;s=await open();await s.tick();await s.tick();await s.drain();assert.equal(s.status().allowance.used.codex,2);
  await selectPilot(s,{requestId:'repeat',id:'pilot-1',goal:'G1',version:1,provenance:'repeat'});assert.equal(s.status().allowance.used.codex,2);
  now=14400000;await s.tick();assert.equal(s.status().launches,2,'pilot window exhausted');
 }finally{await s?.close();await fs.rm(root,{recursive:true,force:true});}
});
