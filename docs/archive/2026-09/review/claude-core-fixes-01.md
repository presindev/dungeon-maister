# P1 — pure-core correctness: F2, F7, F12 (reproduction and patch design)

Date: 2026-09-14. Pre-lease phase of task P1 from [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md). Findings are numbered as in [deep-review-01.md](deep-review-01.md). No project file other than this document was written; probes ran from Claude's scratch directory against the pure TS packages (no database, no owner data, no Unity, no .NET).

Fixture facts used below were computed from `tests/migration/reference-v1.json` and `tests/migration/legacy-archives-v1.json` with read-only node scripts: 40 cases, 325 steps, 66 rejections, **0 rejections on `navigate`/`advance`**, 10 `navigate` steps (5 point-only `journey-*`, 5 `target:ferryman` in `supplies-*`), **15 steps with a non-empty `interruption.queue`** (all in the five `queue-*` cases, queued id always `ferryman-call`), 4 legacy archives with empty queues and no navigation.

## 1. F2 — undelivered interruption text is projected before delivery

### Reproduction (TS, fresh campaign `createCampaign('leak', seed)`; identical for seeds 12345, 0 and 7, variants 0 and 1)

Player starts at (3,7); crate at (5,6); ferryman at (7,9). Each `move` to an adjacent tile ticks the clock once; `interact crate` ticks once. Stay at x ≤ 5 so `ferryman-call` never fires, and arrive at clock 11 so the rescue's own tick reaches 12 while `rescue-callback` is pending.

```text
move 4,7 · interact crate · move 3,7 · move 3,8 · move 3,9 · move 2,9 · move 3,9 · move 2,9 · move 3,9 · move 2,9 · move 3,9
→ clock 11, player (3,9), rope in inventory (rescue reach 4)
interact ferryman
→ clock 12, pending = rescue-callback, queue = [rising-water], delivered = []
publicScene(state).log contains DMInterrupted "A cold current curls around your boots…"   ← leak
utterance "I hear you"
→ pending = rising-water (announcing); the same text is now legitimately visible
```

Cause: `pause()` (`packages/rules/engine.ts`) and `Pause()` (`packages/engine-csharp/Runtime/Engine.cs`) push a second interruption onto `queue` and then unconditionally `emit('DMInterrupted', text, {trigger:id,type})`. Both projections keep every log event with text (`visibility.ts` `log:s.log.filter(e=>e.text)`, `Visibility.cs` `s.log.Where(e=>!string.IsNullOrEmpty(e.text))`). The pending interruption's text is legitimately shown (it is in `interruption.pending`), so only *queued* entries are the leak.

### Options

| | A — emit `DMInterrupted` at delivery (in `Resume`) | B — filter queued `DMInterrupted` in `PublicScene` |
| --- | --- | --- |
| What changes | Committed events, `state.log` order, every hash from that commit onward | Projection only |
| `reference-v1.json` | State/events/hashes of the 15 queue steps and every later step in those 5 cases mismatch → recapture required | `publicScene.log` of exactly those 15 steps loses one entry → recapture of those expectations required (state/events untouched) |
| Legacy archives (fixture and owner) | Stored snapshots still validate (replay checks hashes, not re-execution), but a continued timeline diverges from what TS would have produced; log order changes for players | Fully readable and unchanged; only the client view differs |
| TS/C# parity | Requires the TS mirror before capture; touches rules code | Requires a 1-line TS mirror in `visibility.ts`; no rules change |
| Semantics | Log reflects delivery order (better long-term, matters for the LLM DM context window) | Log keeps authoring order; the delivered/pending/queue split remains the source of truth |

**Recommendation: B now, A as a later intentional rules change** bundled with the async-proposal work (P2), where event ordering is being redesigned anyway. B is fixture-affecting, but only in the `publicScene` expectations of the 15 known steps, which is easy to review in a diff.

Because the fixture is a TS oracle, B must land in **both** runtimes and the fixture must then be recaptured deliberately (handoff §"Deliberate fixture recapture"). The TS edit and recapture are "coordinated separately" per the handoff; the C# edit and its regression test are inside the requested lease. Until the recapture lands, the C# comparison will fail on those 15 `publicScene` comparisons; that failure must be reported as the intentional change, not hidden.

### C# patch (`packages/engine-csharp/Runtime/Visibility.cs`, `PublicScene`)

```csharp
// before
foreach(var e in s.log.Where(e=>!string.IsNullOrEmpty(e.text))){var line=JObject.FromObject(new {e.id,e.type,e.text,e.authority}); ...

// after — queued interruptions are future dialogue, not delivered knowledge.
bool Queued(GameEvent e)=>e.type=="DMInterrupted"&&s.interruption.queue.Any(q=>q.id==(string?)e.data["trigger"]);
foreach(var e in s.log.Where(e=>!string.IsNullOrEmpty(e.text)&&!Queued(e))){var line=JObject.FromObject(new {e.id,e.type,e.text,e.authority}); ...
```

Correctness argument: `Pause` returns early when the id is already delivered, pending or queued, so an id in `queue` has exactly one `DMInterrupted` event and was never delivered. When `Resume` moves it to `pending`, `Queued(e)` becomes false and the line reappears, in its original log position. `(string?)e.data["trigger"]` is safe: `trigger` is written as a string by `Emit`; imported archives only guarantee `data!=null`, so use `e.data["trigger"]?.Type==JTokenType.String` if F13 hardening is applied at the same time.

TS mirror (`packages/scene/visibility.ts`, coordinated separately):

```ts
log:s.log.filter(e=>e.text&&!(e.type==='DMInterrupted'&&s.interruption.queue.some(q=>q.id===e.data.trigger))).map(...)
```

### C# regression test (append to `tests/migration/CSharp/Program.cs` before the legacy-archive section; same throw-on-failure style)

```csharp
{
    var s=World.Create("leak",12345);
    Command Cmd(string type,string id,string? target=null,double? x=null,double? y=null,string? text=null)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId=id,type=type,target=target,x=x,y=y,text=text};
    State Step(Command c){var r=GameEngine.Resolve(s,c);return r.state;}
    s=Step(Cmd("move","l0",x:4,y:7));s=Step(Cmd("interact","l1","crate"));
    var walk=new (double x,double y)[]{(3,7),(3,8),(3,9),(2,9),(3,9),(2,9),(3,9),(2,9),(3,9)};
    for(int i=0;i<walk.Length;i++)s=Step(Cmd("move",$"l{i+2}",x:walk[i].x,y:walk[i].y));
    if(s.clock!=11)throw new Exception($"Leak fixture expects clock 11, got {s.clock}");
    s=Step(Cmd("interact","l20","ferryman"));
    if(s.interruption.pending?.id!="rescue-callback"||!s.interruption.queue.Any(q=>q.id=="rising-water"))throw new Exception("Leak fixture did not queue rising-water");
    bool Shown(State state)=>Visibility.PublicScene(state)["log"]!.Any(l=>((string?)l["text"]??"").Contains("cold current"));
    if(Shown(s))throw new Exception("Undelivered queued interruption text projected to the client");
    if(!Visibility.PublicScene(s)["log"]!.Any(l=>((string?)l["text"]??"").Contains("channel under the shrine")))throw new Exception("Pending interruption text must remain visible");
    s=Step(Cmd("utterance","l21",text:"I hear you"));
    if(s.interruption.pending?.id!="rising-water"||!Shown(s))throw new Exception("Delivered interruption text must be projected after resume");
    Console.WriteLine("PASS: queued interruption text is hidden until delivery.");
}
```

The `Command` construction assumes the fields shown in `Contracts.cs` (`target`, `text`, `x`, `y` nullable). The walk parity (grid is bipartite, so any 4-Manhattan route has even length; the crate tick supplies the odd count) is what makes clock 11 reachable without an utterance.

## 2. F7 — targeted journey wedges when the arrival action is illegal

### Reproduction (TS, `createCampaign('c1',12345)`)

```text
move 4,7 · interact crate            → inventory rope/spade/lantern, rev 2
move 3,9 · move 2,10                 → player (2,10), rev 4
navigate target crate                → ok rev 5, player (2.707107,9.292893), navigation {x:5,y:6,target:crate,action:interact}
advance                              → ok rev 6, (3.414214,8.585786)
advance                              → ok rev 7, (4.121321,7.878679)
advance                              → REJECTED "The crate is empty; you already have its supplies."  navigation still set
advance ×N                           → identical rejection every time; the arrival step is never committed
stop                                 → clears it (or any non-ui/advance/navigate command, which nulls navigation first)
```

Cause (`travel()` / `Travel()`): the arrival step, `s.navigation=null` and `Act(...)` run in one command; `Act` throws a `GameError`, the whole clone is discarded, so the committed state still has the journey and the pre-arrival position. `navigate` never checks whether the arrival action can succeed, and `travel` never converts an arrival failure into a `TravelStopped`.

Side observation (out of scope, relevant to F3): `advance` with `navigation==null` commits an empty revision (`events=[]`), so a client auto-advancing an idle session grows the snapshot log with no-op commits.

### Fix design

Two complementary changes, one shared source of truth for the messages:

1. **Arrival failure commits the step and stops the journey.** In `Travel()`, run the arrival action under `try{…}catch(GameError e)`; on failure keep the step, leave `navigation=null`, `Emit("TravelStopped", e.Message)` and return without `TravelArrived`. This is safe because every `case` in `Act` performs all its `Require`/`Nearby` checks before its first mutation or `Emit` (verified for inspect, supplies, rescue, dig, negotiate, takeBell, attack, leave, default), and `Tick()/EnemyTurn()` after the switch cannot throw. `Act`'s own two leading `Require`s (`outcome`, `hp>0`) are already guaranteed by `Travel`'s first line.
2. **`navigate` rejects up front when the destination action is already illegal**, using the act's own message, so the player is told immediately instead of walking there. Proximity (`Nearby`) is deliberately excluded from this check.

A shared helper avoids duplicating the messages:

```csharp
// Engine.cs — non-proximity legality of an effect, mirrored exactly from Act's Require calls.
string? Blocked(string action,string? target){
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
```

`Act` then keeps its order (`Nearby(...)` first, then `Require(Blocked(action,target)==null, Blocked(...)!)`) so existing rejection messages and precedence are unchanged. Doing the refactor inside `Act` is optional for the lease; if skipped, keep `Blocked` and `Act` in sync by a comment and by the tests below.

`Travel()` arrival block (`Engine.Commands.cs`):

```csharp
// before
if(target!=null){
    if(n.action=="talk"){s.ui.addressee=target.id;Emit("ConversationReady",$"You approach {target.name}. What do you say?");}
    else if(n.action=="inspect")Act("inspect",target.id);
    else if(n.action=="attack")Act("attack",target.id);
    else {Require(Mapping.ContainsKey(target.id),"Talk to this character through the composer.");Act(Mapping[target.id],target.id);}
}
Emit("TravelArrived","",n.target==null?null:new {target=n.target});

// after — the arrival step commits even when the action is refused; the journey never survives a refusal.
if(target!=null){
    if(n.action=="talk"){s.ui.addressee=target.id;Emit("ConversationReady",$"You approach {target.name}. What do you say?");}
    else{
        try{
            if(n.action=="inspect")Act("inspect",target.id);
            else if(n.action=="attack")Act("attack",target.id);
            else {Require(Mapping.ContainsKey(target.id),"Talk to this character through the composer.");Act(Mapping[target.id],target.id);}
        }catch(GameError e){Emit("TravelStopped",e.Message);return;}
    }
}
Emit("TravelArrived","",n.target==null?null:new {target=n.target});
```

`navigate` pre-check (`Run()`, after the existing `talk`/`attack` requires, before `s.navigation=…`):

```csharp
if(target!=null&&c.action!="talk"){
    string effect=c.action=="inspect"?"inspect":c.action=="attack"?"attack":Mapping.TryGetValue(target.id,out var mapped)?mapped:"";
    Require(effect!="","Talk to this character through the composer.");
    var blocked=Blocked(effect,target.id);Require(blocked==null,blocked!);
}
```

Behavioural consequences to state explicitly:
- A `navigate` whose target is already in reach and whose action is illegal is still a **rejection** (same message as today, now from the pre-check). Nothing changes for `interact`, `attack`, `inspect` commands.
- An `advance` that arrives and is refused becomes a **success** carrying `Moved` + `TravelStopped(reason)` and no `TravelArrived`; the client already renders `TravelStopped` text.
- Conditions that change *during* travel (e.g. keeper turns friendly, channel opened by a ruling) are handled by change 1; change 2 only catches what is already true at departure.

### Fixture impact

Existing traces: **neutral**. The fixture has no `navigate`/`advance` rejection, and applying `Blocked` to the input state of all 10 `navigate` steps rejects none (5 are point-only, 5 target the ferryman before the rescue). All 10 `TravelArrived` steps succeed today and would be unchanged. Legacy archives have no navigation. Owner archives are unaffected (no schema/hash change; only future commands behave differently).

New coverage is required; the recipe above should become a new `wedge-*` trace when fixtures are next recaptured. Until the TS mirror exists this is an intentional TS/C# divergence, which the handoff says needs coordination: either mirror in `engine.ts` (`travel()` try/catch around the arrival `act`, plus the pre-check in the `navigate` branch) before recapture, or record it under the pending "C# as engine of record" decision.

### C# regression test

```csharp
{
    var s=World.Create("wedge",12345);
    Command Cmd(string type,string id,string? target=null,double? x=null,double? y=null)=>new Command{campaignId=s.campaignId,branchId=s.branchId,expectedRevision=s.revision,commandId=id,type=type,target=target,x=x,y=y};
    s=GameEngine.Resolve(s,Cmd("move","w0",x:4,y:7)).state;s=GameEngine.Resolve(s,Cmd("interact","w1","crate")).state;
    try{GameEngine.Resolve(s,Cmd("navigate","w2","crate"));throw new Exception("navigate to an emptied crate must be refused up front");}catch(GameError e)when(e.Message.StartsWith("The crate is empty")){}
    s=GameEngine.Resolve(s,Cmd("move","w3",x:3,y:9)).state;s=GameEngine.Resolve(s,Cmd("move","w4",x:2,y:10)).state;
    // Emulate a journey that became illegal after departure: start before the crate is empty, then empty it via the legacy path.
    var before=World.Create("wedge2",12345);
    before=GameEngine.Resolve(before,new Command{campaignId=before.campaignId,branchId=before.branchId,expectedRevision=before.revision,commandId="v0",type="move",x=2,y=10}).state;
    before=GameEngine.Resolve(before,new Command{campaignId=before.campaignId,branchId=before.branchId,expectedRevision=before.revision,commandId="v1",type="navigate",target="crate"}).state;
    before.inventory.Add("spade"); // condition changes mid-journey (stands in for a ruling/other effect)
    Resolution? last=null;int guard=0;
    while(before.navigation!=null&&guard++<10){last=GameEngine.Resolve(before,new Command{campaignId=before.campaignId,branchId=before.branchId,expectedRevision=before.revision,commandId=$"v{guard+1}",type="advance"});before=last.state;}
    if(before.navigation!=null)throw new Exception("Journey survived an illegal arrival");
    if(last==null||!last.events.Any(e=>e.type=="TravelStopped"&&e.text.StartsWith("The crate is empty"))||last.events.Any(e=>e.type=="TravelArrived"))throw new Exception("Illegal arrival must commit the step and stop with the act's reason");
    Console.WriteLine("PASS: illegal arrival stops the journey instead of wedging it.");
}
```

(The direct `before.inventory.Add("spade")` mutation is test-only; `Resolve` clones its input, so it is a legitimate way to stage the mid-journey condition without depending on the offline DM.)

## 3. F12 — Json.NET global defaults leak into hashing and (de)serialization

### Call sites that honour `JsonConvert.DefaultSettings` today

`JToken.FromObject(x)` / `JObject.FromObject(x)` and `token.ToObject<T>()` without a serializer argument call `JsonSerializer.CreateDefault()` internally, which applies `JsonConvert.DefaultSettings` if any assembly in the process sets it.

| File | Site |
| --- | --- |
| `Contracts.cs:44` | `Clone<T>` — `JToken.FromObject(value!).ToObject<T>()!` |
| `SaveJson.cs:41` | `Stringify` — `JToken.FromObject(value)` (**hash input**) |
| `SaveJson.cs:80,93,94` | `ReadState` shape samples — `JObject.FromObject(World.Create(...))`, `FromObject(new {…})`, `FromObject(new Proposal())` |
| `SaveJson.cs:106` | `ReadState` — `token.ToObject<State>()` |
| `CampaignStore.cs:17` | `Obj` — `JObject.FromObject(value)` (list rows, archive envelopes) |
| `CampaignStore.cs:59` | import — `SaveJson.Parse(...).ToObject<Command>()` |
| `Engine.cs:26` | `Emit` — `JObject.FromObject(data)` (**event payload, hashed via state.log**) |
| `Storage.cs:28` | `MemoryStorage.Import` — `ToObject<List<KeyValuePair<string,string>>>()` |
| `Visibility.cs:33,36,37` | `PublicScene` — three `JObject.FromObject` |

Not affected: `SaveJson.Parse` (explicit `JsonTextReader` settings + `JsonLoadSettings`), `Encode/Quote/Number` (hand-written), `JToken.DeepEquals`.

Consequence today: a Unity package or UI script that sets `JsonConvert.DefaultSettings` (snake/camel naming, `NullValueHandling.Ignore`, date handling) changes `Stringify(state)` and therefore every state hash → `"Save checksum failed"` on every head, and `ReadState` may silently drop or rename fields. Nothing in the repo sets it now; the risk is latent.

### Patch

Add one pinned serializer and route every call site through it. `JsonSerializer.Create(settings)` (not `CreateDefault`) ignores `DefaultSettings`.

```csharp
// SaveJson.cs
using Newtonsoft.Json.Serialization;
public static readonly JsonSerializer Serializer=JsonSerializer.Create(new JsonSerializerSettings{
    ContractResolver=new DefaultContractResolver(),          // field names exactly as declared; [JsonProperty]/[JsonIgnore] still honoured
    NullValueHandling=NullValueHandling.Include,              // explicit nulls stay (outcome, pending, navigation:null in legacy spellings)
    DefaultValueHandling=DefaultValueHandling.Include,        // zeros/false/empty strings stay
    DateParseHandling=DateParseHandling.None,                 // never reinterpret ISO-looking strings
    FloatParseHandling=FloatParseHandling.Double,
    FloatFormatHandling=FloatFormatHandling.String,           // only relevant for NaN/Infinity, which Number() already maps to null
    TypeNameHandling=TypeNameHandling.None,
    MetadataPropertyHandling=MetadataPropertyHandling.Ignore, // "$type"/"$id" keys in data are ordinary keys
    ReferenceLoopHandling=ReferenceLoopHandling.Error,
    MaxDepth=128,
    Culture=CultureInfo.InvariantCulture,
    Formatting=Formatting.None
});
public static JToken ToToken(object value)=>value is JToken t?t:JToken.FromObject(value,Serializer);
public static T FromToken<T>(JToken token)=>token.ToObject<T>(Serializer)!;
```

Replacements (mechanical):

```csharp
Contracts.cs      Clone<T>(T v)            => SaveJson.FromToken<T>(SaveJson.ToToken(v!));
SaveJson.cs:41    Stringify(object v)      => Encode(ToToken(v));
SaveJson.cs:80    JObject.FromObject(World.Create("shape",0))           => (JObject)ToToken(World.Create("shape",0))
SaveJson.cs:93/94 JObject.FromObject(new {...}) / new Proposal()        => (JObject)ToToken(...)
SaveJson.cs:106   token.ToObject<State>()! => FromToken<State>(token)
CampaignStore.cs  Obj(object v)            => (JObject)SaveJson.ToToken(v);   ToObject<Command>() => SaveJson.FromToken<Command>(...)
Engine.cs:26      JObject.FromObject(data) => (JObject)SaveJson.ToToken(data)
Storage.cs:28     ToObject<List<KeyValuePair<string,string>>>() => SaveJson.FromToken<List<KeyValuePair<string,string>>>(...)
Visibility.cs     three JObject.FromObject(...) => (JObject)SaveJson.ToToken(...)
```

The persistence package has no Json.NET call sites. The test runner's own `JObject.FromObject` calls are test-side and may stay, but the new test below must use `SaveJson.ToToken` on the "expected" side too, otherwise it would compare two poisoned values.

Expected fixture impact: **none**. With no `DefaultSettings` set, `JsonSerializer.Create(settings)` with these values produces the same tokens as `CreateDefault()` for this object model (all members are public fields with camelCase names, `[JsonProperty(NullValueHandling=Ignore)]` attributes are still applied by `DefaultContractResolver`). The C# suite (325 comparisons, hash cases, archive imports) is the check that this claim holds; any difference is a bug in the patch, not a reason to recapture.

Unity note: `com.unity.nuget.newtonsoft-json` 3.2.2 ships Json.NET 13.0.2; every API above exists there. `link.xml` already preserves Newtonsoft; `DefaultContractResolver` on IL2CPP uses reflection over public fields, which is already exercised today.

### Regression test

```csharp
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
```

`SnakeCaseNamingStrategy` is used because camelCase would leave the already-camelCase field names untouched and prove nothing. Before the patch this test fails at the first check (keys become `campaign_id`, nulls vanish). Run it before the legacy-archive section so a failure is attributed to F12, not to archive parity.

## 4. Fixture and archive implications

| Fix | `reference-v1.json` | `legacy-archives-v1.json` | Owner archives / migrated C# store (not opened) |
| --- | --- | --- | --- |
| F2 option B (recommended) | `publicScene.log` of 15 `queue-*` steps changes (one `DMInterrupted` line removed each). State, events, hashes unchanged. Requires TS mirror + deliberate recapture; diff is reviewable by eye. | Unaffected (empty queues). | Unaffected: no stored bytes change; only the projection shown to the player. |
| F2 option A (deferred) | Events/state/hashes of the 5 `queue-*` cases from the queueing step onward change → recapture with rationale. | Snapshots still validate; continued play diverges from TS. | Same as fixture: readable, but continuation semantics change. Defer to P2. |
| F7 | Neutral for all 325 steps (no `navigate`/`advance` rejections; pre-check rejects none of the 10 navigates). New `wedge-*` trace should be added at next recapture. | Unaffected (no navigation). | Unaffected. Any owner timeline currently wedged self-heals on its next `advance`. |
| F12 | None expected; the existing 325 comparisons, hash cases and archive imports are the proof. Any diff = patch bug. | Same. | Same. |

Recapture is therefore needed only for F2-B, and only after the TS mirror lands. F7 and F12 can ship first.

## 5. Commands to run inside the lease

Evidence directory: `var/qa/claude-p1-$(date +%Y%m%dT%H%M%S)/` (new directory per run; nothing else under `var/` is written).

```sh
mkdir -p "$EVIDENCE"
# 1. Baseline before any edit (proves the suite is green on the leased tree as received).
./tools/migration/check-csharp.sh 2>&1 | tee "$EVIDENCE/csharp-before.log"
# 2. Apply F12 (mechanical), then F7, then F2-B, running after each:
./tools/migration/check-csharp.sh 2>&1 | tee "$EVIDENCE/csharp-after-f12.log"
./tools/migration/check-csharp.sh 2>&1 | tee "$EVIDENCE/csharp-after-f7.log"
./tools/migration/check-csharp.sh 2>&1 | tee "$EVIDENCE/csharp-after-f2b.log"   # expected: exactly 15 publicScene mismatches in queue-* until recapture
# 3. Original prototype untouched by these edits, but rerun as the standing check:
npm run check 2>&1 | tee "$EVIDENCE/npm-check.log"
# 4. Record the diff for hand-back (paths only; no bulk staging).
git diff --no-index /dev/null packages/engine-csharp/Runtime/Engine.cs > /dev/null 2>&1 || true   # sources are untracked: capture with `diff -u` against a copy taken at lease start instead
```

Since the tree is untracked, copy the six leased files to `$EVIDENCE/before/` at lease start and produce `diff -u` outputs into `$EVIDENCE/patches/` for the hand-back. Expected results: after F12 and F7 the C# runner prints the same PASS lines as before plus the two new ones; after F2-B it fails 15 `queue-*.…publicScene.log` comparisons until the TS mirror and recapture are done, or the F2-B edit is held back until that window is agreed. Unity verification (`build-unity.sh verify`) remains Codex-only and should be run by Codex after hand-back.

Not run in this phase: `check-csharp.sh`, `dotnet`, Unity, `npm run check`.

## 6. Lease execution status (2026-09-14, 17:35 CEST)

**Applied under the P1 lease, unverified:** F12 (pinned `SaveJson.Serializer`, `ToToken`/`FromToken`, all twelve call sites routed through it) and F7 (`Blocked(action)` helper in `Engine.cs`, arrival `try/catch` in `Travel()`, `navigate` pre-check in `Run()`), plus the two regression tests in `tests/migration/CSharp/Program.cs` placed before the legacy-archive section. Diff: `git diff f3f3074 -- packages/engine-csharp packages/persistence-csharp tests/migration/CSharp` on the working tree (8 files, +102/−16). Claude's sandbox could not write the patch copy or logs under `var/qa/`, so `var/qa/claude-p1-20260914T164631/` holds only the empty directory; the working-tree diff against the baseline commit is the authoritative record.

**Held back:** F2 option B. It needs the TS mirror and a deliberate recapture of 15 `publicScene.log` expectations; requested as a separate window in `claude-status-01.md`.

**Verified (2026-09-14, run by the owner from their terminal because Claude's sandbox refuses dotnet):** `./tools/migration/check-csharp.sh` on the edited tree printed, in order:

```
PASS: 768 TS/C# RNG and d20 parity checks.
PASS: 15 TS/C# pathfinding and occlusion cases.
PASS: 325 complete TS/C# command, state, event, rejection and visibility comparisons across 40 traces.
PASS: memory atomic commands, retries, 120 restores, forks, archive roundtrip, replay, corruption and party isolation.
PASS: SQLite atomic commands, retries, 120 restores, forks, archive roundtrip, replay, corruption and party isolation.
PASS: SQLite disk reopen and failed transaction rollback.
PASS: serializer settings are pinned; global Json.NET defaults do not alter hashes, saves, events or projection.
PASS: illegal arrival stops the journey instead of wedging it; illegal destinations are refused up front.
PASS: 4 TS SQLite archives imported/replayed/retried/continued in C#, plus JS serializer edge cases.
```

The seven pre-existing lines are identical to Codex's 14:49 baseline (`var/qa/handoff-20260914/csharp.log`); the two new lines are the F12 and F7 regressions. Fixture impact as predicted: none. Legacy archive import, replay, retry and continuation unchanged. The patch is ready to commit once Git coordination allows; Unity verification (`build-unity.sh verify`) is Codex's to run after hand-back. The TS prototype was not touched, so `npm run check` is unaffected by these edits.

## 7. Mirror and deliberate recapture (2026-09-14, evening; window acknowledged by Codex)

Applied by Claude:

- `packages/scene/visibility.ts`: the public log omits `DMInterrupted` lines whose trigger is still in `interruption.queue` (F2 option B). `packages/engine-csharp/Runtime/Visibility.cs`: same filter, guarded on `trigger` being a string.
- `packages/rules/engine.ts`: `blocked()` helper, arrival `try/catch` in `travel()` catching only `GameError`, `navigate` pre-check (F7 mirror). The TS/C# divergence noted above no longer exists.
- `tests/core-fixes.test.ts` (new): TS regressions for F2 and F7. `tests/migration/CSharp/Program.cs`: F2 regression added after the F7 one.
- `tools/migration/capture-reference.ts`: per seed, `wedge-*` (navigate to an emptied crate is refused with the act's message; a legal navigate to the ferryman starts a journey; advance; stop) and `arrival-*` (crafted input with a journey toward the crate and a spade already carried; the arrival step commits `Moved` + `TravelStopped`, then idle advances).

Verification run by Claude (allowed in its sandbox): `npm run check` strict typecheck, browser syntax and **57 tests passed** (55 + the two new). `npm run test:http` passed on loopback 3211 with a temporary store.

Recapture: `node tools/migration/capture-reference.ts`. `legacy-archives-v1.json` untouched (SHA-256 `77f8462a…7a0ec` before and after).

| | Before | After |
| --- | --- | --- |
| `reference-v1.json` SHA-256 | `3f60af7e6925f8d8717bf59216d73b98c72cbfe3bdc26fd7fc20841b21501a35` | `552ba4c6c2b1dfcaa5fac48282c9b0eeab9256d20a6b64e6af5002fcd5a5436d` |
| cases / steps | 40 / 325 | 50 / 370 |

Enumerated differences (script compared `random`, `geometry`, every case input, command, error, result and public scene): `random` and `geometry` identical; **all 325 pre-existing commands, results (state and events) and rejections identical**; exactly **15 `publicScene` changes**, all in `queue-{0,1,2,42,4294967295}` steps 0–2, each removing one `DMInterrupted` line whose text begins "“You there—please!” A hand rises…" (trigger `ferryman-call`, queued behind `rising-water` in those traces); no other key of any public scene changed. New cases: 5 × `wedge-*` (step 0 rejected "The crate is empty; you already have its supplies.", steps 1–2 `Moved`, step 3 `TravelStopped`) and 5 × `arrival-*` (steps 0–2 `Moved`, step 3 `Moved`+`TravelStopped`, step 4 an idle advance with no events). A copy of the pre-recapture fixture is in Claude's session scratch; the before-hash above is the durable reference.

**C# verification (Codex run R1, 2026-09-14 19:46, exit 0, log `var/qa/codex-r1-20260914.log`):** ten PASS lines exactly as expected, including "370 complete TS/C# command, state, event, rejection and visibility comparisons across 50 traces" and "queued interruption text is hidden until delivery." Both runtimes agree on every step of the recaptured fixture, so the divergences opened by the C#-first F7 patch are closed. F2, F7 and F12 are complete in both runtimes; Unity verification (R2) and the Mac build/smoke (R3) follow, then the patch and fixture can be committed when the owner asks.
