import {mkdtempSync,rmSync,writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {Store,hash} from '../../apps/service/store.ts';
const temporary=mkdtempSync(join(tmpdir(),'dm-legacy-oracle-'));
const store=new Store(join(temporary,'saves.sqlite'));
try{
 const archives=[];
 for(const seed of [0,1,42,0xffffffff]){
  let s=store.create({seed,name:'Legacy ⚔ “hero”',premise:'A promise\nwith a new line.'});
  for(const [index,action] of [{type:'ui',draft:'Keep my draft…',addressee:'ferryman'},{type:'move',x:9,y:7},{type:'utterance',text:'I hear you'},{type:'navigate',x:7.25,y:7.5},{type:'stop'},{type:'utterance',text:'I start screaming like a crazy man.'}].entries()){
   s=store.command({campaignId:s.campaignId,branchId:s.branchId,expectedRevision:s.revision,commandId:`legacy-${index}`,...action});
  }
  store.checkpoint(s.campaignId,s.branchId,'Pending ruling');archives.push(store.export(s.campaignId,s.branchId));
 }
 const hashCases=[{text:'Quotes " backslash \\ newline\n tab\t astral ⚔😀',numbers:[0,-0,1e-7,1e-6,1e20,1e21,0.123456,4294967295,9007199254740991],indices:{'10':'ten','2':'two','01':'first'}},{text:'\ud800\udc00\ud800 end \udc00'}].map(value=>({value,serialized:JSON.stringify(value),hash:hash(value)}));
 writeFileSync('tests/migration/legacy-archives-v1.json',JSON.stringify({archives,hashCases},null,2)+'\n');
 console.log(`Captured ${archives.length} temporary-store legacy archives and serializer edge cases.`);
}finally{store.close();rmSync(temporary,{recursive:true});}
