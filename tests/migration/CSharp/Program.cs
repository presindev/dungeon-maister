using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using DungeonMaister.Engine;

using var fixture=JsonDocument.Parse(File.ReadAllText("tests/migration/reference-v1.json"));
int count=0;
foreach(var sequence in fixture.RootElement.GetProperty("random").EnumerateArray())
{
    uint state=sequence.GetProperty("seed").GetUInt32();
    foreach(var draw in sequence.GetProperty("draws").EnumerateArray())
    {
        int result=DeterministicRandom.Roll(ref state,20);
        if(state!=draw.GetProperty("rng").GetUInt32() || result!=draw.GetProperty("d20").GetInt32())
            throw new Exception($"Legacy RNG mismatch at draw {count}");
        count++;
    }
}
Console.WriteLine($"PASS: {count} TS/C# RNG and d20 parity checks. ");

Point ReadPoint(JsonElement p)=>new Point(p.GetProperty("x").GetDouble(),p.GetProperty("y").GetDouble());
int paths=0;
foreach(var g in fixture.RootElement.GetProperty("geometry").EnumerateArray())
{
    var map=new System.Collections.Generic.List<string>();
    foreach(var row in g.GetProperty("map").EnumerateArray())map.Add(row.GetString()!);
    var occupied=new System.Collections.Generic.List<Point>();
    foreach(var p in g.GetProperty("occupied").EnumerateArray())occupied.Add(ReadPoint(p));
    var start=ReadPoint(g.GetProperty("start"));var end=ReadPoint(g.GetProperty("end"));
    var actual=Geometry.RoutePath(map,start,end,occupied);var expected=g.GetProperty("path");
    if(actual.Count!=expected.GetArrayLength())throw new Exception("Route length mismatch");
    for(int i=0;i<actual.Count;i++)if(Geometry.Distance(actual[i],ReadPoint(expected[i]))>1e-9)throw new Exception("Route coordinate mismatch");
    if(Geometry.ClearSegment(map,start,end,.18)!=g.GetProperty("clear").GetBoolean() || Geometry.ClearSegment(map,start,end,0,true)!=g.GetProperty("vision").GetBoolean())throw new Exception("Occlusion mismatch");
    paths++;
}
Console.WriteLine($"PASS: {paths} TS/C# pathfinding and occlusion cases.");

// Compare object keys independent of serializer field ordering, and tolerate only
// floating-point light falloff noise. State/event values otherwise must agree.
void Equal(Newtonsoft.Json.Linq.JToken? expected,Newtonsoft.Json.Linq.JToken? actual,string path)
{
    if(expected is Newtonsoft.Json.Linq.JObject eo && actual is Newtonsoft.Json.Linq.JObject ao){
        var ep=eo.Properties().Select(p=>p.Name).OrderBy(p=>p).ToArray();
        var ap=ao.Properties().Select(p=>p.Name).OrderBy(p=>p).ToArray();
        // Legacy optional navigation has both absent and explicit-null spellings.
        if(path.EndsWith(".state")||path.EndsWith(".input")){ep=ep.Where(p=>p!="navigation"||eo[p]!.Type!=Newtonsoft.Json.Linq.JTokenType.Null).ToArray();ap=ap.Where(p=>p!="navigation"||ao[p]!.Type!=Newtonsoft.Json.Linq.JTokenType.Null).ToArray();}
        if(!ep.SequenceEqual(ap))throw new Exception($"Keys differ {path}: {string.Join(",",ep.Except(ap))} missing; {string.Join(",",ap.Except(ep))} extra");
        foreach(var key in ep)Equal(eo[key],ao[key],path+"."+key);return;
    }
    if(expected is Newtonsoft.Json.Linq.JArray ea && actual is Newtonsoft.Json.Linq.JArray aa){if(ea.Count!=aa.Count)throw new Exception($"Length differs {path}");for(int i=0;i<ea.Count;i++)Equal(ea[i],aa[i],$"{path}[{i}]");return;}
    bool Numeric(Newtonsoft.Json.Linq.JToken? t)=>t?.Type==Newtonsoft.Json.Linq.JTokenType.Integer||t?.Type==Newtonsoft.Json.Linq.JTokenType.Float;
    if(Numeric(expected)&&Numeric(actual)){
        double e=(double)expected!,a=(double)actual!;if(e==a||(path.Contains(".light[")&&Math.Abs(e-a)<1e-12))return;
    }
    if(!Newtonsoft.Json.Linq.JToken.DeepEquals(expected,actual))throw new Exception($"Value differs {path}: expected {expected}, actual {actual}");
}
var oracle=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tests/migration/reference-v1.json"));
int commands=0;
foreach(var scenario in oracle["cases"]!){
    var state=scenario["input"]!.ToObject<State>()!;
    Contracts.ValidateState(state);
    if(((string)scenario["name"]!).StartsWith("journey-"))Equal(scenario["input"],Newtonsoft.Json.Linq.JObject.FromObject(World.Create(state.campaignId,state.seed)),"generation.input");
    foreach(var step in scenario["steps"]!){
        var command=step["command"]!.ToObject<Command>()!;var before=Newtonsoft.Json.Linq.JObject.FromObject(state);
        Resolution? result=null;GameError? error=null;
        try{result=GameEngine.Resolve(state,command);}catch(GameError e){error=e;}
        Equal(before,Newtonsoft.Json.Linq.JObject.FromObject(state),"immutable.input");
        var label=(string)scenario["name"]!+"."+command.commandId;
        if(step["error"]!=null){if(error==null)throw new Exception("Expected rejection: "+label);Equal(step["error"],Newtonsoft.Json.Linq.JObject.FromObject(new {message=error.Message,status=error.Status}),label+".error");}
        else {if(error!=null)throw new Exception(label+": "+error.Message);Equal(step["result"],Newtonsoft.Json.Linq.JObject.FromObject(result!),label);state=result!.state;Contracts.ValidateState(state);Equal(step["publicScene"],Visibility.PublicScene(state),label+".publicScene");}
        commands++;
    }
}
Console.WriteLine($"PASS: {commands} complete TS/C# command, state, event, rejection and visibility comparisons across {oracle["cases"]!.Count()} traces.");

void StoreChecks(IAtomicStorage backend,string label)
{
    using var store=new CampaignStore(backend);
    var initial=store.Create(new CampaignOptions{name="Save tester"},42);
    Command Cmd(State s,string type,string id,string? draft=null)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId=id,type=type,draft=draft};
    var request=Cmd(initial,"ui","draft-1","A promise survives…");
    var saved=store.Command(request);
    Equal(Newtonsoft.Json.Linq.JObject.FromObject(saved),Newtonsoft.Json.Linq.JObject.FromObject(store.Command(request)),label+".retry.state");
    try{store.Command(Cmd(initial,"ui","draft-1","different"));throw new Exception("ID reuse accepted");}catch(GameError e)when(e.Status==409){}
    var cp=store.Checkpoint(saved.campaignId,saved.branchId,"Before diversion");
    for(int i=0;i<100;i++)if(store.Restore(saved.campaignId,(string)cp["id"]!).branchId!=saved.branchId)throw new Exception("Needless timeline fork");
    var changed=store.Command(Cmd(saved,"ui","draft-2","A different future"));
    var fork=store.Restore(saved.campaignId,(string)cp["id"]!);
    if(fork.branchId==saved.branchId||store.Read(changed.campaignId,changed.branchId).ui.draft!="A different future")throw new Exception("Future lost");
    for(int i=0;i<20;i++)if(store.Restore(saved.campaignId,(string)cp["id"]!).branchId!=fork.branchId)throw new Exception("Repeated fork");
    var archive=store.Export(changed.campaignId,changed.branchId);
    using var imported=new CampaignStore(new MemoryStorage());var loaded=imported.Import(SaveJson.Stringify(archive));
    Equal(Newtonsoft.Json.Linq.JObject.FromObject(changed),Newtonsoft.Json.Linq.JObject.FromObject(loaded),label+".import.state");
    Equal(Newtonsoft.Json.Linq.JObject.FromObject(changed),Newtonsoft.Json.Linq.JObject.FromObject(imported.Replay(loaded.campaignId,loaded.branchId)),label+".replay.state");
    Equal(Newtonsoft.Json.Linq.JObject.FromObject(saved),Newtonsoft.Json.Linq.JObject.FromObject(imported.Command(request)),label+".import-retry.state");
    try{imported.Import(archive);throw new Exception("Overwrite accepted");}catch(GameError e)when(e.Status==409){}
    var corrupt=(Newtonsoft.Json.Linq.JObject)archive.DeepClone();corrupt["payload"]!["state"]!["rng"]=1;
    try{using var rejected=new CampaignStore(new MemoryStorage());rejected.Import(corrupt);throw new Exception("Corruption accepted");}catch(GameError){}
    var other=store.Create(new CampaignOptions{name="Other party"},7);store.DeleteParty(initial.campaignId);
    if(store.List().Count!=1||store.Read(other.campaignId,other.branchId).player.name!="Other party")throw new Exception("Deletion crossed campaign boundary");
    try{store.Command(request);throw new Exception("Retry resurrected deleted party");}catch(GameError e)when(e.Status==404){}
    Console.WriteLine($"PASS: {label} atomic commands, retries, 120 restores, forks, archive roundtrip, replay, corruption and party isolation.");
}
StoreChecks(new MemoryStorage(),"memory");
string temporary=Path.Combine(Path.GetTempPath(),"dm-migration-"+Guid.NewGuid());Directory.CreateDirectory(temporary);
try{
    string database=Path.Combine(temporary,"campaigns.sqlite");StoreChecks(new DungeonMaister.Persistence.SqliteStorage(database),"SQLite");
    using(var reopened=new CampaignStore(new DungeonMaister.Persistence.SqliteStorage(database)))if(reopened.List().Count!=1)throw new Exception("Disk reopen lost committed party");
    using(var raw=new DungeonMaister.Persistence.SqliteStorage(Path.Combine(temporary,"rollback.sqlite"))){try{raw.Transaction<int>(()=>{raw.Put("partial","must roll back");throw new Exception("adapter outage");});}catch(Exception e)when(e.Message=="adapter outage"){}if(raw.Get("partial")!=null)throw new Exception("SQLite rollback failed");}
    Console.WriteLine("PASS: SQLite disk reopen and failed transaction rollback.");
}finally{Directory.Delete(temporary,true);}

var legacy=SaveJson.Parse(File.ReadAllText("tests/migration/legacy-archives-v1.json"));
foreach(var example in legacy["hashCases"]!){
    if(SaveJson.Stringify(example["value"]!)!=(string)example["serialized"]!||SaveJson.Hash(example["value"]!)!=(string)example["hash"]!)throw new Exception("Legacy JSON/hash encoding differs: expected "+(string)example["serialized"]!+"; actual "+SaveJson.Stringify(example["value"]!));
}
int imports=0;
foreach(var archive in legacy["archives"]!){
    using var store=new CampaignStore(new MemoryStorage());var s=store.Import(archive);
    Equal(archive["payload"]!["state"],Newtonsoft.Json.Linq.JObject.FromObject(s),"legacy.state");
    Equal(archive["payload"]!["state"],Newtonsoft.Json.Linq.JObject.FromObject(store.Replay(s.campaignId,s.branchId)),"legacy-replay.state");
    var record=archive["payload"]!["records"]![0]!;var retry=SaveJson.Parse((string)record["request"]!).ToObject<Command>()!;
    Equal(SaveJson.Parse((string)record["state"]!),Newtonsoft.Json.Linq.JObject.FromObject(store.Command(retry)),"legacy-retry.state");
    var resolved=store.Command(new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="csharp-continued",type="acceptRuling"});
    using var roundtrip=new CampaignStore(new MemoryStorage());var copy=roundtrip.Import(store.Export(s.campaignId,s.branchId));
    Equal(Newtonsoft.Json.Linq.JObject.FromObject(resolved),Newtonsoft.Json.Linq.JObject.FromObject(copy),"legacy-continued.state");imports++;
}
Console.WriteLine($"PASS: {imports} TS SQLite archives imported/replayed/retried/continued in C#, plus JS serializer edge cases.");
