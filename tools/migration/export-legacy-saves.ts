import {DatabaseSync,backup} from 'node:sqlite';
import {createHash} from 'node:crypto';
import {mkdirSync,readFileSync,writeFileSync} from 'node:fs';
import {resolve,join} from 'node:path';
import {Store,hash} from '../../apps/service/store.ts';

const [sourceArgument,outputArgument]=process.argv.slice(2);
if(!sourceArgument||!outputArgument)throw Error('Usage: node tools/migration/export-legacy-saves.ts SOURCE.sqlite NEW_OUTPUT_DIRECTORY');
const source=resolve(sourceArgument),output=resolve(outputArgument);
// Fail if output already exists: no recovery copy or prior migration can be overwritten.
mkdirSync(output);
const snapshot=join(output,'legacy-snapshot.sqlite');
const original=new DatabaseSync(source,{readOnly:true});
try{await backup(original,snapshot);}finally{original.close();}
const store=new Store(snapshot);
try{
 const integrity=store.db.prepare('PRAGMA integrity_check').all();
 if(integrity.length!==1||Object.values(integrity[0]!)[0]!=='ok')throw Error('Snapshot failed SQLite integrity check');
 const entries=[];
 for(const row of store.db.prepare('SELECT campaign,branch FROM branches ORDER BY rowid').all()){
  const campaign=String(row.campaign),branch=String(row.branch);
  const archive=store.export(campaign,branch);
  if(hash(store.replay(campaign,branch))!==hash(archive.payload.state))throw Error('Legacy replay differs from branch head');
  const file=`timeline-${entries.length+1}.json`,text=JSON.stringify(archive);
  writeFileSync(join(output,file),text,{flag:'wx'});
  entries.push({file,sha256:createHash('sha256').update(text).digest('hex'),campaign,branch,revision:archive.payload.state.revision,stateHash:hash(archive.payload.state),records:archive.payload.records.length,checkpoints:archive.payload.checkpoints.length});
 }
 const counts={branches:entries.length,commits:entries.reduce((n,e)=>n+e.records,0),checkpoints:entries.reduce((n,e)=>n+e.checkpoints,0)};
 for(const [table,count] of Object.entries(counts))if(Number(store.db.prepare(`SELECT count(*) AS count FROM ${table}`).get()!.count)!==count)throw Error(`Unexported ${table} rows exist`);
 store.close();
 writeFileSync(join(output,'manifest.json'),JSON.stringify({format:'dungeon-maister-legacy-copy-v1',createdAt:new Date().toISOString(),snapshotSha256:createHash('sha256').update(readFileSync(snapshot)).digest('hex'),counts,entries},null,2)+'\n',{flag:'wx'});
 console.log(JSON.stringify({output,...counts,integrity:'ok',replay:'all branch heads match'}));
}catch(error){try{store.close();}catch{}throw error;}
