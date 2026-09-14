#nullable enable
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace DungeonMaister.Engine
{
    public static partial class Contracts
    {
        public static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        public static bool OneOf(string? value,params string[] allowed)=>value!=null&&allowed.Contains(value);
        public static void Identity(string? value,string label)=>Require(value!=null&&Regex.IsMatch(value,@"\A[a-zA-Z0-9_-]{1,100}\z"),$"Invalid {label}.");
        public static void ValidateCommand(Command c)
        {
            Require(c!=null,"Command required.");
            Identity(c!.campaignId,"campaignId");Identity(c.branchId,"branchId");Identity(c.commandId,"commandId");
            Require(c.expectedRevision>=0&&c.expectedRevision<=9007199254740991,"Invalid revision.");
            Require(OneOf(c.type,"move","inspect","interact","attack","utterance","continue","ui","acceptRuling","cancelRuling","navigate","advance","stop","lantern","createJob","applyProposal","cancelJob"),"Unsupported command.");
            if(OneOf(c.type,"createJob","applyProposal","cancelJob"))ValidateJobCommand(c);
            else Require(c.jobId==null&&c.kind==null&&c.result==null&&c.provenance==null&&c.reason==null,"Job fields are only valid on job commands.");
            if(c.target!=null)Text(c.target,80,"target");
            if(c.type=="utterance")Require(Text(c.text,2000,"utterance").Trim().Length>0,"Write something first.");
            if(c.type=="navigate"){
                Require(c.target!=null||(c.x.HasValue&&c.y.HasValue&&Finite(c.x.Value)&&Finite(c.y.Value)),"Choose a destination.");
                if(c.action!=null)Require(OneOf(c.action,"interact","inspect","talk","attack"),"Invalid approach action.");
            }
            if(c.type=="move")Require(c.x.HasValue&&c.y.HasValue&&Finite(c.x.Value)&&Finite(c.y.Value)&&Math.Floor(c.x.Value)==c.x&&Math.Floor(c.y.Value)==c.y,"A grid destination is required.");
            if(c.draft!=null)Text(c.draft,2000,"draft");if(c.addressee!=null)Text(c.addressee,80,"addressee");
        }
        public static void ValidateState(State s)
        {
            Require(s!=null&&s.version==Version&&s.rulepack==Rulepack,"Unsupported state version.");
            Identity(s!.campaignId,"campaignId");Identity(s.branchId,"branchId");Identity(s.worldId,"worldId");Identity(s.partyId,"partyId");Identity(s.adventureId,"adventureId");
            Text(s.title,200,"title");Text(s.premise,500,"premise");Text(s.tone,60,"tone");
            Require(s.revision>=0&&s.revision<=9007199254740991&&s.clock>=0&&s.clock<=9007199254740991&&s.guardianHp>=0&&s.guardianHp<=12&&s.variant>=0&&s.variant<=2,"Invalid mechanics counters.");
            Require(OneOf(s.pack,"marsh-v1","ember-v1"),"Unsupported art pack.");
            Require(s.map!=null&&s.map.Count==15&&s.map.All(r=>r!=null&&Regex.IsMatch(r,@"\A[#.~=]{23}\z")),"Invalid map.");
            void CheckActor(Actor a,string id,int maxHp){
                Require(a!=null&&a.id==id&&a.maxHp==maxHp&&a.hp>=0&&a.hp<=maxHp,"Invalid actor resources.");
                Require(Finite(a!.x)&&Finite(a.y)&&OneOf(Geometry.TileAt(s.map!,a.Point).ToString(),".","="),"Invalid actor position.");
                Text(a.name,60,"actor name");Require(OneOf(a.facing,"north","east","south","west"),"Invalid facing.");
                var p=a.appearance;Require(p!=null&&OneOf(p.body,"warm","deep")&&OneOf(p.hair,"short","long")&&OneOf(p.outfit,"ranger","scholar","keeper")&&OneOf(p.weapon,"sword","staff","none"),"Invalid appearance.");
            }
            CheckActor(s.player,"hero",16);CheckActor(s.companion,"companion",12);
            var ids=new[]{"ferryman","guardian","bell","sluice","crate","inscription","exit"};
            Require(s.entities!=null&&s.entities.Count==7&&s.entities.Select(e=>e?.id).Distinct().Count()==7,"Invalid entities.");
            foreach(var e in s.entities!){Require(e!=null&&ids.Contains(e.id)&&Finite(e.x)&&Finite(e.y)&&Math.Floor(e.x)==e.x&&Math.Floor(e.y)==e.y&&OneOf(Geometry.TileAt(s.map!,e.Point).ToString(),".","="),"Invalid scene entity.");Text(e!.name,100,"entity name");Text(e.description,1000,"entity description");Require(OneOf(e.kind,"npc","guardian","bell","sluice","crate","inscription","exit"),"Unknown entity kind.");}
            if(s.explored!=null)Require(s.explored.Count==15&&s.explored.All(r=>r!=null&&Regex.IsMatch(r,@"\A[#.~=?]{23}\z")),"Invalid explored terrain.");
            if(s.navigation!=null){var n=s.navigation;Require(Finite(n.x)&&Finite(n.y)&&n.x>=0&&n.x<23&&n.y>=0&&n.y<15&&(string.IsNullOrEmpty(n.target)||ids.Contains(n.target))&&(string.IsNullOrEmpty(n.action)||OneOf(n.action,"interact","inspect","talk","attack")),"Invalid journey.");}
            Require(s.facts!=null,"Invalid campaign facts.");Require(s.facts!.trust>=0&&s.facts.trust<=1&&s.facts.alarm>=0&&s.facts.alarm<=9007199254740991,"Invalid relationship/alarm.");
            Require(s.inventory!=null&&s.inventory.Count<=4&&s.inventory.Distinct().Count()==s.inventory.Count&&s.inventory.All(i=>OneOf(i,"rope","spade","lantern","tide bell")),"Invalid inventory.");
            Require(s.facts.bellTaken==s.inventory!.Contains("tide bell")&&s.facts.guardianDefeated==(s.guardianHp==0),"Inconsistent campaign consequences.");
            Require(s.ui!=null&&OneOf(s.ui.addressee,"dm","ferryman","guardian","companion"),"Invalid conversation addressee.");Text(s.ui!.draft,2000,"draft");
            var it=s.interruption;Require(it!=null&&OneOf(it.status,"running","pauseRequested","announcing","awaitingPlayer","resuming")&&it.queue!=null&&it.delivered!=null,"Invalid interruption.");
            Require(it!.queue!.Count<=20&&it.delivered!.All(id=>id!=null&&id.Length<=150),"Invalid trigger history.");
            foreach(var p in it.queue.Concat(it.pending==null?Array.Empty<Pending>():new[]{it.pending})){
                Require(p!=null&&OneOf(p.type,"announcement","conversation","ruling"),"Invalid pending decision.");Text(p!.id,150,"decision ID");Text(p.text,3000,"decision text");
                if(p.type=="ruling")Require(p.proposal!=null&&OneOf(p.proposal.action,"swing","divert")&&p.proposal.dc==10&&p.proposal.campaignId==s.campaignId&&p.proposal.branchId==s.branchId,"Invalid pending ruling.");
            }
            Require((it.status=="running")== (it.pending==null),"Inconsistent pause state.");
            Require(s.precedents!=null&&s.log!=null&&s.log.Count<=100000,"Invalid event history.");
            foreach(var e in s.log!){Require(e!=null&&e.id!=null&&e.type!=null&&OneOf(e.authority,"platform","campaign-ruling")&&e.cause!=null&&e.data!=null,"Invalid event.");Text(e!.text,6000,"event text");}
        }
    }
}
