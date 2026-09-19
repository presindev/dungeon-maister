// Author end-to-end checks. Fakes are local scripts, never subscription/model calls.
import {test} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import os from 'node:os';
import {createSupervisor} from '../supervisor.mjs';
import {selectPilot} from '../pilot.mjs';
import {productionProbe} from '../launcher.mjs';
const CLI=`#!/usr/bin/env node
import fs from 'node:fs';
const c=JSON.parse(fs.readFileSync(process.env.DM_COORD_CONTEXT));
const f=JSON.parse(fs.readFileSync(process.env.DM_FAKE_CLI_FIXTURE));
const input=fs.readFileSync(0,'utf8');
fs.appendFileSync(process.env.DM_FAKE_CLI_DUMP,JSON.stringify({argv:process.argv.slice(2),input,environment:process.env})+'\\n');
if(f.kind==='hang') {setInterval(()=>{},1000);} else {
const result={status:'yielded',goal:c.goal,task:c.task,attempt:c.attempt,generation:c.generation,next_action:'continue',messages_written:[],evidence:[]};
const id=f.id??(c.worker==='codex'?'0199a213-81c0-7800-8aa1-bbab2a035a53':'0199a213-81c0-7800-8aa1-bbab2a035a54');
if(f.kind==='leak')process.stderr.write('token sk-ant-FAKE123456789 and password=TOPPRIVATE');
if(c.worker==='codex') {
 for(const e of [{type:'thread.started',thread_id:id},{type:'item.completed',item:{type:'agent_message',text:JSON.stringify(result)}},{type:'turn.completed'}]) console.log(JSON.stringify(e));
} else console.log(JSON.stringify({is_error:false,session_id:id,result:JSON.stringify(result),permission_denials:f.kind==='permission'?[{tool_name:'Bash',tool_input:{command:'dotnet test token=TOPPRIVATE'}}]:[]}));
}
`;
async function setup({providers=['codex'],kind='success',fault=async()=>{},authMode='subscription'}={}) {
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-coord-pipeline-')),command=path.join(root,'cli.mjs');
 await fs.writeFile(command,CLI,{mode:0o755});
 const fixture=path.join(root,'fixture.json'),dump=path.join(root,'dump.jsonl');await fs.writeFile(fixture,JSON.stringify({kind}));
 let now=0,id=0;
 const adapters=Object.fromEntries(providers.map(provider=>[provider,{kind:provider,command,model:'current-model',timeoutMs:1000,maxOutputBytes:1048576}]));
 const environment={HOME:root,PATH:process.env.PATH,UNRELATED_TOKEN:'TOPPRIVATE'};
 const launcher={mode:'fixture',environment,fixtureEnv:Object.fromEntries(providers.map(p=>[p,{DM_FAKE_CLI_FIXTURE:fixture,DM_FAKE_CLI_DUMP:dump}])),probe:async cfg=>({provider:cfg.provider,command,version:'fixture-1',uid:process.getuid(),root,worktree:cfg.worktree,model:'current-model',configuredModel:'current-model',authMode,configFingerprint:'a'.repeat(64),evidence:['fixture:pipeline']})};
 const open=()=>createSupervisor({root,adapters,launcher,clock:()=>now,fault});
 const ctx={root,fixture,dump,launcher,adapters,s:await open(),advance:ms=>{now+=ms;},
  async request(actor,op,data={},scope={}) {return ctx.s.request({id:`R${++id}`,actor,op,data,goal:'G1',version:1,...scope});},
  async select(){return selectPilot(ctx.s,{requestId:`P${++id}`,id:'pilot-1',goal:'G1',version:1,provenance:'author fixture O4'});},
  async task(name='T1'){return ctx.request('codex','task.propose',{id:name,title:name,deps:[],criteria:['C1'],requiredChecks:[],impact:'documentation'});},
  async round(){await ctx.s.tick();await ctx.s.drain();return ctx.s.status();},
  async reopen(){await ctx.s.close();ctx.s=await open();await ctx.s.tick();},
  async close(){await ctx.s.close();await fs.rm(root,{recursive:true,force:true});},
 };
 await ctx.request('owner','goal.set',{id:'G1',criteria:['C1'],provenance:'author test'});await ctx.s.tick();return ctx;
}
test('both provider pipelines use stdin, persist sessions and resume exact scope across restart',async()=>{
 const c=await setup({providers:['codex','claude']});try{
  await c.select();await c.task('T1');await c.task('T2');let s=await c.round();
  assert.equal(s.launches,2);assert.equal(Object.keys(s.sessions).length,2);assert.ok(Object.values(s.sessions).every(v=>v.version===1));
  await c.reopen();c.advance(60000);s=await c.round();assert.equal(s.launches,4);assert.equal(Object.keys(s.sessions).length,2);
  const calls=(await fs.readFile(c.dump,'utf8')).trim().split('\n').map(JSON.parse);
  assert.ok(calls.every(v=>v.input.includes('<WORKER_SCHEMA_JSON>')&&!v.environment.UNRELATED_TOKEN));
  assert.equal(calls.filter(v=>v.argv.includes('resume')||v.argv.includes('--resume')).length,2);
 }finally{await c.close();}
});
test('missing pilot or uncertain identity refuses before reservation/spawn',async()=>{
 for(const options of [{},{authMode:'unknown'}]) {
  const c=await setup(options);try{if(options.authMode)await c.select();await c.task();const s=await c.round();assert.equal(s.launches,0);assert.equal(s.allowance.used.codex,0);assert.equal(s.tasks.T1.state,'blocked_owner');let probes=0;c.s.processStatus=async()=>{probes++;return 'unknown';};await c.round();await c.round();assert.equal(probes,0,'never-launched parked task requires no process probe');await c.reopen();await c.round();assert.equal(c.s.status().launches,0);assert.ok(Object.values(s.ownerRequests).some(v=>/PILOT_REQUIRED|AUTH_UNCERTAIN/.test(v.body)));await assert.rejects(fs.stat(c.dump),{code:'ENOENT'});}finally{await c.close();}
 }
});
test('provider output and permission evidence are sanitized before any persistence',async()=>{
 for(const kind of ['leak','permission']) {
  const c=await setup({providers:['claude'],kind});try{
   await c.select();await c.task();const s=await c.round();assert.equal(s.workers.claude.lastOutcome,kind==='permission'?'permission_denied':'completed');
   const entries=await fs.readdir(path.join(c.root,'var/coordination'),{recursive:true,withFileTypes:true});
   for(const entry of entries)if(entry.isFile()){const text=await fs.readFile(path.join(entry.parentPath,entry.name),'utf8');assert.ok(!text.includes('TOPPRIVATE')&&!text.includes('sk-ant-FAKE'),entry.name);}
   if(kind==='permission')assert.ok(JSON.stringify(s.ownerRequests).includes('dotnet test'));
  }finally{await c.close();}
 }
});
test('session ID returned by a different attempt is rejected',async()=>{
 const c=await setup();try{
  await c.select();await c.task();let s=await c.round();const t=s.tasks.T1;
  assert.equal((await c.request('codex','release',{}, {task:'T1',attempt:t.attempt,generation:t.generation})).ok,true);
  c.advance(60000);s=await c.round();assert.equal(s.workers.codex.lastOutcome,'malformed_result');assert.equal(Object.keys(s.sessions).length,1);
 }finally{await c.close();}
});
test('configuration changes refuse session reuse without consuming another turn',async()=>{
 const c=await setup();try{
  await c.select();await c.task();await c.round();const probe=c.launcher.probe;c.launcher.probe=async cfg=>({...await probe(cfg),configFingerprint:'b'.repeat(64)});
  c.advance(60000);const s=await c.round();assert.equal(s.launches,1);assert.ok(Object.values(s.ownerRequests).some(v=>v.body.includes('SESSION_IDENTITY')));
 }finally{await c.close();}
});
test('reservation/spawn crash consumes its turn durably',async()=>{
 let fired=false;const c=await setup({fault:async name=>{if(name==='launch.reserved'&&!fired){fired=true;throw new Error('reservation crash');}}});try{
  await c.select();await c.task();await assert.rejects(c.round(),/reservation crash/);assert.equal(c.s.status().allowance.used.codex,1);await assert.rejects(fs.stat(c.dump),{code:'ENOENT'});
  // A process was never created; explicitly confirm exit for recovery in this test.
  c.s.processStatus=async()=> 'exited';await c.s.close();
  c.s=await createSupervisor({root:c.root,adapters:c.adapters,launcher:c.launcher,processStatus:async()=> 'exited',clock:()=>60000});
  await c.s.tick();assert.equal(c.s.status().allowance.used.codex,1);
 }finally{await c.close();}
});
test('provider timeout retains bounded sanitized output and consumes budget',async()=>{
 const c=await setup({kind:'hang'});try{await c.select();await c.task();const s=await c.round();assert.equal(s.workers.codex.lastOutcome,'timeout');assert.equal(s.allowance.used.codex,1);const runs=await fs.readdir(path.join(c.root,'var/coordination/logs'));const out=JSON.parse(await fs.readFile(path.join(c.root,'var/coordination/logs',runs[0],'result.json'),'utf8'));assert.equal(out.timeout,true);}finally{await c.close();}
});
test('production probe reads config and status only; mismatched subscription fails closed',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-prod-probe-'));try{
  const executable=path.join(root,'codex');await fs.writeFile(executable,'fake executable');await fs.mkdir(path.join(root,'.codex'));await fs.writeFile(path.join(root,'.codex/config.toml'),'model = "current-model"\n');
  const worktree=path.join(root,'work');await fs.mkdir(worktree);
  const config={provider:'codex',command:executable,root,worktree,model:'current-model',environment:{HOME:root,PATH:process.env.PATH}};
  // Put home config outside worktree's ancestors to model a user home plus separate project.
  const home=await fs.mkdtemp(path.join(os.tmpdir(),'dm-prod-home-'));try{
   await fs.mkdir(path.join(home,'.codex'));await fs.writeFile(path.join(home,'.codex/config.toml'),'model = "current-model"\n');config.environment.HOME=home;
   await fs.rm(path.join(root,'.codex'),{recursive:true});
   const calls=[];const run=async(command,args)=>{calls.push(args);return {stdout:args[0]==='--version'?'codex-cli 0.154.0':'Logged in using ChatGPT',stderr:''};};
   const record=await productionProbe(config,{run});assert.equal(record.configuredModel,'current-model');assert.equal(record.authMode,'subscription');assert.deepEqual(calls,[['--version'],['login','status']]);
   await assert.rejects(productionProbe(config,{run:async()=>({stdout:'API login',stderr:''})}),{code:'AUTH_UNCERTAIN'});
  }finally{await fs.rm(home,{recursive:true,force:true});}
 }finally{await fs.rm(root,{recursive:true,force:true});}
});
test('production probe verifies Claude subscription metadata and rejects settings fallback',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-claude-probe-'));try{
  const executable=path.join(root,'claude');await fs.writeFile(executable,'fake executable');await fs.mkdir(path.join(root,'.claude'));await fs.writeFile(path.join(root,'.claude/settings.json'),JSON.stringify({model:'claude-current-model'}));
  const worktree=path.join(root,'work');await fs.mkdir(worktree);
  const config={provider:'claude',command:executable,root,worktree,model:'claude-current-model',environment:{HOME:root,PATH:process.env.PATH}};
  const run=async(command,args)=>({stdout:args[0]==='--version'?'2.1.273 (Claude Code)':JSON.stringify({loggedIn:true,authMethod:'claude.ai',apiProvider:'firstParty',subscriptionType:'max'}),stderr:''});
  const record=await productionProbe(config,{run});assert.equal(record.configuredModel,'claude-current-model');
  await fs.writeFile(path.join(root,'.claude/settings.json'),JSON.stringify({model:'claude-current-model',apiKeyHelper:'not-executed'}));
  await assert.rejects(productionProbe(config,{run}),{code:'LAUNCHER_CONFIG'});
 }finally{await fs.rm(root,{recursive:true,force:true});}
});
test('read-only capability subprocess probes are bounded and error text is fixed',async()=>{
 const {runProbe,sanitizeOutput}=await import('../launcher.mjs');
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-probe-timeout-'));try{
  const command=path.join(root,'probe.mjs');await fs.writeFile(command,'#!/usr/bin/env node\nsetInterval(()=>{},1000);',{mode:0o755});
  await assert.rejects(runProbe(command,[],{environment:{PATH:process.env.PATH},cwd:root,timeoutMs:50}),{code:'LAUNCHER_PROBE_FAILED'});
  const out=sanitizeOutput({stdout:'{"token":"unrecognized-private',stderr:'{"password":"another-private',error:null});assert.ok(!JSON.stringify(out).includes('private'));
 }finally{await fs.rm(root,{recursive:true,force:true});}
});
test('production inspection cannot bypass the RA2 gate with readiness flags',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'dm-prod-gate-')),home=await fs.mkdtemp(path.join(os.tmpdir(),'dm-prod-gate-home-'));let s;
 try {
  const command=path.join(root,'probe-cli.mjs'),unexpected=path.join(root,'unexpected-worker');
  await fs.writeFile(command,`#!/usr/bin/env node\nimport fs from 'node:fs';if(process.argv[2]==='--version')console.log('codex-cli 0.154.0');else if(process.argv[2]==='login')console.log('Logged in using ChatGPT');else fs.writeFileSync(${JSON.stringify(unexpected)},'BAD');`,{mode:0o755});
  await fs.mkdir(path.join(home,'.codex'));await fs.writeFile(path.join(home,'.codex/config.toml'),'model = "current-model"\n');
  s=await createSupervisor({root,adapters:{codex:{kind:'codex',command,model:'current-model',timeoutMs:1000,maxOutputBytes:1048576}},launcher:{mode:'production',environment:{HOME:home,PATH:process.env.PATH},ra2Ready:true},clock:()=>0});
  await s.request({id:'G',actor:'owner',op:'goal.set',data:{id:'G1',criteria:['C1'],provenance:'test'}});
  await selectPilot(s,{requestId:'P',id:'pilot-1',goal:'G1',version:1,provenance:'fixture'});
  await s.request({id:'T',actor:'codex',goal:'G1',version:1,op:'task.propose',data:{id:'T1',title:'test',deps:[],criteria:['C1'],requiredChecks:[],impact:'documentation'}});
  await s.tick();await s.tick();await s.tick();await s.tick();assert.equal(s.status().launches,0);assert.equal(s.status().tasks.T1.run,null);assert.ok(Object.values(s.status().ownerRequests).some(v=>v.body.includes('RA2_REQUIRED')));await assert.rejects(fs.stat(unexpected),{code:'ENOENT'});
 }finally{await s?.close();await fs.rm(root,{recursive:true,force:true});await fs.rm(home,{recursive:true,force:true});}
});
test('RF5 distinct preflight refusal reasons remain visible',async()=>{
 const c=await setup();try{
  await c.task();await c.round();const first=Object.values(c.s.status().ownerRequests).find(q=>q.body.includes('PILOT_REQUIRED'));
  await c.select();await c.request('owner','owner-answer',{id:'pilot-ready',question:first.id,text:'pilot selected',provenance:'author test'});
  const probe=c.launcher.probe;c.launcher.probe=async cfg=>({...await probe(cfg),authMode:'unknown'});
  await c.round();const requests=Object.values(c.s.status().ownerRequests);assert.ok(requests.some(q=>q.id===first.id&&q.body.includes('PILOT_REQUIRED')));assert.ok(requests.some(q=>q.body.includes('AUTH_UNCERTAIN')));
 }finally{await c.close();}
});
