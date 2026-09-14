import {icon,items} from './icons.js';
import {routePath,length} from './geometry.js';
import {conversationTarget} from './conversation.js';
import {drawWorld,drawActor,drawPortrait,drawMenuScene,validatePack} from './art.js';
const $=id=>document.getElementById(id);
let state=null, token='', selected=null, pack=null, previewPack=null, animation={}, pending=0, serial=Promise.resolve(), draftTimer, toastTimer, messageInFlight=false;
const canvas=$('world'),ctx=canvas.getContext('2d');
const packs=new Map();
let hovered=null, pointer=null, preview=[], travelTimer, travelEpoch=0, movement=null, activePanel=null, travelActive=false;
function closeContext(){$('object-menu').hidden=true;selected=null;}
function cancelTravel(){const wasTravelling=travelActive||state?.navigation;travelActive=false;travelEpoch++;clearTimeout(travelTimer);movement=null;if(wasTravelling)return command('stop').catch(()=>{});}
function scheduleTravel(){clearTimeout(travelTimer);if(!travelActive||!state?.navigation)return;const epoch=travelEpoch;travelTimer=setTimeout(()=>{if(travelActive&&epoch===travelEpoch&&state?.navigation)command('advance').catch(e=>travelFailed(e,epoch));},230);}
function navigate(params){travelActive=true;travelEpoch++;clearTimeout(travelTimer);closeContext();const epoch=travelEpoch;command('navigate',params).catch(e=>travelFailed(e,epoch));}
async function travelFailed(error,epoch){if(epoch!==travelEpoch)return;travelActive=false;await cancelTravel();toast(error.message);}
function toast(message){$('toast').textContent=message;$('toast').hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,7000);}
async function api(path,body){const res=await fetch(path,{method:body===undefined?'GET':'POST',headers:body===undefined?{}:{'Content-Type':'application/json','X-Session-Token':token},body:body===undefined?undefined:JSON.stringify(body)});const data=await res.json();if(!res.ok)throw new Error(data.error||`Request failed (${res.status}).`);return data;}
function route(action=''){return `/api/campaigns/${state.campaignId}/${state.branchId}${action?'/'+action:''}`;}
async function loadPack(id){if(!packs.has(id))packs.set(id,validatePack(await(await fetch(`/packs/${id}.json`)).json()));return packs.get(id);}
function enqueue(fn){pending++;$('request-status').textContent='Saving your next moment…';const task=serial.then(fn);serial=task.catch(e=>toast(e.message)).finally(()=>{pending--;$('request-status').textContent=pending?'Request queued…':'Your imagination is welcome here.';});return task;}
async function command(type,params={}){
  const navigationEpoch=travelEpoch;
  const identity=state&&`${state.campaignId}/${state.branchId}`;
  return enqueue(async()=>{
    if(!state||identity!==`${state.campaignId}/${state.branchId}`)throw new Error('The campaign changed; the queued action was cancelled.');
    const c={campaignId:state.campaignId,branchId:state.branchId,expectedRevision:state.revision,commandId:crypto.randomUUID(),type,...params};
    const localDraft=$('utterance').value;
    let next;
    try{next=await api(route('command'),c);}catch(e){
      // Retrying this exact ID after a lost response is safe: the service deduplicates it.
      if(e instanceof TypeError)next=await api(route('command'),c);else{state=await api(route());render();throw e;}
    }
    const previous=state;state=next;
    if(type==='utterance'&&$('utterance').value===params.text)$('utterance').value='';
    else if(type!=='ui')$('utterance').value=localDraft;
    if(previous.player.x!==state.player.x||previous.player.y!==state.player.y){animation={id:'hero',state:'walk',until:performance.now()+230};movement={from:previous.player,to:state.player,companionFrom:previous.companion,companionTo:state.companion,start:performance.now(),duration:220};}
    else if(previous.player.hp>state.player.hp)animation={id:'hero',state:'hit',until:performance.now()+500};
    else if(type==='attack')animation={id:'hero',state:'attack',until:performance.now()+500};
    if(type!=='ui'){const fresh=state.log.filter(e=>!previous.log.some(old=>old.id===e.id));const notice=fresh.findLast(e=>['Inspected','TravelStopped','ConversationReady','ItemsTransferred'].includes(e.type));if(notice)toast(notice.text);if(fresh.some(e=>e.type==='ConversationReady')){$('addressee').value=state.ui.addressee;$('utterance').focus();}}
    if(['navigate','advance'].includes(type)&&navigationEpoch===travelEpoch&&!state.navigation)travelActive=false;
    render();scheduleTravel();return state;
  });
}
function run(type,params){command(type,params).catch(()=>{});}
async function flushDraft(){clearTimeout(draftTimer);await serial;if(state&&($('utterance').value!==state.ui.draft||$('addressee').value!==state.ui.addressee))await command('ui',{draft:$('utterance').value,addressee:$('addressee').value});}
async function openCampaign(s){travelActive=false;travelEpoch++;clearTimeout(travelTimer);movement=null;closeContext();$('panel-dialog').close();activePanel=null;await serial;state=s;previewPack=null;pack=await loadPack(s.pack);$('shelf').hidden=true;$('shelf-button').hidden=false;$('play').hidden=false;$('utterance').value=s.ui.draft;try{const draft=JSON.parse(localStorage.getItem(`dm-draft:${s.campaignId}:${s.branchId}`)||'null');if(draft?.revision===s.revision)$('utterance').value=draft.text;}catch{}$('addressee').value=s.ui.addressee;selected=null;localStorage.setItem('dm-last',JSON.stringify([s.campaignId,s.branchId]));render();if(s.navigation)run('stop');}
function renderConversation(){
  if(state.interruption.pending?.type==='conversation')$('addressee').value=conversationTarget(state.interruption.pending);
  const target=conversationTarget(state.interruption.pending,$('addressee').value);
  const names={guardian:'The Reed Keeper',ferryman:'Tamsin',companion:'Iona'};
  const talking=!!names[target];$('conversation').hidden=!talking;
  $('reply-label').textContent=talking?`Reply to ${names[target]}`:'Your words & actions';
  $('utterance').placeholder=talking?`What do you say to ${names[target]}?`:'What do you say or do?';
  $('play').classList.toggle('in-conversation',talking);
  $('panel-dialog').style.maxHeight=talking?'calc(100vh - 385px)':'';
  if(!talking)return;
  $('dialogue-name').textContent=names[target];
  const p=state.interruption.pending;
  const latest=state.log.findLast(e=>e.type==='NPCSpoke'&&e.speaker===target);
  $('dialogue-words').textContent=p?.type==='conversation'&&conversationTarget(p)===target?p.text:latest?.text||`You have ${names[target]}'s attention. What do you say?`;
  $('leave-conversation').hidden=p?.type==='conversation';
  const actor=target==='companion'?state.companion:{id:target,facing:'south',appearance:{body:'warm',hair:'short',outfit:target==='guardian'?'keeper':'scholar',weapon:'none'}};
  const c=$('dialogue-portrait').getContext('2d');c.clearRect(0,0,96,96);drawPortrait(c,actor,previewPack||pack,96,96);
}
function address(target){cancelTravel();closeContext();$('addressee').value=target;renderConversation();run('ui',{addressee:target,draft:$('utterance').value});$('utterance').focus();}
$('leave-conversation').onclick=()=>address('dm');
$('talk-companion').onclick=()=>address('companion');
function render(){
  if(!state)return;
  $('title').textContent=state.title;$('hero-name').textContent=state.player.name;$('speaker').textContent=state.player.name;$('hp').textContent=`${state.player.hp}/${state.player.maxHp}`;$('health-fill').style.width=`${state.player.hp/state.player.maxHp*100}%`;
  $('relationship').textContent=state.facts.trust?'Companion · trust earned':'Companion · watchful';$('clock').textContent=`${state.combat?'Tactical encounter':state.navigation?'Travelling':'Free exploration'}`;$('mode').textContent=state.outcome?'Chapter complete':state.interruption.pending?'Scene paused':state.combat?'In combat · your turn':'Exploring';$('saved').textContent=`Saved · revision ${state.revision}`;
  $('art-button').textContent=`Art: ${(previewPack||pack).name}${previewPack?' (preview)':''}`;
  if(selected&&!visibleTargets().some(e=>e.id===selected))closeContext();
  for(const option of $('addressee').options){if(['guardian','ferryman'].includes(option.value))option.hidden=!state.entities.some(e=>e.id===option.value)&&conversationTarget(state.interruption.pending)!==option.value;}
  if($('addressee').selectedOptions[0]?.hidden)$('addressee').value='dm';
  const p=state.interruption.pending;const replyTo=conversationTarget(p);$('addressee').options[0].textContent=replyTo==='dm'?'Dungeon mAIster':`Reply to ${replyTo==='ferryman'?'Tamsin':'The Reed Keeper'} (scene)`;$('interruption').hidden=!p||!!state.outcome||p.type==='conversation';if(p){$('interruption-text').textContent=p.text;$('continue-button').hidden=p.type!=='announcement';}
  $('ending').hidden=!state.outcome;$('ending-title').textContent=state.outcome||'';
  const log=$('story-log');const atBottom=log.scrollHeight-log.scrollTop-log.clientHeight<60;log.replaceChildren();for(const event of state.log.filter(e=>e.text&&!['DiceRolled','Inspected'].includes(e.type)).slice(-35)){
    const p=document.createElement('p');p.className=`story-entry${event.type==='PlayerUtterance'?' player':''}`;const label=document.createElement('small');label.textContent=event.type==='PlayerUtterance'?state.player.name.toUpperCase():'DUNGEON mAISTER';p.append(label,document.createTextNode(event.text));log.append(p);
  }if(atBottom)log.scrollTop=log.scrollHeight;
  renderConversation();
  if(activePanel==='inventory')renderInventory();
  for(const [id,actor] of [['portrait',state.player],['companion-portrait',state.companion]]){const c=$(id).getContext('2d');c.clearRect(0,0,64,64);drawPortrait(c,actor,previewPack||pack,64,64);}
}
async function shelf(){cancelTravel();closeContext();await flushDraft();state=null;$('play').hidden=true;$('shelf').hidden=false;$('shelf-button').hidden=true;drawMenuScene($('menu-art').getContext('2d'),await loadPack('marsh-v1'));$('panel-dialog').close();const campaigns=await api('/api/campaigns');const list=$('campaign-list');list.replaceChildren();if(!campaigns.length){const p=document.createElement('p');p.className='empty-party';p.textContent='An empty shelf. Your first adventure is waiting.';list.append(p);}for(const s of campaigns){const button=document.createElement('button');button.className='book';const meta=document.createElement('span');meta.className='book-meta';meta.textContent=s.branchId==='main'?'A NEW PATH':'ANOTHER TIMELINE';const title=document.createElement('strong');title.textContent=s.title;const small=document.createElement('small');small.textContent=`${s.hero} · ${s.clock} moments · ${s.outcome||'The drowned shrine'}${s.corrupt?' · Checksum damaged':''}`;button.append(meta,title,small);button.onclick=()=>api(`/api/campaigns/${s.campaignId}/${s.branchId}`).then(openCampaign).catch(e=>toast(e.message));const card=document.createElement('article');card.className='campaign-card';const remove=document.createElement('button');remove.className='delete-party';remove.textContent='Delete party';remove.setAttribute('aria-label',`Delete ${s.hero}'s party: ${s.title}`);remove.onclick=async()=>{
 if(!window.confirm(`Delete ${s.hero}'s party in “${s.title}”? All timelines, progress and checkpoints for this party will be permanently deleted.`))return;
 remove.disabled=true;
 try{await api(`/api/campaigns/${s.campaignId}/delete`,{campaignId:s.campaignId});
  for(let i=localStorage.length-1;i>=0;i--){const key=localStorage.key(i);if(key?.startsWith(`dm-draft:${s.campaignId}:`))localStorage.removeItem(key);}
  try{const last=JSON.parse(localStorage.getItem('dm-last')||'null');if(last?.[0]===s.campaignId)localStorage.removeItem('dm-last');}catch{}
  await shelf();toast('Party and all its saved timelines deleted.');
 }catch(e){remove.disabled=false;toast(e.message);}
 };card.append(button,remove);list.append(card);}}
function visibleTargets(){return [...state.entities,...(Number.isFinite(state.companion.x)?[{...state.companion,kind:'npc'}]:[])];}
function selectEntity(id){selected=id;const e=visibleTargets().find(e=>e.id===id);if(!e)return;const menu=$('object-menu'),head=$('object-heading'),actions=$('object-actions');head.replaceChildren(icon(e.kind));const label=document.createElement('strong');label.textContent=e.name;head.append(label);actions.replaceChildren();
  const add=(name,kind,fn)=>{const button=document.createElement('button');button.append(icon(kind),document.createTextNode(name));button.onclick=fn;actions.append(button);};
  if(e.id!=='companion')add('Examine','inspect',()=>{closeContext();command('inspect',{target:e.id}).catch(()=>{});});
  if(['npc','guardian'].includes(e.kind))add('Talk','talk',()=>e.id==='companion'?address('companion'):navigate({target:e.id,action:'talk'}));
  if(e.id!=='guardian'&&e.id!=='companion'){const labels={crate:'Take supplies',ferryman:state.facts.rescued?'Already rescued':'Help Tamsin',sluice:state.facts.channelOpen?'Channel open':'Clear silt',bell:'Take bell',inscription:'Read inscription',exit:'Leave shrine'};if(!(e.id==='ferryman'&&state.facts.rescued)&&!(e.id==='sluice'&&state.facts.channelOpen)&&!(e.id==='crate'&&state.inventory.includes('spade')))add(labels[e.id]||'Interact',e.kind,()=>navigate({target:e.id,action:'interact'}));}
  if(e.id==='guardian'&&!state.facts.guardianFriendly&&!state.facts.guardianDefeated)add('Attack','attack',()=>navigate({target:e.id,action:'attack'}));
  const box=canvas.getBoundingClientRect(),shell=canvas.parentElement.getBoundingClientRect();menu.hidden=false;menu.style.left=`${Math.max(8,Math.min(shell.width-220,(e.x+.5)/23*box.width))}px`;menu.style.top=`${Math.max(42,Math.min(shell.height-menu.offsetHeight-35,(e.y+.5)/15*box.height+box.top-shell.top))}px`;$('hover-tip').hidden=true;actions.querySelector('button')?.focus();
}
$('shelf-button').onclick=()=>shelf().catch(e=>toast(e.message));$('new-button').onclick=()=>$('create-dialog').showModal();
for(const b of document.querySelectorAll('[data-close]'))b.onclick=()=>b.closest('dialog').close();
$('create-form').onsubmit=async e=>{e.preventDefault();const button=e.submitter;button.disabled=true;try{const values=Object.fromEntries(new FormData(e.target));await openCampaign(await api('/api/campaigns',values));$('create-dialog').close();}catch(e){toast(e.message);}finally{button.disabled=false;}};
$('composer').onsubmit=async e=>{e.preventDefault();const text=$('utterance').value.trim();if(!text||messageInFlight)return;cancelTravel();closeContext();clearTimeout(draftTimer);messageInFlight=true;$('send-button').disabled=true;const addressee=$('addressee').value;try{await command('ui',{draft:text,addressee});await command('utterance',{text,addressee});}catch{}finally{messageInFlight=false;$('send-button').disabled=false;}};
$('utterance').onkeydown=e=>{if(e.key==='Enter'&&!e.shiftKey){e.preventDefault();$('composer').requestSubmit();}};
$('utterance').oninput=()=>{clearTimeout(draftTimer);draftTimer=setTimeout(()=>{if(state){run('ui',{draft:$('utterance').value,addressee:$('addressee').value});}},350);};
$('addressee').onchange=()=>run('ui',{addressee:$('addressee').value,draft:$('utterance').value});
$('continue-button').onclick=()=>run('continue');
function mapPoint(e){const b=canvas.getBoundingClientRect();return{x:Math.max(0,Math.min(22,(e.clientX-b.left)/b.width*23-.5)),y:Math.max(0,Math.min(14,(e.clientY-b.top)/b.height*15-.5))};}
function entityAt(p){return visibleTargets().filter(e=>Math.abs(e.x-p.x)<.55&&p.y>e.y-1&&p.y<e.y+.55).sort((a,b)=>length(a,p)-length(b,p))[0];}
canvas.onpointermove=e=>{if(!state)return;pointer=mapPoint(e);hovered=entityAt(pointer)?.id??null;canvas.style.cursor=hovered?'pointer':'crosshair';preview=hovered?[]:routePath(state.map,state.player,pointer,state.entities);const tip=$('hover-tip');tip.hidden=!hovered||!$('object-menu').hidden;if(hovered){tip.textContent=visibleTargets().find(e=>e.id===hovered).name;tip.style.left=`${Math.min(canvas.parentElement.clientWidth-180,Math.max(8,e.offsetX+15))}px`;tip.style.top=`${e.offsetY+canvas.offsetTop+15}px`;}};
canvas.onpointerleave=()=>{hovered=null;pointer=null;preview=[];$('hover-tip').hidden=true;};
canvas.onclick=e=>{if(!state)return;const p=mapPoint(e),entity=entityAt(p);if(entity){cancelTravel();selectEntity(entity.id);}else navigate({x:Number(p.x.toFixed(4)),y:Number(p.y.toFixed(4))});};
canvas.oncontextmenu=e=>{e.preventDefault();if(state){const entity=entityAt(mapPoint(e));if(entity){cancelTravel();selectEntity(entity.id);}else{cancelTravel();closeContext();}}};
document.addEventListener('pointerdown',e=>{if(!$('object-menu').contains(e.target)&&e.target!==canvas)closeContext();});
document.addEventListener('keydown',e=>{
 if(!state)return;const typing=['INPUT','TEXTAREA','SELECT'].includes(document.activeElement.tagName),key=e.key.toLowerCase();
 if(e.key==='Escape'){e.preventDefault();closeContext();$('panel-dialog').close();activePanel=null;cancelTravel();return;}
 if(typing||e.ctrlKey||e.metaKey||e.altKey)return;
 if(key==='i'||key==='j'){e.preventDefault();(key==='i'?$('inventory-button'):$('journal-button')).click();return;}
 if(e.key==='/'){e.preventDefault();$('utterance').focus();return;}
 if(key==='f'){e.preventDefault();const es=visibleTargets();if(es.length){const i=es.findIndex(e=>e.id===hovered);hovered=es[(i+1)%es.length].id;toast(`${es[(i+1)%es.length].name} · E for actions`);}return;}
 if(key==='e'&&hovered){e.preventDefault();cancelTravel();selectEntity(hovered);return;}
 if(document.querySelector('dialog[open]')||document.activeElement.tagName==='BUTTON')return;
 const d={ArrowUp:[0,-1],w:[0,-1],ArrowDown:[0,1],s:[0,1],ArrowLeft:[-1,0],a:[-1,0],ArrowRight:[1,0],d:[1,0]}[e.key];if(d){e.preventDefault();if(!pending)navigate({x:state.player.x+d[0],y:state.player.y+d[1]});}
});
$('art-button').onclick=async()=>{previewPack=previewPack?null:await loadPack(state.pack==='marsh-v1'?'ember-v1':'marsh-v1');render();};
function panel(title){cancelTravel();closeContext();$('panel-title').textContent=title;$('panel-content').replaceChildren();$('panel-dialog').show();return $('panel-content');}
function togglePanel(kind,title){if(activePanel===kind&&$('panel-dialog').open){$('panel-dialog').close();activePanel=null;canvas.focus();return null;}activePanel=kind;return panel(title);}
function renderInventory(){const body=$('panel-content');body.replaceChildren();const intro=document.createElement('p');intro.className='panel-subtitle';intro.textContent=`${state.player.name} · ${state.inventory.length} items carried`;body.append(intro);const grid=document.createElement('div');grid.className='inventory-grid';const detail=document.createElement('div');detail.className='item-detail';detail.textContent='Select an item to examine it.';
 for(const id of state.inventory){const item=items[id],button=document.createElement('button');button.className='inventory-item';button.append(icon(id));const name=document.createElement('span');name.textContent=item.name;const category=document.createElement('small');category.textContent=item.category;button.append(name,category);button.title=item.text;button.onclick=()=>{detail.replaceChildren(icon(id));const title=document.createElement('h3');title.textContent=item.name;const text=document.createElement('p');text.textContent=item.text;detail.append(title,text);if(id==='lantern'){const toggle=document.createElement('button');toggle.textContent=state.lanternLit?'Shutter lantern':'Light lantern';toggle.onclick=()=>run('lantern');detail.append(toggle);}else{const use=document.createElement('button');use.textContent='Describe how you use it';use.onclick=()=>{$('panel-dialog').close();activePanel=null;$('utterance').focus();};detail.append(use);}};grid.append(button);}
 for(let i=state.inventory.length;i<12;i++){const slot=document.createElement('div');slot.className='empty-slot';grid.append(slot);}body.append(grid,detail);if(!state.inventory.length)detail.textContent='Your pack is empty. Look for supplies in the shrine.';
}
$('inventory-button').onclick=()=>{if(togglePanel('inventory','Your belongings'))renderInventory();};
$('journal-button').onclick=()=>{const body=togglePanel('journal','Your journal');if(!body)return;const intro=document.createElement('p');intro.className='panel-subtitle';intro.textContent=state.premise;body.append(intro);for(const e of state.log.filter(e=>e.text&&!['PlayerUtterance','Resumed','TravelStopped'].includes(e.type))){const row=document.createElement('div');row.className='journal-line';const label=document.createElement('small');label.textContent=e.type==='DiceRolled'?'DICE & CONSEQUENCES':e.type==='Inspected'?'OBSERVATIONS':'YOUR STORY';const text=document.createElement('p');text.textContent=e.text;row.append(label,text);body.append(row);}};
async function saves(){cancelTravel();activePanel='saves';await flushDraft();const body=panel('Bookmarks in your story');const note=document.createElement('p');note.className='muted';note.textContent='Every action is autosaved. Restoring reopens a timeline still at that bookmark. If play has moved on, it creates a new timeline and preserves the original.';body.append(note);const form=document.createElement('form'),input=document.createElement('input'),button=document.createElement('button');input.placeholder='Name this moment';input.maxLength=80;input.required=true;input.setAttribute('aria-label','Checkpoint name');button.textContent='Create checkpoint';form.append(input,button);form.onsubmit=async e=>{e.preventDefault();try{await flushDraft();await api(route('checkpoint'),{name:input.value});await saves();}catch(e){toast(e.message);}};body.append(form);const exportButton=document.createElement('button');exportButton.textContent='Export this timeline';exportButton.onclick=async()=>{try{await flushDraft();const archive=await api(route('export'),{});const url=URL.createObjectURL(new Blob([JSON.stringify(archive)],{type:'application/json'}));const link=document.createElement('a');link.href=url;link.download=`dungeon-maister-${state.campaignId}.json`;link.click();setTimeout(()=>URL.revokeObjectURL(url),1000);}catch(e){toast(e.message);}};body.append(exportButton);
  for(const cp of await api(route('checkpoints'))){const row=document.createElement('div');row.className='checkpoint';const name=document.createElement('span');name.textContent=cp.name;const restore=document.createElement('button');restore.textContent='Resume from bookmark';restore.onclick=async()=>{restore.disabled=true;try{await flushDraft();await openCampaign(await api(route('restore'),{id:cp.id}));$('panel-dialog').close();}catch(e){toast(e.message);}finally{restore.disabled=false;}};row.append(name,restore);body.append(row);}
}
$('save-button').onclick=()=>saves().catch(e=>toast(e.message));$('import-button').onclick=()=>$('import-file').click();$('import-file').onchange=async e=>{try{const file=e.target.files[0];if(!file)return;if(file.size>8_000_000)throw new Error('Save exceeds the 8 MB import limit.');await openCampaign(await api('/api/import',JSON.parse(await file.text())));}catch(e){toast(e.message);}finally{e.target.value='';}};
window.addEventListener('beforeunload',()=>{if(state)localStorage.setItem(`dm-draft:${state.campaignId}:${state.branchId}`,JSON.stringify({revision:state.revision,text:$('utterance').value}));});
function frame(time){if(state&&pack&&!$('play').hidden){let view=state;if(movement){const t=Math.min(1,(time-movement.start)/movement.duration);if(t<1&&!matchMedia('(prefers-reduced-motion: reduce)').matches){const lerp=(a,b)=>({...b,x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t});view={...state,player:lerp(movement.from,movement.to),companion:Number.isFinite(movement.companionFrom.x)&&Number.isFinite(movement.companionTo.x)?lerp(movement.companionFrom,movement.companionTo):state.companion};}else movement=null;}drawWorld(ctx,view,previewPack||pack,time,hovered||selected,animation,{path:preview,destination:state.navigation||pointer});}requestAnimationFrame(frame);}requestAnimationFrame(frame);
try{({token}=await api('/api/session'));await shelf();}catch(e){toast(`Could not connect to the local service: ${e.message}`);}
