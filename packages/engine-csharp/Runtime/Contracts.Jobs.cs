#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    // Asynchronous DM job contracts (docs/design/proposals-claude-01.md §2 and §4). Step 3 of the implementation
    // order: types and validation only. Jobs are not yet persisted or resolved; Resolver refuses the job commands.
    //
    // A DMResult is the only shape an adapter may return. It has no field for a roll result, HP, position, fact or
    // item: the model can express a world change only by naming a registered EffectId, and the engine validates,
    // rolls and commits. Unknown keys are rejected at the JSON level so nothing can be smuggled past the typed class.
    [Serializable] public sealed class RequiredCheck
    {
        public string ability="none"; // placeholder ability names; semantics wait for the interview (K3)
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? skill;
        public int dc=Contracts.DcMin;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? advantage;
    }
    [Serializable] public sealed class EffectParams { [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? stunt; }
    [Serializable] public sealed class DMResult
    {
        public string kind="";
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? effect,target,basis,stakes,speaker,text;
        [JsonProperty("params",NullValueHandling=NullValueHandling.Ignore)] public EffectParams? parameters;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public RequiredCheck? requiresCheck;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public List<string>? eventIds;
    }
    /// <summary>Who answered and how; never the prompt, the raw completion, keys or headers.</summary>
    [Serializable] public sealed class DMProvenance
    {
        public string adapterId="";
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? modelId,providerRequestId;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public long? latencyMs,tokens;
    }
    [Serializable] public sealed class DMJobInput
    {
        public string viewVersion=DMView.Version,viewHash=""; public int viewBytes;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? utterance,addressee,pendingId,repairHint;
    }
    /// <summary>Stored beside the head as j/{campaign}/{branch}/{jobId}; not part of State, so state hashes are unaffected.</summary>
    [Serializable] public sealed class DMJob
    {
        public string jobId="",campaignId="",branchId="",kind="",status="pending",createdByCommand="";
        public long createdAtRevision,statusRevision; public int attempt;
        public DMJobInput input=new DMJobInput();
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public DMResult? result;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public DMProvenance? provenance;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? appliedByCommand,reason;
    }
    public static partial class Contracts
    {
        public static readonly string[] JobKinds={"interpretUtterance"}; // v0 (decision D2); narrate/endAdventure later
        public static readonly string[] JobStatuses={"pending","applied","rejected","cancelled","stale"};
        public static readonly string[] ResultKinds={"effect","ruling","speech","clarify","refuse","narrateOnly","accept","cancel"};
        public static readonly string[] Speakers={"dm","ferryman","guardian","companion"};
        public static readonly string[] Abilities={"str","dex","con","int","wis","cha","none"};
        /// <summary>experimental-situation-v1 pins every check at DC 10; widening the range is interview-gated (K3).</summary>
        public const int DcMin=10,DcMax=10;
        static readonly Dictionary<string,string[]> ResultFields=new Dictionary<string,string[]>{
            {"effect",new[]{"kind","effect","target","params","basis","stakes"}},
            {"ruling",new[]{"kind","effect","target","params","basis","stakes","requiresCheck"}},
            {"speech",new[]{"kind","speaker","text"}},
            {"clarify",new[]{"kind","text"}},
            {"refuse",new[]{"kind","text"}},
            {"narrateOnly",new[]{"kind","text","eventIds"}},
            {"accept",new[]{"kind"}},
            {"cancel",new[]{"kind"}},
        };
        static readonly string[] ProvenanceFields={"adapterId","modelId","providerRequestId","latencyMs","tokens"};
        static readonly string[] CheckFields={"ability","skill","dc","advantage"};
        static readonly string[] ParamFields={"stunt"};
        /// <summary>
        /// Validates a raw adapter result: kind, closed key set per kind, registry membership, bounds. Returns the typed
        /// result. Legality against the current scene (distance, facts, visibility) is the effect validator's job at
        /// apply time, not this schema check.
        /// </summary>
        public static DMResult ValidateResult(JToken? token)
        {
            Require(token is JObject,"Invalid DM result.");var o=(JObject)token!;
            string? kind=(string?)o["kind"];Require(kind!=null&&ResultKinds.Contains(kind),"Unsupported DM result kind.");
            var allowed=ResultFields[kind!];
            foreach(var p in o.Properties())Require(allowed.Contains(p.Name),$"Unexpected proposal field {p.Name}.");
            if(o["params"] is JObject prm)foreach(var p in prm.Properties())Require(ParamFields.Contains(p.Name),$"Unexpected proposal field params.{p.Name}.");
            if(o["requiresCheck"] is JObject chk)foreach(var p in chk.Properties())Require(CheckFields.Contains(p.Name),$"Unexpected proposal field requiresCheck.{p.Name}.");
            var r=SaveJson.FromToken<DMResult>(o);
            switch(kind){
                case "effect":case "ruling":
                    Require(r.effect!=null&&EffectRegistry.IsKnown(r.effect),"Unsupported effect. No consequences applied.");
                    // A plain effect applies directly and so must not be a stunt; a ruling always names a stunt.
                    if(kind=="effect")Require(!EffectRegistry.IsStunt(r.effect!),"That effect needs a ruling and a check.");
                    else Require(EffectRegistry.IsStunt(r.effect!),"Unsupported ruling parameters.");
                    Text(r.target,80,"proposal target");Text(r.basis,400,"proposal basis");Text(r.stakes,400,"proposal stakes");
                    if(r.parameters?.stunt!=null)Require(r.parameters.stunt==r.effect,"Unsupported stunt.");
                    if(kind=="ruling"){
                        Require(r.requiresCheck!=null,"A ruling needs its check.");var c=r.requiresCheck!;
                        Require(OneOf(c.ability,Abilities),"Unsupported ability.");Require(c.dc>=DcMin&&c.dc<=DcMax,"Unsupported ruling parameters.");
                        if(c.skill!=null)Text(c.skill,40,"skill");if(c.advantage!=null)Require(OneOf(c.advantage,"none","advantage","disadvantage"),"Unsupported advantage.");
                    }else Require(r.requiresCheck==null,"An effect proposal cannot carry a check.");
                    break;
                case "speech":Require(OneOf(r.speaker,Speakers),"Invalid speaker.");Text(r.text,1200,"speech");break;
                case "clarify":case "refuse":Text(r.text,600,kind!);break;
                case "narrateOnly":Text(r.text,1200,"narration");Require(r.eventIds!=null&&r.eventIds.Count<=50&&r.eventIds.All(id=>id!=null&&id.Length<=200),"Invalid narrated event references.");break;
            }
            return r;
        }
        public static DMProvenance ValidateProvenance(JToken? token)
        {
            Require(token is JObject,"Invalid provenance.");var o=(JObject)token!;
            foreach(var p in o.Properties())Require(ProvenanceFields.Contains(p.Name),$"Unexpected provenance field {p.Name}.");
            var v=SaveJson.FromToken<DMProvenance>(o);
            Text(v.adapterId,80,"adapter id");if(v.modelId!=null)Text(v.modelId,120,"model id");if(v.providerRequestId!=null)Text(v.providerRequestId,200,"provider request id");
            Require((v.latencyMs??0)>=0&&(v.tokens??0)>=0,"Invalid provenance counters.");
            return v;
        }
        /// <summary>Command-level checks for the three job commands; called from ValidateCommand.</summary>
        static void ValidateJobCommand(Command c)
        {
            Identity(c.jobId,"jobId");
            if(c.type=="createJob"){
                Require(c.kind!=null&&JobKinds.Contains(c.kind),"Unsupported job kind.");
                Require(Text(c.text,2000,"utterance").Trim().Length>0,"Write something first.");
                if(c.addressee!=null)Require(OneOf(c.addressee,Speakers),"Invalid addressee.");
            }
            if(c.type=="applyProposal"){ValidateResult(c.result);if(c.provenance!=null)ValidateProvenance(c.provenance);}
            if(c.type=="cancelJob"&&c.reason!=null)Text(c.reason,200,"reason");
        }
    }
}
