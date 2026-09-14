#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    internal sealed partial class Resolver
    {
        void Travel(){
            var n=s.navigation;if(n==null)return;
            if(s.interruption.pending!=null||s.outcome!=null||s.player.hp==0){s.navigation=null;return;}
            var target=string.IsNullOrEmpty(n.target)?null:s.entities.Find(e=>e.id==n.target);
            if(!string.IsNullOrEmpty(n.target)&&(target==null||!Visibility.CanSee(s,target.Point))){s.navigation=null;Emit("TravelStopped","You lose sight of your destination.");return;}
            var occupied=s.entities.Where(e=>!(e.id=="bell"&&s.facts.bellTaken)).Select(e=>e.Point).ToArray();
            bool InReach()=>target!=null&&Distance(target.id)<=1.8&&Geometry.ClearSegment(s.map,s.player.Point,target.Point,0,true);
            Point destination=n.Point;
            if(target!=null&&!InReach()){
                var candidates=new List<(Point point,double cost)>();
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)if(Math.Abs(dx)+Math.Abs(dy)==1){
                    var point=new Point(target.x+dx,target.y+dy);var path=Geometry.RoutePath(s.map,s.player.Point,point,occupied);
                    if(path.Count>0){double cost=0;var from=s.player.Point;foreach(var p in path){cost+=Geometry.Distance(from,p);from=p;}candidates.Add((point,cost));}
                }
                if(candidates.Count==0){s.navigation=null;Emit("TravelStopped","There is no clear approach to that object.");return;}
                destination=candidates.OrderBy(candidate=>candidate.cost).First().point;
            }
            if(!InReach()&&Geometry.Distance(s.player.Point,destination)>.001){
                var path=Geometry.RoutePath(s.map,s.player.Point,destination,occupied);
                if(path.Count==0){s.navigation=null;Emit("TravelStopped","The route is blocked. Choose another destination.");return;}
                var p=path[0];double d=Geometry.Distance(s.player.Point,p),fraction=Math.Min(1,1/d);
                // toFixed(6) quantization is part of the recorded legacy trajectory.
                double Fixed(double v)=>Math.Round(v,6,MidpointRounding.AwayFromZero);
                StepTo(new Point(Fixed(s.player.x+(p.X-s.player.x)*fraction),Fixed(s.player.y+(p.Y-s.player.y)*fraction)));
                if(s.combat){EnemyTurn();s.navigation=null;Emit("TravelStopped","Movement ends your turn. Choose your next action.");return;}
                if(s.interruption.pending!=null){s.navigation=null;return;}
            }
            if(InReach()||(target==null&&Geometry.Distance(s.player.Point,destination)<.001)){
                s.navigation=null;
                if(target!=null){
                    if(n.action=="talk"){s.ui.addressee=target.id;Emit("ConversationReady",$"You approach {target.name}. What do you say?");}
                    else{
                        // The arrival step commits even when the action is refused; a journey never survives a refusal.
                        // Every Act case performs all its checks before its first mutation or Emit, so a caught
                        // GameError leaves the state exactly as after the step.
                        try{
                            if(n.action=="inspect")Act("inspect",target.id);
                            else if(n.action=="attack")Act("attack",target.id);
                            else {Require(Mapping.ContainsKey(target.id),"Talk to this character through the composer.");Act(Mapping[target.id],target.id);}
                        }catch(GameError e){Emit("TravelStopped",e.Message);return;}
                    }
                }
                Emit("TravelArrived","",n.target==null?null:new {target=n.target});
            }
        }
        public Resolution Run(){
            if(!OneOf(c.type,"ui","advance","navigate"))s.navigation=null;
            switch(c.type){
                case "navigate":{
                    Require(s.interruption.status=="running","The DM has paused the scene. You can still type, inspect, or save.");Require(s.player.hp>0&&s.outcome==null,"You cannot move in the current state.");
                    var target=string.IsNullOrEmpty(c.target)?null:s.entities.Find(e=>e.id==c.target);
                    if(!string.IsNullOrEmpty(c.target))Require(target!=null&&Visibility.CanSee(s,target.Point),"You cannot see that destination.");
                    if(c.action=="attack")Require(c.target=="guardian","Only the keeper can be attacked in this slice.");
                    if(c.action=="talk")Require(target!=null&&OneOf(target.id,"guardian","ferryman"),"Choose a character to talk to.");
                    if(target!=null&&c.action!="talk"){
                        // Refuse up front when the destination action is already illegal, with the act's own message.
                        // Proximity is deliberately not checked here; that is what the journey is for.
                        string effect=c.action=="inspect"?"inspect":c.action=="attack"?"attack":Mapping.TryGetValue(target.id,out var mapped)?mapped:"";
                        Require(effect!="","Talk to this character through the composer.");
                        var blocked=Blocked(effect);Require(blocked==null,blocked!);
                    }
                    var point=target?.Point??new Point(c.x??double.NaN,c.y??double.NaN);
                    Require(Finite(point.X)&&Finite(point.Y)&&OneOf(Geometry.TileAt(s.map,point).ToString(),".","="),"No walkable route to that point.");
                    Require(target!=null||Visibility.CanSee(s,point)||(s.explored!=null&&Geometry.TileAt(s.explored,point)!='\0'&&Geometry.TileAt(s.explored,point)!='?'),"Explore closer before travelling there.");
                    s.navigation=new Navigation{x=point.X,y=point.Y,target=target?.id,action=target==null?null:c.action??"interact"};Travel();break;}
                case "advance":Travel();break;
                case "stop":s.navigation=null;Emit("TravelStopped","You stop.");break;
                case "lantern":Require(s.inventory.Contains("lantern"),"You do not have a lantern.");s.lanternLit=s.lanternLit==false;Emit("LanternChanged",s.lanternLit==true?"You light your lantern.":"You shutter your lantern.");break;
                case "ui":if(c.draft!=null)s.ui.draft=c.draft;if(c.addressee!=null){Require(OneOf(c.addressee,"dm","ferryman","guardian","companion"),"Invalid addressee.");s.ui.addressee=c.addressee;}break;
                case "continue":Require(s.interruption.pending?.type=="announcement","A conversation needs a typed reply.");Resume();Emit("Resumed","You take a breath and continue.");break;
                case "cancelRuling":Require(s.interruption.pending?.type=="ruling","No ruling is pending.");Resume();Emit("RulingCancelled","You reconsider. Nothing is spent.");break;
                case "acceptRuling":AcceptRuling();break;
                // Contracts exist (Contracts.Jobs.cs); persistence and resolution arrive with the job store step.
                case "createJob":case "applyProposal":case "cancelJob":Require(false,"Asynchronous DM jobs are not enabled in this build yet.");break;
                case "utterance":{
                    var requestedAddressee=string.IsNullOrEmpty(c.addressee)?s.ui.addressee:c.addressee!;
                    var addressee=OfflineDM.ConversationTarget(s.interruption.pending,requestedAddressee);Require(OneOf(addressee,"dm","ferryman","guardian","companion"),"Invalid addressee.");
                    s.ui.draft="";s.ui.addressee=requestedAddressee;Emit("PlayerUtterance",c.text!,new {addressee,requestedAddressee,kind="uninterpreted"});
                    // The adapter sees the bounded DM view of the working state, never the state itself (F8).
                    var result=dm.Interpret(DMView.Build(s),c.text!,addressee);Emit("IntentInterpreted","",new {result.kind,action=string.IsNullOrEmpty(result.action)?null:result.action});
                    if(result.kind=="accept")AcceptRuling();
                    else if(result.kind=="cancel"){Require(s.interruption.pending?.type=="ruling","No ruling is pending.");Resume();Emit("RulingCancelled","Nothing is spent.");}
                    else if(OneOf(result.kind,"question","clarification"))Emit("DMSpoke",result.text!);
                    else if(result.kind=="speech"){Emit("NPCSpoke",result.text!,new {speaker=addressee});if(s.interruption.pending?.type=="conversation")Resume();}
                    else {
                        Require(s.interruption.pending==null||s.interruption.pending.type=="conversation","Acknowledge the announcement or resolve the pending ruling first.");if(s.interruption.pending?.type=="conversation")Resume();Require(s.interruption.pending==null,"Another interruption needs your attention before that action.");
                        if(result.kind=="ruling"){
                            Require(result.proposal?.expectedRevision==s.revision,"Stale DM proposal.",409);ValidateRuling(result.proposal);var p=result.proposal!;s.interruption.pending=new Pending{id=$"ruling-{c.commandId}",type="ruling",text=p.stakes,proposal=p};s.interruption.status="awaitingPlayer";Emit("RulingProposed",$"{p.basis} {p.stakes} Type “yes” to commit or “no” to reconsider.",p,"campaign-ruling");
                        }else Act(result.action!,result.target);
                    }break;}
                default:
                    Require(s.interruption.status=="running"||c.type=="inspect","The DM has paused the scene. You can still type, inspect, or save.");
                    if(c.type=="move"){
                        Require(s.player.hp>0&&s.outcome==null,"You cannot move in the current state.");var path=World.PathTo(s,c.x!.Value,c.y!.Value);Require(path.Count>0,"No walkable route to that tile.");
                        foreach(var p in path){StepTo(p);if(s.combat){EnemyTurn();break;}if(s.interruption.pending!=null)break;}
                    }else if(c.type=="inspect")Act("inspect",c.target);
                    else if(c.type=="attack")Act("attack","guardian");
                    else {Require(c.target!=null&&Mapping.ContainsKey(c.target),"Talk to this character through the composer.");Act(Mapping[c.target!],c.target);}break;
            }
            if(s.interruption.pending!=null||s.outcome!=null||s.player.hp==0)s.navigation=null;
            Visibility.RememberVisible(s);s.revision++;return new Resolution(s,events);
        }
    }
}
