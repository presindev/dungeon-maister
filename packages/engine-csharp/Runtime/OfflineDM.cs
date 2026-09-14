#nullable enable
using System;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    public sealed class Interpretation
    {
        public string kind=""; public string? text,action,target; public Proposal? proposal;
        public Interpretation(string kind,string? text=null,string? action=null,string? target=null,Proposal? proposal=null){this.kind=kind;this.text=text;this.action=action;this.target=target;this.proposal=proposal;}
    }
    /// <summary>
    /// A DM adapter sees only the bounded <see cref="DMView"/> projection, never the working <see cref="State"/>:
    /// it cannot write facts, resources or dice (AGENTS.md invariants; deep-review F8). It returns an interpretation
    /// that the engine validates, rolls for and commits.
    /// </summary>
    public interface IDMAdapter { string Id {get;} bool Paid {get;} Interpretation Interpret(JObject view,string text,string addressee); }
    public sealed class OfflineDM : IDMAdapter
    {
        public string Id=>"offline-fixtures-v1"; public bool Paid=>false;
        private static bool Matches(string text,string pattern)=>Regex.IsMatch(text,pattern,RegexOptions.ECMAScript|RegexOptions.CultureInvariant);
        public static string ConversationTarget(Pending? pending,string requested="dm")
        {
            if(requested!="dm"||pending?.type!="conversation")return requested;
            return pending.id switch {"ferryman-call"=>"ferryman","rescue-callback"=>"ferryman","keeper-water"=>"guardian","keeper-challenge"=>"guardian",_=>requested};
        }
        // The only scene facts the scripted classifier consults, read from the view.
        // JSON null is a JValue, not a C# null, so indexers must be guarded by a type check rather than ?. alone.
        private static bool Fact(JObject view,string name)=>view["facts"] is JObject facts&&(bool?)facts[name]==true;
        private static string Reply(JObject view,string addressee)
        {
            bool rescued=Fact(view,"rescued"),defeated=Fact(view,"guardianDefeated"),channelOpen=Fact(view,"channelOpen");
            if(addressee=="ferryman")return rescued?"Tamsin steadies themself against the landing. “Thank you. Now give the river another path, and the keeper can let the bell go.”":"“Good. I’m still here,” Tamsin says, trying to smile. “A hand with this beam?”";
            if(addressee=="guardian"&&defeated)return "The keeper lowers their gaze. “I have yielded. Take the bell if you must.”";
            if(addressee=="guardian")return channelOpen?"The keeper watches the new current. “The village is safe. Come closer; let’s settle what happens to the bell.”":"“Then you understand what I’m guarding,” says the keeper. “The people downstream are counting on this bell.”";
            if(addressee=="companion")return rescued?"Iona nods toward Tamsin. “That was worth stopping for. I’ll remember it.”":"Iona nods. “I’m with you. Let’s see what we can do.”";
            return "Your voice carries across the shrine. No one answers just yet.";
        }
        public Interpretation Interpret(JObject view,string original,string addressee)
        {
            var t=Regex.Replace(original.ToLowerInvariant().Normalize(NormalizationForm.FormD),"[\u0300-\u036f]","");
            bool Is(string pattern)=>Matches(t,pattern);
            string? pendingType=view["interruption"] is JObject interruption&&interruption["pending"] is JObject pending?(string?)pending["type"]:null;
            bool rescued=Fact(view,"rescued");
            if(pendingType=="ruling"){
                if(Is(@"^(yes|accept|do it|go ahead|si|adelante)[.! ]*$"))return new Interpretation("accept");
                if(Is(@"^(no|cancel|never mind|cancelar)[.! ]*$"))return new Interpretation("cancel");
            }
            if(Is(@"\?|^(could|can|would|what|why|how|is |are |do you|if |suppose|imagine|podria|puedo|que |como )")){
                string subject=Is("dig|excav|cav")?"The sluice is packed with soft silt. With the spade, opening it will lower the water and draw the keeper’s attention.":Is("rope|swing|cuerda")?"The bell frame supports a rope. With one in hand, you could swing past the keeper. There is a risk of a hard landing; I would state it before you commit.":Is("rescu|save|ferryman|tamsin")?"Tamsin is pinned by a beam. You could lift it nearby or use a rope. Saving them changes who can help you at the shrine.":"You can investigate the landing, talk to the keeper, help Tamsin, alter the water, or leave. The bell, rope frame, silt and supplies are real objects in this room.";
                return new Interpretation("question",subject);
            }
            string spoken=Regex.Replace(Regex.Replace(Regex.Replace(t,@"^(?:i say|say|digo)\s+",""),"^[\"“']|[\"”']$",""),@"[.!]+$","").Trim();
            if(Matches(spoken,@"^(?:i hear you|indeed|okay|ok|understood|thank you|thanks|i understand|i'm listening|te escucho|entiendo)$"))return new Interpretation("speech",Reply(view,addressee));
            if(Is(@"\b(don't|do not|won't|not going|no quiero)\b"))return new Interpretation("speech","Understood. You have not taken that action.");
            if(Is(@"\b(and then|then i|after that|y luego)\b"))return new Interpretation("clarification","Let’s resolve the first step before committing to what follows. Describe that step on its own; new information may change your next move.");
            if(Is(@"^(i (say|tell|ask)|say |tell |digo|le digo)")&&!Is("peace|help|protect|village|flood|save|rescue|paz|ayud|pueblo"))return new Interpretation("speech",Reply(view,addressee));
            Interpretation Ruling(string action,string target,string basis,string stakes)=>new Interpretation("ruling",proposal:new Proposal{campaignId=(string?)view["campaignId"]??"",branchId=(string?)view["branchId"]??"",expectedRevision=(long?)view["revision"]??0,intent=original,action=action,target=target,basis=basis,stakes=stakes,dc=10});
            if(Is(@"\b(offer|bribe|gold|ofrezco|oro)\b"))return new Interpretation("speech","The keeper does not take your offer. “I am holding back a river. What would I do with coins?” No possessions change hands.");
            if(Is(@"\b(scream\w*|shout\w*|yell\w*|howl\w*|grit\w*|noise|distract|diver\w*)\b"))return Ruling("divert","guardian","Sound carries across this stone chamber. The keeper can hear you.","On 10 or more (d20 + 2), the keeper investigates the landing, leaving the bell accessible. Otherwise the alarm rises and the keeper closes in. No damage on this attempt.");
            if(Is(@"\b(dig\w*|excavat\w*|cav\w*|sluice|drain|silt)\b"))return new Interpretation("action",action:"dig",target:"sluice");
            if(Is(@"\b(swing|lasso|tie|rope|cuerda)\b")&&Is("bell|frame|past|behind|across|keeper|campana"))return Ruling("swing","bell","The existing bell frame is sturdy, and a rope can be secured from nearby.","On 10 or more (d20 + 2), you land at the bell beyond the keeper. Otherwise you lose 2 HP and remain here. The rope stays in your inventory.");
            if(Is(@"\b(rescue|free|save|lift|pull|lever|beam|rescat\w*|salv\w*)\b")&&Is("ferryman|tamsin|beam|them|her|barquer"))return new Interpretation("action",action:"rescue",target:"ferryman");
            if(Is(@"\b(attack|strike|hit|stab|fight|atac\w*|golpe\w*)\b"))return new Interpretation("action",action:"attack",target:"guardian");
            if(Is(@"\b(take|steal|grab|lift|pick up|roba\w*|tom\w*|cog\w*)\b"))return Is("bell|campana")?new Interpretation("action",action:"takeBell",target:"bell"):new Interpretation("action",action:"supplies",target:"crate");
            if(Is(@"\b(leave|retreat|flee|head home|salir|huir|volver)\b"))return new Interpretation("action",action:"leave",target:"exit");
            if(Is(@"\b(read|inspect|examine|look|leer|mir\w*)\b"))return new Interpretation("action",action:"inspect",target:Is("stone|inscription|words")?"inscription":addressee=="dm"?"bell":addressee);
            if(addressee=="guardian"&&Is("peace|help|protect|village|flood|save|rescue|paz|ayud|pueblo|water|river"))return new Interpretation("action",action:"negotiate",target:"guardian");
            if(addressee=="ferryman")return new Interpretation("speech",rescued?"Tamsin touches the rope burn on their wrist. “I remember who stopped for me. The keeper will listen if you talk about the village, not the treasure.”":"“A hand with this beam?” Tamsin tries to smile. “My leg and I are beginning to disagree about our future.”");
            if(addressee=="companion")return new Interpretation("speech",rescued?"Iona nods toward Tamsin. “That was worth stopping for. I’ll remember it.”":"“The keeper has a reason to stay,” Iona says. “And Tamsin has a reason to leave. We could start by listening.”");
            if(addressee=="guardian")return new Interpretation("speech",Reply(view,addressee));
            return new Interpretation("clarification","Your idea is saved, but the offline DM cannot reliably adjudicate this wording yet. Describe the intended physical change and the objects involved. This prototype supports lifting, sound diversions, rope stunts, drainage and a negotiated settlement; broader interpretation needs the future model adapter. Nothing has been spent.");
        }
    }
}
