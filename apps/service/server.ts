import { createServer } from 'node:http';
import { mkdir, readFile, mkdtemp } from 'node:fs/promises';
import { resolve, dirname, extname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { tmpdir } from 'node:os';
import { randomBytes } from 'node:crypto';
import { publicScene } from '../../packages/scene/visibility.ts';
import { Store } from './store.ts';
import { assert, boundedText, GameError } from '../../packages/contracts/index.ts';
const root=resolve(dirname(fileURLToPath(import.meta.url)),'../..');
const smokeMode=process.argv.includes('--smoke');
const saveDir=smokeMode?await mkdtemp(resolve(tmpdir(),'dm-http-')):resolve(process.env.DM_SAVE_DIR||resolve(root,'var'));await mkdir(saveDir,{recursive:true});
const store=new Store(resolve(saveDir,'campaigns.sqlite'));
const port=Number(process.env.PORT||(smokeMode?3211:3210));const token=randomBytes(24).toString('hex');
const staticFiles=new Map([['/','apps/game/index.html'],['/game.js','apps/game/game.js'],['/conversation.js','packages/contracts/conversation.js'],['/art.js','apps/game/art.js'],['/geometry.js','packages/scene/geometry.js'],['/icons.js','apps/game/icons.js'],['/style.css','apps/game/style.css'],['/packs/marsh-v1.json','assets/packs/marsh-v1.json'],['/packs/ember-v1.json','assets/packs/ember-v1.json']]);
const server=createServer(async(req,res)=>{
  const headers={'Content-Type':'application/json','Cache-Control':'no-store','X-Content-Type-Options':'nosniff','Content-Security-Policy':"default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'"};
  const send=(status:number,data:unknown)=>{res.writeHead(status,headers);res.end(JSON.stringify(data));};
  try{
    const host=req.headers.host;assert(host===`127.0.0.1:${port}`||host===`localhost:${port}`,'Invalid host.',403);
    const url=new URL(req.url!,`http://${host}`);
    if(req.method==='GET'&&staticFiles.has(url.pathname)){const file=staticFiles.get(url.pathname)!;const content=await readFile(resolve(root,file));res.writeHead(200,{...headers,'Content-Type':({'.html':'text/html; charset=utf-8','.js':'text/javascript; charset=utf-8','.css':'text/css; charset=utf-8','.json':'application/json'})[extname(file)]!});res.end(content);return;}
    if(req.method==='GET'&&url.pathname==='/api/session'){send(200,{token,dm:'offline-fixtures-v1',paidCallsEnabled:false});return;}
    if(req.method==='GET'&&url.pathname==='/api/campaigns'){send(200,store.list());return;}
    const match=url.pathname.match(/^\/api\/campaigns\/([a-zA-Z0-9_-]+)\/([a-zA-Z0-9_-]+)(?:\/(\w+))?$/);
    if(req.method==='GET'&&match){const [,id,branch,action]=match;send(200,action==='checkpoints'?store.checkpoints(id):!action?publicScene(store.read(id,branch)):(()=>{throw new GameError('Not found.',404);})());return;}
    assert(req.method==='POST','Not found.',404);
    assert(req.headers['x-session-token']===token,'Missing local session token.',403);
    assert(!req.headers.origin||req.headers.origin===`http://${host}`,'Cross-origin writes are forbidden.',403);
    assert(req.headers['content-type']?.startsWith('application/json'),'JSON required.',415);
    const chunks:Buffer[]=[];let size=0;for await(const chunk of req){size+=chunk.length;assert(size<=8_000_000,'Request exceeds 8 MB.',413);chunks.push(chunk);}
    let body:any;try{body=JSON.parse(Buffer.concat(chunks).toString());}catch{throw new GameError('Malformed JSON.');}
    if(url.pathname==='/api/campaigns'){
      assert(body&&typeof body==='object','Campaign options required.');
      for(const [key,max] of [['name',60],['premise',500],['tone',60]] as const)if(body[key]!==undefined)boundedText(body[key],max,key);
      if(body.seed!==undefined)assert(Number.isInteger(body.seed)&&body.seed>=0&&body.seed<=0xffffffff,'Seed must be a 32-bit unsigned integer.');
      assert(!body.pack||['marsh-v1','ember-v1'].includes(body.pack),'Unknown art pack.');send(201,publicScene(store.create(body)));return;
    }
    const deletion=url.pathname.match(/^\/api\/campaigns\/([a-zA-Z0-9_-]+)\/delete$/);
    if(deletion){assert(body?.campaignId===deletion[1],'Wrong party deletion identity.');send(200,store.deleteParty(deletion[1]));return;}
    if(url.pathname==='/api/import'){send(201,publicScene(store.import(body)));return;}
    if(match){const [,id,branch,action]=match;
      if(action==='export'){send(200,store.export(id,branch));return;}
      if(action==='command'){assert(body.campaignId===id&&body.branchId===branch,'Wrong command route.');send(200,publicScene(store.command(body)));return;}
      if(action==='checkpoint'){send(201,store.checkpoint(id,branch,body.name));return;}
      if(action==='restore'){send(201,publicScene(store.restore(id,body.id)));return;}
    }
    throw new GameError('Not found.',404);
  }catch(e){send(e instanceof GameError?e.status:500,{error:e instanceof GameError?e.message:'The request could not be completed. Your last committed save is intact.'});if(!(e instanceof GameError))console.error(e);}
});
server.listen(port,'127.0.0.1',async()=>{
  if(smokeMode){try{const {smoke}=await import('../../tests/http-smoke.ts');await smoke(`http://127.0.0.1:${port}`);}catch(e){console.error(e);process.exitCode=1;}finally{server.close(()=>store.close());}}
  else console.log(`Dungeon mAIster: http://127.0.0.1:${port}\nOffline DM · no paid APIs · saves: ${saveDir}`);
});
server.on('error',error=>{console.error(`Could not start local server: ${error.message}`);store.close();process.exitCode=1;});
for(const signal of ['SIGINT','SIGTERM'])process.on(signal,()=>server.close(()=>{store.close();process.exit(0);}));
