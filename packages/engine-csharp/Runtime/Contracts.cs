#nullable enable
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    // Serialized names deliberately retain the legacy archive contract.
    [Serializable] public class Position { public double x,y; [JsonIgnore] public Point Point => new Point(x,y); }
    [Serializable] public sealed class Appearance { public string body="",hair="",outfit="",weapon=""; }
    [Serializable] public sealed class Actor : Position { public string id="",name="",facing=""; public int hp,maxHp; public Appearance appearance=new Appearance(); }
    [Serializable] public sealed class Entity : Position { public string id="",name="",kind="",description=""; }
    [Serializable] public sealed class GameEvent { public string id="",type="",text="",cause="",authority="platform"; public JObject data=new JObject(); }
    [Serializable] public sealed class Proposal { public string campaignId="",branchId="",intent="",action="",basis="",stakes=""; public long expectedRevision; [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? target; [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public int? dc; }
    [Serializable] public sealed class Pending { public string id="",type="",text=""; [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public Proposal? proposal; }
    [Serializable] public sealed class Interruption { public string status="running"; public Pending? pending; public List<Pending> queue=new List<Pending>(); public List<string> delivered=new List<string>(); }
    [Serializable] public sealed class InterfaceState { public string draft="",addressee="dm"; }
    [Serializable] public sealed class Facts { public bool rescued,diverted,guardianFriendly,guardianDefeated,bellTaken,channelOpen,clue; public int trust; public long alarm; }
    [Serializable] public sealed class Navigation : Position { [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? target,action; }
    [Serializable] public sealed class Command
    {
        public string campaignId="",branchId="",commandId="",type=""; public long expectedRevision;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? target,text,addressee,draft,action;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public double? x,y;
        // Asynchronous DM job commands (createJob / applyProposal / cancelJob); absent on every other command so
        // legacy request bytes and dedup are unchanged. See Contracts.Jobs.cs.
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string? jobId,kind,reason;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public JObject? result,provenance;
    }
    [Serializable] public sealed class State
    {
        public string version=Contracts.Version,rulepack=Contracts.Rulepack,campaignId="",branchId="main",worldId="",partyId="",adventureId="",title="",premise="",tone="",pack="";
        public uint seed,rng; public long revision,clock; public int variant;
        public List<string> map=new List<string>(); public Actor player=new Actor(),companion=new Actor(); public List<Entity> entities=new List<Entity>();
        public Facts facts=new Facts();
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public Navigation? navigation;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public List<string>? explored;
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public bool? lanternLit;
        public List<string> inventory=new List<string>(); public int guardianHp=12; public bool combat; public string? outcome;
        public Interruption interruption=new Interruption(); public InterfaceState ui=new InterfaceState(); public List<GameEvent> log=new List<GameEvent>(); public List<Proposal> precedents=new List<Proposal>();
    }
    public sealed class GameError : Exception { public int Status {get;} public GameError(string message,int status=400):base(message){Status=status;} }
    public static partial class Contracts
    {
        public const string Version="slice-0.1.0",Rulepack="experimental-situation-v1";
        public static void Require(bool value,string message,int status=400){if(!value)throw new GameError(message,status);}
        public static T Clone<T>(T value)=>JToken.FromObject(value!,SaveJson.Serializer).ToObject<T>(SaveJson.Serializer)!;
        public static string Text(string? value,int max,string label){Require(value!=null&&value.Length<=max,$"Invalid {label}.");return value!;}
    }
}
