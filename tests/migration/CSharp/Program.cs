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

// F12: global Json.NET defaults must not alter canonical text, hashes, saves, events or the projection.
{
    var s=World.Create("pinned",5);
    string text=SaveJson.Stringify(s),hash=SaveJson.Hash(s);var scene=SaveJson.Stringify(Visibility.PublicScene(s));
    var previous=Newtonsoft.Json.JsonConvert.DefaultSettings;
    Newtonsoft.Json.JsonConvert.DefaultSettings=()=>new Newtonsoft.Json.JsonSerializerSettings{
        ContractResolver=new Newtonsoft.Json.Serialization.DefaultContractResolver{NamingStrategy=new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy()},
        NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore,DateParseHandling=Newtonsoft.Json.DateParseHandling.DateTime};
    try{
        if(SaveJson.Stringify(s)!=text||SaveJson.Hash(s)!=hash)throw new Exception("Global Json.NET defaults changed the canonical state text or hash");
        var back=SaveJson.ReadState(SaveJson.Parse(text));if(SaveJson.Stringify(back)!=text)throw new Exception("Global Json.NET defaults changed ReadState");
        if(SaveJson.Stringify(Contracts.Clone(s))!=text)throw new Exception("Global Json.NET defaults changed Clone");
        if(SaveJson.Stringify(Visibility.PublicScene(s))!=scene)throw new Exception("Global Json.NET defaults changed PublicScene");
        var moved=GameEngine.Resolve(s,new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="pin-1",type="move",x=4,y=7});
        if(!moved.events[0].data.ContainsKey("x"))throw new Exception("Global Json.NET defaults changed event payload keys");
    }finally{Newtonsoft.Json.JsonConvert.DefaultSettings=previous;}
    Console.WriteLine("PASS: serializer settings are pinned; global Json.NET defaults do not alter hashes, saves, events or projection.");
}

// F7: a targeted journey whose arrival action is illegal must stop, never wedge.
{
    var s=World.Create("wedge",12345);
    Command Cmd(string type,string id,string? target=null,double? x=null,double? y=null)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId=id,type=type,target=target,x=x,y=y};
    s=GameEngine.Resolve(s,Cmd("move","w0",x:4,y:7)).state;s=GameEngine.Resolve(s,Cmd("interact","w1","crate")).state;
    try{GameEngine.Resolve(s,Cmd("navigate","w2","crate"));throw new Exception("navigate to an emptied crate must be refused up front");}catch(GameError e)when(e.Message.StartsWith("The crate is empty")){}
    // A journey that becomes illegal after departure: start before the crate is empty, then change the condition mid-journey.
    var before=World.Create("wedge2",12345);
    Command Cmd2(string type,string id,string? target=null,double? x=null,double? y=null)=>new Command{campaignId=before.campaignId,branchId=before.branchId,expectedRevision=before.revision,commandId=id,type=type,target=target,x=x,y=y};
    before=GameEngine.Resolve(before,Cmd2("move","v0",x:3,y:9)).state;before=GameEngine.Resolve(before,Cmd2("move","v1",x:2,y:10)).state;
    before=GameEngine.Resolve(before,Cmd2("navigate","v2","crate")).state;
    if(before.navigation==null)throw new Exception("Wedge fixture expects an in-progress journey after navigate");
    before.inventory.Add("spade"); // test-only stand-in for a ruling or other effect changing the world mid-journey; Resolve clones its input
    Resolution? last=null;int guard=0;
    while(before.navigation!=null&&guard++<10){last=GameEngine.Resolve(before,Cmd2("advance",$"v{guard+2}"));before=last.state;}
    if(before.navigation!=null)throw new Exception("Journey survived an illegal arrival");
    if(last==null||!last.events.Any(e=>e.type=="TravelStopped"&&e.text.StartsWith("The crate is empty"))||last.events.Any(e=>e.type=="TravelArrived"))throw new Exception("Illegal arrival must commit the step and stop with the act's reason");
    Console.WriteLine("PASS: illegal arrival stops the journey instead of wedging it; illegal destinations are refused up front.");
}

// F2: queued (undelivered) interruption text must not reach the public projection before Resume delivers it.
{
    var s=World.Create("leak",12345);
    Command Cmd(string type,string id,string? target=null,double? x=null,double? y=null,string? text=null)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId=id,type=type,target=target,x=x,y=y,text=text};
    State Step(Command c)=>GameEngine.Resolve(s,c).state;
    s=Step(Cmd("move","l0",x:4,y:7));s=Step(Cmd("interact","l1","crate"));
    var walk=new (double x,double y)[]{(3,7),(3,8),(3,9),(2,9),(3,9),(2,9),(3,9),(2,9),(3,9)};
    for(int i=0;i<walk.Length;i++)s=Step(Cmd("move",$"l{i+2}",x:walk[i].x,y:walk[i].y));
    if(s.clock!=11)throw new Exception($"Leak fixture expects clock 11, got {s.clock}");
    s=Step(Cmd("interact","l20","ferryman"));
    if(s.interruption.pending?.id!="rescue-callback"||!s.interruption.queue.Any(q=>q.id=="rising-water"))throw new Exception("Leak fixture did not queue rising-water");
    bool Shown(State state)=>Visibility.PublicScene(state)["log"]!.Any(l=>((string?)l["text"]??"").Contains("cold current"));
    if(Shown(s))throw new Exception("Undelivered queued interruption text projected to the client");
    if(!Visibility.PublicScene(s)["log"]!.Any(l=>((string?)l["text"]??"").Contains("channel under the shrine")))throw new Exception("Pending interruption text must remain visible");
    if(!s.log.Any(e=>e.type=="DMInterrupted"&&e.text.Contains("cold current")))throw new Exception("The committed log must still record the queued interruption");
    s=Step(Cmd("utterance","l21",text:"I hear you"));
    if(s.interruption.pending?.id!="rising-water"||!Shown(s))throw new Exception("Delivered interruption text must be projected after resume");
    Console.WriteLine("PASS: queued interruption text is hidden until delivery.");
}

// Effects registry and DM view (docs/design/proposals-claude-01.md §3–4). Behaviour preservation of the Act refactor is
// proven by the 370 fixture comparisons above; this block checks the new surface.
{
    var s=World.Create("view",5);
    if(EffectRegistry.All.Count!=10||EffectRegistry.All.Select(e=>e.Id).Distinct().Count()!=10||!EffectRegistry.IsKnown("takeBell")||EffectRegistry.IsKnown("grantGold")||!EffectRegistry.IsStunt("divert")||EffectRegistry.IsStunt("attack"))throw new Exception("Effect registry must list the eight v0 effects and two ruling stunts exactly once");
    try{GameEngine.Resolve(s,new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="fx-0",type="interact",target="crate"});throw new Exception("supplies must still require proximity");}catch(GameError e)when(e.Message.StartsWith("Move closer first")){}
    var view=DMView.Build(s);
    foreach(var key in new[]{"rng","seed","variant","explored","ui","draft","light","visibility"})if(view[key]!=null)throw new Exception($"DM view must not carry {key}");
    foreach(var key in new[]{"map","entities","facts","inventory","interruption","precedents","visibleEntities","visibleTiles","legalEffects","log","guardianHp","addressee"})if(view[key]==null)throw new Exception($"DM view lacks {key}");
    if((string?)view["view"]!=DMView.Version)throw new Exception("DM view version tag missing");
    if(((Newtonsoft.Json.Linq.JArray)view["map"]!).Count!=15||((Newtonsoft.Json.Linq.JArray)view["visibleTiles"]!).Count!=15)throw new Exception("DM view must carry the full map and a visibility mask");
    if(DMView.Hash(view)!=DMView.Hash(DMView.Build(Contracts.Clone(s))))throw new Exception("DM view hash must be stable for equal states");
    if(DMView.Bytes(view)>DMView.Budget)throw new Exception("Fresh DM view exceeds its budget");
    var legal=((Newtonsoft.Json.Linq.JArray)view["legalEffects"]!).Select(t=>(string)t!).ToList();
    // At the spawn point: inspect (crate visible) and the divert stunt (no proximity requirement) are legal; swing needs the rope and the bell nearby.
    if(!legal.Contains("inspect")||!legal.Contains("divert")||legal.Contains("swing")||legal.Contains("supplies")||legal.Contains("leave")||legal.Contains("attack"))throw new Exception("Legal effects at the spawn point should be inspect and divert, got: "+string.Join(",",legal));
    var moved=GameEngine.Resolve(s,new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="fx-1",type="move",x=4,y=7}).state;
    if(!GameEngine.LegalEffects(moved).Contains("supplies"))throw new Exception("supplies must become legal next to the crate");
    if(moved.rng!=GameEngine.Resolve(s,new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="fx-1",type="move",x=4,y=7}).state.rng)throw new Exception("determinism lost");
    var ended=Contracts.Clone(s);ended.outcome="The shrine left behind";
    if(GameEngine.LegalEffects(ended).Count!=0)throw new Exception("No effect is legal after the chapter ended");
    var big=Contracts.Clone(s);for(int i=0;i<600;i++)big.log.Add(new GameEvent{id=$"pad-{i}",type="DMSpoke",text=new string('a',2000),cause="test"});
    var trimmed=DMView.Build(big);
    if(DMView.Bytes(trimmed)>DMView.Budget)throw new Exception($"DM view budget not enforced: {DMView.Bytes(trimmed)} bytes");
    int logWindow=(int)trimmed["logWindow"]!,logTotal=(int)trimmed["logTotal"]!;
    if(logWindow>=DMView.LogWindow||logTotal!=601)throw new Exception($"DM view must shrink its log window to fit the budget and report the totals (window {logWindow}, total {logTotal})");
    if(DMView.Hash(trimmed)!=DMView.Hash(DMView.Build(Contracts.Clone(big))))throw new Exception("Trimming must be deterministic");
    var queued=Contracts.Clone(s);queued.interruption.pending=new Pending{id="rescue-callback",type="conversation",text="pending text"};queued.interruption.status="awaitingPlayer";queued.interruption.queue.Add(new Pending{id="rising-water",type="announcement",text="SECRET future line"});
    if(DMView.Canonical(DMView.Build(queued)).Contains("SECRET"))throw new Exception("DM view leaked queued interruption text");
    if(!DMView.Canonical(DMView.Build(queued)).Contains("pending text"))throw new Exception("DM view must show the pending interruption");
    Console.WriteLine("PASS: effect registry lists the closed v0 vocabulary; DM view excludes dice, seed, variant, explored terrain, draft and queued text, hashes stably, respects its byte budget and lists only legal effects.");
}

// DM job contracts (docs/design/proposals-claude-01.md §2, §4; step 3): schema validation only, jobs not yet resolved.
{
    var s=World.Create("jobs",3);
    Command Base(string type)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="job-"+type,type=type,jobId="J1"};
    void Rejects(Command c,string startsWith){try{Contracts.ValidateCommand(c);throw new Exception($"{c.type} accepted; expected '{startsWith}'");}catch(GameError e)when(e.Message.StartsWith(startsWith)){}}
    Newtonsoft.Json.Linq.JObject R(string json)=>(Newtonsoft.Json.Linq.JObject)SaveJson.Parse(json);
    var create=Base("createJob");create.kind="interpretUtterance";create.text="I scream to draw the keeper";create.addressee="dm";Contracts.ValidateCommand(create);
    var blank=Base("createJob");blank.kind="interpretUtterance";blank.text="   ";Rejects(blank,"Write something first.");
    var badKind=Base("createJob");badKind.kind="summonDragon";badKind.text="x";Rejects(badKind,"Unsupported job kind.");
    var apply=Base("applyProposal");
    apply.result=R("{\"kind\":\"ruling\",\"effect\":\"divert\",\"target\":\"guardian\",\"params\":{\"stunt\":\"divert\"},\"basis\":\"Sound carries across the stone.\",\"stakes\":\"On 10 or more the keeper investigates the landing.\",\"requiresCheck\":{\"ability\":\"cha\",\"dc\":10}}");Contracts.ValidateCommand(apply);
    apply.result=R("{\"kind\":\"effect\",\"effect\":\"grantGold\",\"target\":\"hero\",\"basis\":\"b\",\"stakes\":\"s\"}");Rejects(apply,"Unsupported effect.");
    apply.result=R("{\"kind\":\"effect\",\"effect\":\"divert\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\"}");Rejects(apply,"That effect needs a ruling and a check.");
    apply.result=R("{\"kind\":\"ruling\",\"effect\":\"attack\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\",\"requiresCheck\":{\"ability\":\"str\",\"dc\":10}}");Rejects(apply,"Unsupported ruling parameters.");
    apply.result=R("{\"kind\":\"effect\",\"effect\":\"attack\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\",\"roll\":20}");Rejects(apply,"Unexpected proposal field roll.");
    apply.result=R("{\"kind\":\"effect\",\"effect\":\"attack\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\",\"requiresCheck\":{\"ability\":\"str\",\"dc\":10}}");Rejects(apply,"Unexpected proposal field requiresCheck.");
    apply.result=R("{\"kind\":\"ruling\",\"effect\":\"divert\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\",\"requiresCheck\":{\"ability\":\"cha\",\"dc\":15}}");Rejects(apply,"Unsupported ruling parameters.");
    apply.result=R("{\"kind\":\"ruling\",\"effect\":\"divert\",\"target\":\"guardian\",\"basis\":\"b\",\"stakes\":\"s\",\"requiresCheck\":{\"ability\":\"cha\",\"dc\":10,\"result\":19}}");Rejects(apply,"Unexpected proposal field requiresCheck.result.");
    apply.result=R("{\"kind\":\"effect\",\"effect\":\"attack\",\"target\":\"guardian\",\"basis\":\""+new string('b',401)+"\",\"stakes\":\"s\"}");Rejects(apply,"Invalid proposal basis.");
    apply.result=R("{\"kind\":\"speech\",\"speaker\":\"villain\",\"text\":\"hi\"}");Rejects(apply,"Invalid speaker.");
    apply.result=R("{\"kind\":\"teleport\"}");Rejects(apply,"Unsupported DM result kind.");
    apply.result=R("{\"kind\":\"clarify\",\"text\":\"Which bell do you mean?\"}");apply.provenance=R("{\"adapterId\":\"offline-fixtures-v1\",\"latencyMs\":12}");Contracts.ValidateCommand(apply);
    apply.provenance=R("{\"adapterId\":\"x\",\"apiKey\":\"sk-not-here\"}");Rejects(apply,"Unexpected provenance field apiKey.");
    var cancel=Base("cancelJob");cancel.reason="adapterFailed";Contracts.ValidateCommand(cancel);
    var leak=new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId="leak",type="move",x=4,y=7,jobId="J9"};Rejects(leak,"Job fields are only valid on job commands.");
    try{GameEngine.Resolve(s,create);throw new Exception("job commands must not resolve before the job store exists");}catch(GameError e)when(e.Message.StartsWith("Asynchronous DM jobs")){}
    if(SaveJson.Stringify(new Command{campaignId="c",branchId="b",commandId="k",type="move",expectedRevision=0,x=1,y=2}).Contains("jobId"))throw new Exception("Job fields must not appear on ordinary command bytes");
    Console.WriteLine("PASS: DM job commands and the result schema enforce a closed vocabulary; rolls, unknown effects, out-of-range checks, oversize text and secret-looking provenance are refused; ordinary command bytes are unchanged.");
}

// Adapter boundary (step 4): the DM adapter receives only the DM view, never State.
{
    var s=World.Create("boundary",11);
    if(typeof(IDMAdapter).GetMethods().Any(m=>m.GetParameters().Any(p=>p.ParameterType==typeof(State))))throw new Exception("IDMAdapter must not accept State");
    string before=SaveJson.Stringify(s);var view=DMView.Build(s);var dm=new OfflineDM();
    var take=dm.Interpret(view,"I take the rope","dm");if(take.kind!="action"||take.action!="supplies")throw new Exception("Offline adapter lost its classification when reading the view");
    var stunt=dm.Interpret(view,"I scream like a crazy man","dm");if(stunt.kind!="ruling"||stunt.proposal==null||stunt.proposal.campaignId!=s.campaignId||stunt.proposal.branchId!=s.branchId||stunt.proposal.expectedRevision!=s.revision||stunt.proposal.action!="divert")throw new Exception("Ruling proposal must carry the timeline identity from the view");
    view["facts"]!["rescued"]=true; // the adapter may scribble on its own copy of the view; the state is untouched
    if(SaveJson.Stringify(s)!=before)throw new Exception("Adapter input must be decoupled from the state");
    var replyAfter=dm.Interpret(view,"I hear you","ferryman");if(replyAfter.kind!="speech"||replyAfter.text==null||!replyAfter.text.Contains("Thank you"))throw new Exception("Offline adapter must read facts from the view");
    Console.WriteLine("PASS: the DM adapter reads only the bounded view; timeline identity flows through it and the state cannot be reached from the adapter.");
}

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
