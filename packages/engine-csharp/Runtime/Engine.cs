#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    public sealed class Resolution { public State state; public List<GameEvent> events; public Resolution(State state,List<GameEvent> events){this.state=state;this.events=events;} }
    public static class GameEngine
    {
        public static Resolution Resolve(State input,Command command,IDMAdapter? dm=null)
        {
            ValidateCommand(command);
            Require(command.campaignId==input.campaignId&&command.branchId==input.branchId,"Wrong campaign or branch.",409);
            Require(command.expectedRevision==input.revision,"This action is stale. Reload the latest state.",409);
            return new Resolver(Clone(input),command,dm??new OfflineDM()).Run();
        }
    }
    internal sealed partial class Resolver
    {
        readonly State s; readonly Command c; readonly IDMAdapter dm; readonly List<GameEvent> events=new List<GameEvent>();
        public Resolver(State state,Command command,IDMAdapter adapter){s=state;c=command;dm=adapter;}
        GameEvent Emit(string type,string text,object? data=null,string authority="platform"){
            var e=new GameEvent{id=$"{s.branchId}:{s.revision+1}:{events.Count}",type=type,text=text,data=data==null?new JObject():(JObject)SaveJson.ToToken(data),cause=c.commandId,authority=authority};events.Add(e);s.log.Add(e);return e;
        }
        // Non-proximity legality of an effect, mirrored exactly from Act's Require calls (keep both in sync;
        // the wedge regression in tests/migration/CSharp guards the shared messages). Used to refuse a
        // navigate up front and to describe why an arrival action was refused.
        string? Blocked(string action){
            switch(action){
                case "supplies":return s.inventory.Contains("spade")?"The crate is empty; you already have its supplies.":null;
                case "rescue":return s.facts.rescued?"Tamsin is already free.":null;
                case "dig":return !s.inventory.Contains("spade")?"You need a spade for this packed silt. There is one in the supply crate.":s.facts.channelOpen?"The channel is already open.":null;
                case "negotiate":return s.facts.guardianDefeated?"The keeper is no longer standing here to negotiate.":null;
                case "takeBell":return s.facts.bellTaken?"You already carry the bell.":!(s.facts.guardianFriendly||s.facts.guardianDefeated||s.facts.diverted)?"The keeper blocks your reach. Their attention, agreement, or ability to stop you must change first.":null;
                case "attack":return s.facts.guardianDefeated?"The keeper has already yielded.":s.facts.guardianFriendly?"The keeper has accepted peace. Betrayal adjudication is outside this offline slice.":null;
                default:return null; // inspect, leave: proximity/visibility only
            }
        }
        Entity Entity(string? target){var e=s.entities.Find(e=>e.id==target);Require(e!=null,"That object is not present.");return e!;}
        double Distance(string? target){var e=Entity(target);return Math.Abs(s.player.x-e.x)+Math.Abs(s.player.y-e.y);}
        void Nearby(string target,double reach=2){Require(Distance(target)<=reach,"Move closer first. No time or resources spent.");Require(Geometry.ClearSegment(s.map,s.player.Point,Entity(target).Point,0,true),"An obstacle blocks your reach.");}
        int Roll(int sides){int n=DeterministicRandom.Roll(ref s.rng,sides);Emit("DiceRolled",$"d{sides}: {n}",new {sides,result=n,rng=s.rng},"campaign-ruling");return n;}
        void Pause(string id,string text,string type="announcement"){
            var it=s.interruption;if(it.delivered.Contains(id)||it.pending?.id==id||it.queue.Any(p=>p.id==id))return;
            var p=new Pending{id=id,type=type,text=text};
            if(it.pending!=null)it.queue.Add(p);else {it.pending=p;it.status=type=="conversation"?"awaitingPlayer":"announcing";}
            Emit("DMInterrupted",text,new {trigger=id,type});
        }
        void Resume(){var it=s.interruption;if(it.pending!=null)it.delivered.Add(it.pending.id);it.pending=it.queue.FirstOrDefault();if(it.queue.Count>0)it.queue.RemoveAt(0);it.status=it.pending==null?"running":it.pending.type=="announcement"?"announcing":"awaitingPlayer";}
        void Tick(){s.clock++;if(s.clock>=12&&!s.facts.channelOpen&&s.outcome==null)Pause("rising-water","A cold current curls around your boots. Iona points at the silted sluice. “That water has somewhere else it could go.”");}
        void EnemyTurn(){
            if(!s.combat||s.facts.guardianDefeated||s.facts.guardianFriendly)return;
            var g=Entity("guardian");
            if(Distance("guardian")>2){int dx=Math.Sign(s.player.x-g.x),dy=Math.Sign(s.player.y-g.y);foreach(var p in new[]{new Point(g.x+dx,g.y),new Point(g.x,g.y+dy)})if(World.Walkable(s,p.X,p.Y)&&(p.X!=g.x||p.Y!=g.y)){g.x=p.X;g.y=p.Y;break;}Emit("EnemyMoved","The keeper advances.",new {g.x,g.y});return;}
            int hit=Roll(20)+2;if(hit>=11){int damage=Roll(4);s.player.hp=Math.Max(0,s.player.hp-damage);Emit("DamageApplied",$"The keeper strikes for {damage}.",new {target="hero",damage},"campaign-ruling");}else Emit("AttackMissed","The keeper’s blade passes wide.",authority:"campaign-ruling");
            if(s.player.hp==0){s.combat=false;Pause("incapacitated","You fall, unable to continue. This experimental slice stops at incapacitation; it does not declare you dead. Restore a checkpoint to explore another timeline.");}
        }
        void Act(string action,string? target=null){
            Require(s.outcome==null,"This chapter has ended. Restore a checkpoint to explore another outcome.");Require(s.player.hp>0,"You are incapacitated. Restore a checkpoint.");
            switch(action){
                case "inspect":{
                    var e=s.entities.Find(e=>e.id==target);Require(e!=null&&Visibility.CanSee(s,e.Point),"You cannot see that object.");Emit("Inspected",e!.description,new {target});
                    if(target=="inscription"&&Distance(target)<=2){Nearby(target);s.facts.clue=true;Emit("ClueDiscovered","The inscription reads: “Let the river have a road, and the bell may rest.”",new {fact="clue"});}return;}
                case "supplies":Nearby("crate");Require(!s.inventory.Contains("spade"),"The crate is empty; you already have its supplies.");s.inventory.AddRange(new[]{"rope","spade","lantern"});Emit("ItemsTransferred","You take a rope, a spade and an oil lantern.",new {from="crate",to="hero",items=new[]{"rope","spade","lantern"}});break;
                case "rescue":Nearby("ferryman",s.inventory.Contains("rope")?4:2);Require(!s.facts.rescued,"Tamsin is already free.");s.facts.rescued=true;s.facts.trust=1;Emit("FerrymanRescued","You lever the beam clear. Tamsin crawls onto dry stone. Iona kneels to help; she saw you stop for a stranger.",new {trust=1},"campaign-ruling");Pause("rescue-callback","“There’s a channel under the shrine,” Tamsin says. “Give the river another path and the keeper can let the bell go.”","conversation");break;
                case "dig":Nearby("sluice");Require(s.inventory.Contains("spade"),"You need a spade for this packed silt. There is one in the supply crate.");Require(!s.facts.channelOpen,"The channel is already open.");s.facts.channelOpen=true;Emit("ChannelOpened","Your spade breaks through the silt. Water pours into the old channel; the shrine floor begins to drain.",authority:"campaign-ruling");Pause("keeper-water","The keeper lowers their blade. “You changed the river’s course. Perhaps we can change ours.”","conversation");break;
                case "negotiate":Nearby("guardian",6);Require(!s.facts.guardianDefeated,"The keeper is no longer standing here to negotiate.");if(s.facts.channelOpen||s.facts.rescued||s.facts.clue){s.facts.guardianFriendly=true;s.combat=false;Emit("AgreementReached",s.facts.channelOpen?"The keeper agrees to release the bell: the open channel now protects the village.":"The keeper agrees to stand aside, trusting your help for the village. The river still needs another path before you take the bell.",new {basis=s.facts.channelOpen?"channel":s.facts.rescued?"rescue":"inscription"},"campaign-ruling");}else{Emit("NPCSpoke","“Show me that the village matters to you,” says the keeper. “Help the ferryman, read what the shrine asks, or give the river another path.”");return;}break;
                case "takeBell":Nearby("bell");Require(!s.facts.bellTaken,"You already carry the bell.");Require(s.facts.guardianFriendly||s.facts.guardianDefeated||s.facts.diverted,"The keeper blocks your reach. Their attention, agreement, or ability to stop you must change first.");s.facts.bellTaken=true;s.inventory.Add("tide bell");Emit("BellTaken",s.facts.channelOpen?"You lift the silent bell. The channel carries the river safely onward.":"You lift the bell. The river surges toward the village; taking it has a cost that remains yours to address.",authority:"campaign-ruling");if(!s.facts.channelOpen)Pause("bell-consequence","The keeper points downstream. “You have the bell. Who has the river?” The sluice can still be opened.");break;
                case "attack":Nearby("guardian");Require(!s.facts.guardianDefeated,"The keeper has already yielded.");Require(!s.facts.guardianFriendly,"The keeper has accepted peace. Betrayal adjudication is outside this offline slice.");s.combat=true;Emit("TurnStarted","You commit to a strike. The keeper will respond after it.",authority:"campaign-ruling");if(Roll(20)+3>=11){int damage=Roll(6)+1;s.guardianHp=Math.Max(0,s.guardianHp-damage);Emit("DamageApplied",$"Your strike deals {damage}.",new {target="guardian",damage},"campaign-ruling");if(s.guardianHp==0){s.facts.guardianDefeated=true;s.combat=false;Emit("GuardianYielded","The keeper drops to one knee and yields. The bell is within reach.",authority:"campaign-ruling");}}else Emit("AttackMissed","Your strike glances from the keeper’s armor.",authority:"campaign-ruling");break;
                case "leave":Nearby("exit");s.outcome=s.facts.bellTaken?(s.facts.channelOpen?"A bell won, a village spared":"A bell won, a village endangered"):s.facts.channelOpen?"The river has a road":s.facts.rescued?"A life brought home":"The shrine left behind";s.combat=false;Emit("AdventureEnded",$"{s.outcome}. {(s.facts.rescued?"Tamsin comes with you and remembers the rescue.":"Tamsin’s fate remains unresolved.")} {(s.facts.trust!=0?"Iona carries a new trust in you.":"Iona walks quietly beside you.")} The world keeps these facts.",new {s.outcome},"campaign-ruling");break;
                default:Require(false,"Unsupported effect. No consequences applied.");break;
            }Tick();EnemyTurn();
        }
        void ValidateRuling(Proposal? p){
            Require(p!=null&&p.campaignId==s.campaignId&&p.branchId==s.branchId,"Ruling belongs to another timeline.");Require(OneOf(p!.action,"divert","swing")&&p.dc==10,"Unsupported ruling parameters.");Require(p.target==(p.action=="swing"?"bell":"guardian"),"Invalid ruling target.");Require(!s.facts.guardianDefeated&&!s.facts.guardianFriendly,"The keeper no longer needs to be bypassed.");Require(!s.combat,"Resolve or retreat from this exchange before attempting a stunt.");if(p.action=="swing"){Nearby("bell",4);Require(s.inventory.Contains("rope"),"You need the rope from the supply crate.");}
        }
        void AcceptRuling(){
            var p=s.interruption.pending?.proposal;Require(p!=null,"There is no ruling to resolve.");ValidateRuling(p);Require(s.player.hp>0&&s.outcome==null,"This action is unavailable.");s.precedents.Add(p!);Emit("RulingAccepted",p!.stakes,p,"campaign-ruling");Resume();int result=Roll(20)+2;bool success=result>=p.dc;
            if(p.action=="divert"){var g=Entity("guardian");if(success){s.facts.diverted=true;g.x=13;g.y=10;}else{s.facts.alarm++;g.x=15;g.y=7;}}
            if(p.action=="swing"){if(success){s.player.x=19;s.player.y=8;s.facts.diverted=true;}else s.player.hp=Math.Max(0,s.player.hp-2);}
            Emit("RulingResolved",success?(p.action=="divert"?"Your sound draws the keeper toward the landing. The bell is unguarded.":"You swing onto the far side of the bell frame. The keeper is behind you."):(p.action=="divert"?"The keeper recognizes the diversion and draws closer. The alarm rises.":"The rope slips. You land hard, lose 2 HP, and remain where you started."),new {result,success,p.action},"campaign-ruling");Tick();
        }
        static readonly Dictionary<string,string> Mapping=new Dictionary<string,string>{{"crate","supplies"},{"ferryman","rescue"},{"sluice","dig"},{"bell","takeBell"},{"inscription","inspect"},{"exit","leave"}};
        void StepTo(Point p){
            var previous=s.player.Point;s.player.facing=p.X>s.player.x?"east":p.X<s.player.x?"west":p.Y>s.player.y?"south":"north";s.player.x=p.X;s.player.y=p.Y;s.companion.x=previous.X;s.companion.y=previous.Y;s.companion.facing=s.player.facing;Emit("Moved","",new {x=p.X,y=p.Y});Tick();
            if(s.player.x>=6&&!s.facts.rescued)Pause("ferryman-call","“You there—please!” A hand rises beside the landing. Tamsin is trapped under a beam.","conversation");
            if(s.player.x>=14&&!s.facts.channelOpen&&!s.facts.guardianFriendly&&!s.facts.guardianDefeated)Pause("keeper-challenge","The Reed Keeper turns. “The bell stays until the river has another road. Why have you come?”","conversation");Visibility.RememberVisible(s);
        }
    }
}
