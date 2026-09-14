#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    /// <summary>Committed state and events; <see cref="job"/> is the DM job record to persist for job commands, else null.</summary>
    public sealed class Resolution { public State state; public List<GameEvent> events; [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)] public DMJob? job; public Resolution(State state,List<GameEvent> events,DMJob? job=null){this.state=state;this.events=events;this.job=job;} }
    public static partial class GameEngine
    {
        /// <param name="job">For createJob: the currently open job on this branch, if any. For applyProposal/cancelJob: the addressed job. Cloned before use.</param>
        public static Resolution Resolve(State input,Command command,IDMAdapter? dm=null,DMJob? job=null)
        {
            ValidateCommand(command);
            Require(command.campaignId==input.campaignId&&command.branchId==input.branchId,"Wrong campaign or branch.",409);
            Require(command.expectedRevision==input.revision,"This action is stale. Reload the latest state.",409);
            return new Resolver(Clone(input),command,dm??new OfflineDM(),job==null?null:Clone(job)).Run();
        }
    }
    internal sealed partial class Resolver
    {
        readonly State s; readonly Command c; readonly IDMAdapter dm; readonly DMJob? jobIn; DMJob? jobOut; readonly List<GameEvent> events=new List<GameEvent>();
        public Resolver(State state,Command command,IDMAdapter adapter,DMJob? job=null){s=state;c=command;dm=adapter;jobIn=job;}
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
        // Effect handlers live in Engine.Effects.cs: validate (pure) first, then apply. The registry there is the
        // closed vocabulary a DM proposal may name; only code can extend it.
        void Act(string action,string? target=null){
            Require(s.outcome==null,"This chapter has ended. Restore a checkpoint to explore another outcome.");Require(s.player.hp>0,"You are incapacitated. Restore a checkpoint.");
            ValidateEffect(action,target);
            if(ApplyEffect(action,target)){Tick();EnemyTurn();}
        }
        internal void ValidateRuling(Proposal? p){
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
