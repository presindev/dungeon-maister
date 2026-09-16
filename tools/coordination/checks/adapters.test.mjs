// Author regression checks; Claude owns independent provider acceptance tests.
import {test} from 'node:test';
import assert from 'node:assert/strict';
import * as codex from '../adapters/codex.mjs';
import * as claude from '../adapters/claude.mjs';
const context={goal:'G1',version:1,task:'T1',attempt:1,generation:1};
const id='0199a213-81c0-7800-8aa1-bbab2a035a53';
const result={status:'yielded',goal:'G1',task:'T1',attempt:1,generation:1,next_action:'implement',messages_written:[],evidence:[]};
const options={command:'/fake/cli',model:'configured-model',prompt:'Return scoped JSON',cwd:'/tmp/task',schemaPath:'/tmp/schema.json',context};
const cOutput=over=>({code:0,stdout:JSON.stringify({is_error:false,session_id:id,permission_denials:[],result:JSON.stringify(result),...over}),stderr:''});
const xOutput=events=>({code:0,stdout:events.map(e=>JSON.stringify(e)).join('\n'),stderr:''});
const events=[{type:'thread.started',thread_id:id},{type:'turn.started'},{type:'item.completed',item:{type:'agent_message',text:JSON.stringify(result)}},{type:'turn.completed'}];
test('builders resume only the exact provider and attempt scope',()=>{
 for(const [provider,adapter] of Object.entries({codex,claude})) {
  const session={id,provider,...context};
  assert.ok(adapter.buildInvocation({...options,session}).args.includes(id));
  assert.ok(!adapter.buildInvocation({...options,session:{...session,generation:2}}).args.includes(id));
  assert.ok(!adapter.buildInvocation({...options,session:{...session,provider:'foreign'}}).args.includes(id));
 }
});
test('provider successes require scoped worker JSON and valid session',()=>{
 assert.equal(claude.normalize(cOutput(),context).outcome,'completed');
 assert.equal(codex.normalize(xOutput(events),context).outcome,'completed');
 assert.equal(claude.normalize(cOutput({session_id:undefined}),context).outcome,'malformed_result');
 assert.equal(codex.normalize(xOutput(events),{...context,generation:2}).outcome,'malformed_result');
});
test('failure or truncation cannot complete from a success prefix',()=>{
 assert.equal(codex.normalize(xOutput(events.slice(0,-1)),context).outcome,'malformed_result');
 assert.equal(codex.normalize(xOutput([...events,{type:'error',message:'unclassified'}]),context).outcome,'transport_error');
 assert.equal(claude.normalize(cOutput({is_error:true}),context).outcome,'transport_error');
 for(const adapter of [claude,codex]) assert.equal(adapter.normalize({...cOutput(),overflow:true},context).outcome,'transport_error');
});
test('permission denials preserve operation data for later sanitization',()=>{
 const denials=[{tool_name:'Bash',tool_input:{command:'dotnet test'}}];
 assert.deepEqual(claude.normalize(cOutput({permission_denials:denials}),context),{outcome:'permission_denied',denials});
});
