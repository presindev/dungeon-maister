import { assert, GameError, type State, type Command, type Event, type Proposal, validateCommand } from '../contracts/index.ts';
import { conversationTarget } from '../contracts/conversation.js';
import { nextRandom, pathTo } from '../worldgen/index.ts';
import { canSee, rememberVisible } from '../scene/visibility.ts';
import { routePath, clearSegment, length } from '../scene/geometry.js';
import { offlineDM, type DMAdapter } from '../dm/offline.ts';
export function resolveAction(input: State, c: Command, dm: DMAdapter = offlineDM): {state: State; events: Event[]} {
  validateCommand(c);
  assert(c.campaignId===input.campaignId && c.branchId===input.branchId,'Wrong campaign or branch.',409);
  assert(c.expectedRevision===input.revision,'This action is stale. Reload the latest state.',409);
  const s=structuredClone(input); const events:Event[]=[];
  const emit=(type:string,text:string,data:Record<string,unknown>={},authority:Event['authority']='platform')=>{
    const e={id:`${s.branchId}:${s.revision+1}:${events.length}`,type,text,data,cause:c.commandId,authority}; events.push(e);s.log.push(e);return e;
  };
  const distance=(target:string)=>{const e=s.entities.find(e=>e.id===target);assert(e,'That object is not present.');return Math.abs(s.player.x-e.x)+Math.abs(s.player.y-e.y);};
  const nearby=(target:string,reach=2)=>{assert(distance(target)<=reach,'Move closer first. No time or resources spent.');assert(clearSegment(s.map,s.player,s.entities.find(e=>e.id===target)!,0,true),'An obstacle blocks your reach.');};
  const roll=(sides:number)=>{s.rng=nextRandom(s.rng);const n=1+Math.floor(s.rng/4294967296*sides);emit('DiceRolled',`d${sides}: ${n}`,{sides,result:n,rng:s.rng},'campaign-ruling');return n;};
  const pause=(id:string,text:string,type:'announcement'|'conversation'='announcement')=>{
    if(s.interruption.delivered.includes(id) || s.interruption.pending?.id===id || s.interruption.queue.some(p=>p.id===id)) return;
    const p={id,type,text};
    if(s.interruption.pending) s.interruption.queue.push(p);
    else {s.interruption.status='pauseRequested'; s.interruption.pending=p; s.interruption.status=type==='conversation'?'awaitingPlayer':'announcing';}
    emit('DMInterrupted',text,{trigger:id,type});
  };
  const resume=()=>{
    const p=s.interruption.pending;if(p)s.interruption.delivered.push(p.id);
    s.interruption.status='resuming'; s.interruption.pending=s.interruption.queue.shift() || null;
    s.interruption.status=s.interruption.pending?(s.interruption.pending.type==='announcement'?'announcing':'awaitingPlayer'):'running';
  };
  const tick=(n=1)=>{s.clock+=n;
    if(s.clock>=12 && !s.facts.channelOpen && !s.outcome) pause('rising-water','A cold current curls around your boots. Iona points at the silted sluice. “That water has somewhere else it could go.”');
  };
  const enemyTurn=()=>{
    if(!s.combat || s.facts.guardianDefeated || s.facts.guardianFriendly)return;
    const g=s.entities.find(e=>e.id==='guardian')!;
    if(distance('guardian')>2){const dx=Math.sign(s.player.x-g.x),dy=Math.sign(s.player.y-g.y);const choices=[{x:g.x+dx,y:g.y},{x:g.x,y:g.y+dy}];const p=choices.find(p=>['.','='].includes(s.map[p.y]?.[p.x])&&(p.x!==g.x||p.y!==g.y));if(p){g.x=p.x;g.y=p.y;}emit('EnemyMoved','The keeper advances.',{x:g.x,y:g.y});return;}
    const hit=roll(20)+2;if(hit>=11){const damage=roll(4);s.player.hp=Math.max(0,s.player.hp-damage);emit('DamageApplied',`The keeper strikes for ${damage}.`,{target:'hero',damage},'campaign-ruling');}else emit('AttackMissed','The keeper’s blade passes wide.',{},'campaign-ruling');
    if(s.player.hp===0){s.combat=false;pause('incapacitated','You fall, unable to continue. This experimental slice stops at incapacitation; it does not declare you dead. Restore a checkpoint to explore another timeline.');}
  };
  // Non-proximity legality of an effect, mirrored exactly from act's assert calls (keep both in sync; the
  // C# port has the same helper). Used to refuse a navigate up front and to explain a refused arrival.
  const blocked=(action:string):string|null=>{
    switch(action){
      case 'supplies':return s.inventory.includes('spade')?'The crate is empty; you already have its supplies.':null;
      case 'rescue':return s.facts.rescued?'Tamsin is already free.':null;
      case 'dig':return !s.inventory.includes('spade')?'You need a spade for this packed silt. There is one in the supply crate.':s.facts.channelOpen?'The channel is already open.':null;
      case 'negotiate':return s.facts.guardianDefeated?'The keeper is no longer standing here to negotiate.':null;
      case 'takeBell':return s.facts.bellTaken?'You already carry the bell.':!(s.facts.guardianFriendly||s.facts.guardianDefeated||s.facts.diverted)?'The keeper blocks your reach. Their attention, agreement, or ability to stop you must change first.':null;
      case 'attack':return s.facts.guardianDefeated?'The keeper has already yielded.':s.facts.guardianFriendly?'The keeper has accepted peace. Betrayal adjudication is outside this offline slice.':null;
      default:return null; // inspect, leave: proximity/visibility only
    }
  };
  const act=(action:string,target?:string)=>{
    assert(!s.outcome,'This chapter has ended. Restore a checkpoint to explore another outcome.');
    assert(s.player.hp>0,'You are incapacitated. Restore a checkpoint.');
    switch(action){
      case 'inspect': {const e=s.entities.find(e=>e.id===target);assert(e&&canSee(s,e),'You cannot see that object.');emit('Inspected',e.description,{target});if(target==='inscription'&&distance(target)<=2){nearby(target);s.facts.clue=true;emit('ClueDiscovered','The inscription reads: “Let the river have a road, and the bell may rest.”',{fact:'clue'});}return;}
      case 'supplies': nearby('crate');assert(!s.inventory.includes('spade'),'The crate is empty; you already have its supplies.');s.inventory.push('rope','spade','lantern');emit('ItemsTransferred','You take a rope, a spade and an oil lantern.',{from:'crate',to:'hero',items:['rope','spade','lantern']});break;
      case 'rescue': nearby('ferryman',s.inventory.includes('rope')?4:2);assert(!s.facts.rescued,'Tamsin is already free.');s.facts.rescued=true;s.facts.trust=1;emit('FerrymanRescued','You lever the beam clear. Tamsin crawls onto dry stone. Iona kneels to help; she saw you stop for a stranger.',{trust:1},'campaign-ruling');pause('rescue-callback','“There’s a channel under the shrine,” Tamsin says. “Give the river another path and the keeper can let the bell go.”','conversation');break;
      case 'dig': nearby('sluice');assert(s.inventory.includes('spade'),'You need a spade for this packed silt. There is one in the supply crate.');assert(!s.facts.channelOpen,'The channel is already open.');s.facts.channelOpen=true;emit('ChannelOpened','Your spade breaks through the silt. Water pours into the old channel; the shrine floor begins to drain.',{},'campaign-ruling');pause('keeper-water','The keeper lowers their blade. “You changed the river’s course. Perhaps we can change ours.”','conversation');break;
      case 'negotiate':nearby('guardian',6);assert(!s.facts.guardianDefeated,'The keeper is no longer standing here to negotiate.');if(s.facts.channelOpen || s.facts.rescued || s.facts.clue){s.facts.guardianFriendly=true;s.combat=false;emit('AgreementReached',s.facts.channelOpen?'The keeper agrees to release the bell: the open channel now protects the village.': 'The keeper agrees to stand aside, trusting your help for the village. The river still needs another path before you take the bell.',{basis:s.facts.channelOpen?'channel':s.facts.rescued?'rescue':'inscription'},'campaign-ruling');}else{emit('NPCSpoke','“Show me that the village matters to you,” says the keeper. “Help the ferryman, read what the shrine asks, or give the river another path.”');return;}break;
      case 'takeBell':nearby('bell');assert(!s.facts.bellTaken,'You already carry the bell.');assert(s.facts.guardianFriendly||s.facts.guardianDefeated||s.facts.diverted,'The keeper blocks your reach. Their attention, agreement, or ability to stop you must change first.');s.facts.bellTaken=true;s.inventory.push('tide bell');emit('BellTaken',s.facts.channelOpen?'You lift the silent bell. The channel carries the river safely onward.':'You lift the bell. The river surges toward the village; taking it has a cost that remains yours to address.',{},'campaign-ruling');if(!s.facts.channelOpen)pause('bell-consequence','The keeper points downstream. “You have the bell. Who has the river?” The sluice can still be opened.');break;
      case 'attack':nearby('guardian');assert(!s.facts.guardianDefeated,'The keeper has already yielded.');assert(!s.facts.guardianFriendly,'The keeper has accepted peace. Betrayal adjudication is outside this offline slice.');s.combat=true;emit('TurnStarted','You commit to a strike. The keeper will respond after it.',{},'campaign-ruling');if(roll(20)+3>=11){const damage=roll(6)+1;s.guardianHp=Math.max(0,s.guardianHp-damage);emit('DamageApplied',`Your strike deals ${damage}.`,{target:'guardian',damage},'campaign-ruling');if(s.guardianHp===0){s.facts.guardianDefeated=true;s.combat=false;emit('GuardianYielded','The keeper drops to one knee and yields. The bell is within reach.',{},'campaign-ruling');}}else emit('AttackMissed','Your strike glances from the keeper’s armor.',{},'campaign-ruling');break;
      case 'leave':nearby('exit');s.outcome=s.facts.bellTaken?(s.facts.channelOpen?'A bell won, a village spared':'A bell won, a village endangered'):s.facts.channelOpen?'The river has a road':s.facts.rescued?'A life brought home':'The shrine left behind';s.combat=false;emit('AdventureEnded',`${s.outcome}. ${s.facts.rescued?'Tamsin comes with you and remembers the rescue.':'Tamsin’s fate remains unresolved.'} ${s.facts.trust?'Iona carries a new trust in you.':'Iona walks quietly beside you.'} The world keeps these facts.`,{outcome:s.outcome},'campaign-ruling');break;
      default:assert(false,'Unsupported effect. No consequences applied.');
    }
    tick();enemyTurn();
  };
  const validateRuling=(p:Proposal)=>{
    assert(p && p.campaignId===s.campaignId && p.branchId===s.branchId,'Ruling belongs to another timeline.');
    assert(['divert','swing'].includes(p.action)&&p.dc===10,'Unsupported ruling parameters.');
    assert(p.target===(p.action==='swing'?'bell':'guardian'),'Invalid ruling target.');
    assert(!s.facts.guardianDefeated && !s.facts.guardianFriendly,'The keeper no longer needs to be bypassed.');
    assert(!s.combat,'Resolve or retreat from this exchange before attempting a stunt.');
    if(p.action==='swing'){nearby('bell',4);assert(s.inventory.includes('rope'),'You need the rope from the supply crate.');}
  };
  const acceptRuling=()=>{
    const p=s.interruption.pending?.proposal;assert(p,'There is no ruling to resolve.');validateRuling(p);assert(s.player.hp>0&&!s.outcome,'This action is unavailable.');
    s.precedents.push(p);emit('RulingAccepted',p.stakes,{...p},'campaign-ruling');resume();
    const result=roll(20)+2;const success=result>=p.dc!;
    if(p.action==='divert'){if(success){s.facts.diverted=true;const g=s.entities.find(e=>e.id==='guardian')!;g.x=13;g.y=10;}else{s.facts.alarm++;const g=s.entities.find(e=>e.id==='guardian')!;g.x=15;g.y=7;}}
    if(p.action==='swing'){if(success){s.player.x=19;s.player.y=8;s.facts.diverted=true;}else s.player.hp=Math.max(0,s.player.hp-2);}
    emit('RulingResolved',success?(p.action==='divert'?'Your sound draws the keeper toward the landing. The bell is unguarded.':'You swing onto the far side of the bell frame. The keeper is behind you.'):(p.action==='divert'?'The keeper recognizes the diversion and draws closer. The alarm rises.':'The rope slips. You land hard, lose 2 HP, and remain where you started.'),{result,success,action:p.action},'campaign-ruling');tick();
  };
  const mapping:Record<string,string>={crate:'supplies',ferryman:'rescue',sluice:'dig',bell:'takeBell',inscription:'inspect',exit:'leave'};
  const stepTo=(p:{x:number;y:number})=>{
    const previous={x:s.player.x,y:s.player.y};s.player.facing=p.x>s.player.x?'east':p.x<s.player.x?'west':p.y>s.player.y?'south':'north';
    s.player.x=p.x;s.player.y=p.y;s.companion.x=previous.x;s.companion.y=previous.y;s.companion.facing=s.player.facing;emit('Moved','',{...p});tick();
    if(s.player.x>=6&&!s.facts.rescued)pause('ferryman-call','“You there—please!” A hand rises beside the landing. Tamsin is trapped under a beam.','conversation');
    if(s.player.x>=14&&!s.facts.channelOpen&&!s.facts.guardianFriendly&&!s.facts.guardianDefeated)pause('keeper-challenge','The Reed Keeper turns. “The bell stays until the river has another road. Why have you come?”','conversation');
    rememberVisible(s);
  };
  const travel=()=>{
    const n=s.navigation;if(!n)return;
    if(s.interruption.pending||s.outcome||s.player.hp===0){s.navigation=null;return;}
    const target=n.target?s.entities.find(e=>e.id===n.target):undefined;
    if(n.target&&(!target||!canSee(s,target))){s.navigation=null;emit('TravelStopped','You lose sight of your destination.');return;}
    const occupied=s.entities.filter(e=>!(e.id==='bell'&&s.facts.bellTaken));
    const inReach=()=>target&&distance(target.id)<=1.8&&clearSegment(s.map,s.player,target,0,true);
    let destination={x:n.x,y:n.y};
    if(target&&!inReach()){
      const candidates=[];
      for(let dy=-1;dy<=1;dy++)for(let dx=-1;dx<=1;dx++)if(Math.abs(dx)+Math.abs(dy)===1){
        const point={x:target.x+dx,y:target.y+dy};const path=routePath(s.map,s.player,point,occupied);
        if(path.length){let cost=0,from=s.player;for(const p of path){cost+=length(from,p);from=p as typeof from;}candidates.push({point,cost});}
      }
      candidates.sort((a,b)=>a.cost-b.cost);if(!candidates.length){s.navigation=null;emit('TravelStopped','There is no clear approach to that object.');return;}
      destination=candidates[0].point;
    }
    if(!inReach()&&length(s.player,destination)>.001){
      const path=routePath(s.map,s.player,destination,occupied);
      if(!path.length){s.navigation=null;emit('TravelStopped','The route is blocked. Choose another destination.');return;}
      const p=path[0],d=length(s.player,p),fraction=Math.min(1,1/d);
      stepTo({x:Number((s.player.x+(p.x-s.player.x)*fraction).toFixed(6)),y:Number((s.player.y+(p.y-s.player.y)*fraction).toFixed(6))});
      if(s.combat){enemyTurn();s.navigation=null;emit('TravelStopped','Movement ends your turn. Choose your next action.');return;}
      if(s.interruption.pending){s.navigation=null;return;}
    }
    if(inReach()||(!target&&length(s.player,destination)<.001)){
      s.navigation=null;
      if(target){
        // Arrival and its action are one atomic, retry-safe commit. The step commits even when the action is
        // refused; a journey never survives a refusal. Every act case checks before its first mutation or emit.
        if(n.action==='talk'){s.ui.addressee=target.id;emit('ConversationReady',`You approach ${target.name}. What do you say?`);}
        else{
          try{
            if(n.action==='inspect')act('inspect',target.id);
            else if(n.action==='attack')act('attack',target.id);
            else {assert(mapping[target.id],'Talk to this character through the composer.');act(mapping[target.id],target.id);}
          }catch(error){if(!(error instanceof GameError))throw error;emit('TravelStopped',error.message);return;}
        }
      }
      emit('TravelArrived','',{target:n.target});
    }
  };
  if(!['ui','advance','navigate'].includes(c.type))s.navigation=null;
  if(c.type==='navigate'){
    assert(s.interruption.status==='running','The DM has paused the scene. You can still type, inspect, or save.');
    assert(s.player.hp>0&&!s.outcome,'You cannot move in the current state.');
    const target=c.target?s.entities.find(e=>e.id===c.target):undefined;
    if(c.target)assert(target&&canSee(s,target),'You cannot see that destination.');
    if(c.action==='attack')assert(c.target==='guardian','Only the keeper can be attacked in this slice.');
    if(c.action==='talk')assert(target&&['guardian','ferryman'].includes(target.id),'Choose a character to talk to.');
    if(target&&c.action!=='talk'){
      // Refuse up front when the destination action is already illegal, with the act's own message.
      // Proximity is deliberately not checked here; that is what the journey is for.
      const effect=c.action==='inspect'?'inspect':c.action==='attack'?'attack':mapping[target.id]??'';
      assert(effect,'Talk to this character through the composer.');
      const reason=blocked(effect);assert(!reason,reason??'');
    }
    const point=target??{x:c.x!,y:c.y!};assert(Number.isFinite(point.x)&&Number.isFinite(point.y)&&['.','='].includes(s.map[Math.round(point.y)]?.[Math.round(point.x)]),'No walkable route to that point.');
    assert(target||canSee(s,point)||s.explored?.[Math.round(point.y)]?.[Math.round(point.x)]!==undefined&&s.explored[Math.round(point.y)][Math.round(point.x)]!=='?','Explore closer before travelling there.');
    s.navigation={x:point.x,y:point.y,...(target?{target:target.id,action:c.action??'interact'}:{})};travel();
  }
  else if(c.type==='advance')travel();
  else if(c.type==='stop'){s.navigation=null;emit('TravelStopped','You stop.');}
  else if(c.type==='lantern'){assert(s.inventory.includes('lantern'),'You do not have a lantern.');s.lanternLit=s.lanternLit===false;emit('LanternChanged',s.lanternLit?'You light your lantern.':'You shutter your lantern.');}
  else if(c.type==='ui'){if(c.draft!==undefined)s.ui.draft=c.draft;if(c.addressee!==undefined){assert(['dm','ferryman','guardian','companion'].includes(c.addressee),'Invalid addressee.');s.ui.addressee=c.addressee;}}
  else if(c.type==='continue'){assert(s.interruption.pending?.type==='announcement','A conversation needs a typed reply.');resume();emit('Resumed','You take a breath and continue.');}
  else if(c.type==='cancelRuling'){assert(s.interruption.pending?.type==='ruling','No ruling is pending.');resume();emit('RulingCancelled','You reconsider. Nothing is spent.');}
  else if(c.type==='acceptRuling')acceptRuling();
  else if(c.type==='utterance'){
    const requestedAddressee=c.addressee||s.ui.addressee;
    const addressee=conversationTarget(s.interruption.pending,requestedAddressee);assert(['dm','ferryman','guardian','companion'].includes(addressee),'Invalid addressee.');
    s.ui.draft='';s.ui.addressee=requestedAddressee;emit('PlayerUtterance',c.text!,{addressee,requestedAddressee,kind:'uninterpreted'});
    const result=dm.interpret(s,c.text!,addressee);emit('IntentInterpreted','',{kind:result.kind,action:result.action||null});
    if(result.kind==='accept')acceptRuling();else if(result.kind==='cancel'){assert(s.interruption.pending?.type==='ruling','No ruling is pending.');resume();emit('RulingCancelled','Nothing is spent.');}
    else if(result.kind==='question'||result.kind==='clarification')emit('DMSpoke',result.text!);
    else if(result.kind==='speech'){emit('NPCSpoke',result.text!,{speaker:addressee});if(s.interruption.pending?.type==='conversation')resume();}
    else {
      assert(!s.interruption.pending || s.interruption.pending.type==='conversation','Acknowledge the announcement or resolve the pending ruling first.');
      if(s.interruption.pending?.type==='conversation')resume();
      assert(!s.interruption.pending,'Another interruption needs your attention before that action.');
      if(result.kind==='ruling'){assert(result.proposal?.expectedRevision===s.revision,'Stale DM proposal.',409);validateRuling(result.proposal!);const p=result.proposal!;s.interruption.pending={id:`ruling-${c.commandId}`,type:'ruling',text:p.stakes,proposal:p};s.interruption.status='awaitingPlayer';emit('RulingProposed',`${p.basis} ${p.stakes} Type “yes” to commit or “no” to reconsider.`,{...p},'campaign-ruling');}
      else act(result.action!,result.target);
    }
  }else{
    assert(s.interruption.status==='running' || c.type==='inspect','The DM has paused the scene. You can still type, inspect, or save.');
    if(c.type==='move'){
      assert(s.player.hp>0&&!s.outcome,'You cannot move in the current state.');const path=pathTo(s,c.x!,c.y!);assert(path.length,'No walkable route to that tile.');
      // Resolve one tile at a time and abandon the remaining path at a new decision boundary.
      for(const p of path){stepTo(p);
        if(s.combat){enemyTurn();break;}
        if(s.interruption.pending)break;
      }
    }else if(c.type==='inspect')act('inspect',c.target);
    else if(c.type==='attack')act('attack','guardian');
    else {const mapping:Record<string,string>={crate:'supplies',ferryman:'rescue',sluice:'dig',bell:'takeBell',inscription:'inspect',exit:'leave'};assert(c.target&&mapping[c.target],'Talk to this character through the composer.');act(mapping[c.target],c.target);}
  }
  if(s.interruption.pending||s.outcome||s.player.hp===0)s.navigation=null;
  rememberVisible(s);
  s.revision++;
  return {state:s,events};
}
