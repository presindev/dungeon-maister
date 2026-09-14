// DOM/transport regression, not browser or screenshot QA.
import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {Store} from '../apps/service/store.ts';
import {publicScene} from '../packages/scene/visibility.ts';
import {conversationTarget} from '../packages/contracts/conversation.js';
import {routePath,length} from '../packages/scene/geometry.js';
class Element {
 id:string;tagName:string;children:Element[]=[];value='';textContent='';hidden=false;open=false;style:Record<string,string>={};className='';width=920;height=600;offsetTop=40;offsetHeight=150;clientWidth=920;clientHeight=600;scrollHeight=0;scrollTop=0;parentElement:any;
 classList={toggle(_name:string,_force:boolean){}};
 onclick:any;onsubmit:any;onkeydown:any;oninput:any;onchange:any;onpointermove:any;onpointerleave:any;oncontextmenu:any;
 constructor(tag='div',id=''){this.id=id;this.tagName=tag.toUpperCase();}
 get options(){return this.children;}get selectedOptions(){return this.children.filter(c=>c.value===this.value);}
 append(...children:any[]){this.children.push(...children);}replaceChildren(...children:any[]){this.children=children;}
 getContext(){return new Proxy({canvas:this},{get:(target:any,key)=>target[key]??(()=>{})});}
 setAttribute(){}focus(){}show(){this.open=true;}showModal(){this.open=true;}close(){this.open=false;}contains(e:Element){return this.children.includes(e);}
 getBoundingClientRect(){return {left:0,top:40,width:920,height:600};}querySelector(){return this.children.find(c=>c.tagName==='BUTTON');}click(){return this.onclick?.();}
}
for(const mode of ['cancel','reject','dialogue','delete'])test(mode==='delete'?'shelf deletion cancellation preserves a party and confirmation removes it':mode==='dialogue'?'direct conversation selects Iona, shows her reply and preserves drafts through panels':mode==='reject'?'rejected travel preserves the refusal without a spurious stop':'opening inventory during the first pending movement cancels travel and keeps the composer draft',async()=>{
 const rejected=mode==='reject';
 const store=new Store(':memory:');try{
 const campaign=store.create({seed:0}),nodes=new Map<string,Element>(),listeners=new Map();
 const get=(id:string)=>{if(!nodes.has(id))nodes.set(id,new Element(id==='world'?'canvas':'div',id));return nodes.get(id)!;};
 const doc={getElementById:get,createElement:(tag:string)=>new Element(tag),createTextNode:(text:string)=>Object.assign(new Element(),{textContent:text}),querySelectorAll:()=>[],querySelector:()=>null,addEventListener:(event:string,fn:any)=>listeners.set(event,fn),activeElement:new Element('body')};
 get('world').parentElement=new Element();get('utterance').value='';get('addressee').value='dm';for(const value of ['dm','guardian','ferryman','companion'])get('addressee').append(Object.assign(new Element('option'),{value}));
 const timers=new Map<number,()=>void>();let timer=0,release:()=>void=()=>{},started:()=>void=()=>{};const waiting=new Promise<void>(r=>started=r),block=new Promise<void>(r=>release=r);const issued:string[]=[];
 const fetch=async(path:string,options:any={})=>{
 let data:any;
 if(path==='/api/session')data={token:'test'};
 else if(path.startsWith('/packs/'))data={name:'Test',palette:{}};
 else if(path==='/api/campaigns')data=store.list();
 else if(path.endsWith('/delete'))data=store.deleteParty(JSON.parse(options.body).campaignId);
 else if(path.endsWith('/command')){const command=JSON.parse(options.body);issued.push(command.type);if(command.type==='navigate'){started();await block;if(rejected)return {ok:false,json:async()=>({error:'The keeper blocks your reach. Their agreement is needed.'})};}data=publicScene(store.command(command));}
 else data=publicScene(store.read(campaign.campaignId,'main'));
 return {ok:true,json:async()=>data};
 };
 const source=readFileSync(new URL('../apps/game/game.js',import.meta.url),'utf8').replace(/^import .*;\n/gm,'');
 const AsyncFunction=Object.getPrototypeOf(async function(){}).constructor;
 const bootstrap=new AsyncFunction('document','window','localStorage','fetch','requestAnimationFrame','setTimeout','clearTimeout','drawWorld','drawActor','drawPortrait','drawMenuScene','validatePack','conversationTarget','icon','items','routePath','length',source+'\nreturn {settle:()=>serial,state:()=>state};');
 let confirmDeletion=false;const runtime=await bootstrap(doc,{addEventListener(){},confirm(){return confirmDeletion;}},{getItem(){return null;},setItem(){}},fetch,()=>{},(fn:()=>void)=>{timers.set(++timer,fn);return timer;},(id:number)=>timers.delete(id),()=>{},()=>{},()=>{},()=>{},(p:any)=>p,conversationTarget,()=>new Element(),{},routePath,length);
 if(mode==='delete'){const remove=get('campaign-list').children[0].children[1];await remove.onclick();assert.equal(store.list().length,1);confirmDeletion=true;await remove.onclick();assert.equal(store.list().length,0);assert.match(get('campaign-list').children[0].textContent,/empty shelf/);return;}
 await get('campaign-list').children[0].children[0].onclick();get('utterance').value='I want to try something unusual';
 if(mode==='dialogue'){
 get('talk-companion').onclick();await runtime.settle();assert.equal(get('conversation').hidden,false);assert.equal(get('dialogue-name').textContent,'Iona');assert.equal(runtime.state().ui.addressee,'companion');
 get('utterance').value='hi';await get('composer').onsubmit({preventDefault(){}});await runtime.settle();assert.match(get('dialogue-words').textContent,/Iona/);
 get('utterance').value='A reply in progress';get('inventory-button').onclick();assert.equal(get('conversation').hidden,false);assert.equal(get('utterance').value,'A reply in progress');
 get('leave-conversation').onclick();await runtime.settle();assert.equal(get('conversation').hidden,true);assert.equal(runtime.state().ui.addressee,'dm');assert.equal(get('utterance').value,'A reply in progress');return;
 }
 get('world').onclick({clientX:156,clientY:420});await waiting;
 if(rejected){release();await runtime.settle();await runtime.settle();assert.deepEqual(issued,['navigate']);assert.equal(get('toast').textContent,'The keeper blocks your reach. Their agreement is needed.');assert.equal(get('utterance').value,'I want to try something unusual');return;}
 get('inventory-button').onclick();assert.equal(get('panel-dialog').open,true);assert.equal(get('utterance').value,'I want to try something unusual');
 release();await runtime.settle();await runtime.settle();
 assert.deepEqual(issued,['navigate','stop']);assert.equal(runtime.state().navigation,null);assert.equal(get('utterance').value,'I want to try something unusual');
 for(const fn of [...timers.values()])fn();await runtime.settle();assert.equal(issued.includes('advance'),false);
 }finally{store.close();}
});
