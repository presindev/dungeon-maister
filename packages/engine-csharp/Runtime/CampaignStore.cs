#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using static DungeonMaister.Engine.Contracts;

namespace DungeonMaister.Engine
{
    public sealed class CampaignStore : IDisposable
    {
        readonly IAtomicStorage db;readonly IDMAdapter dm;
        public CampaignStore(IAtomicStorage database,IDMAdapter? adapter=null){db=database;dm=adapter??new OfflineDM();}
        static string Head(string campaign,string branch)=>$"h/{campaign}/{branch}";
        static string RecordPrefix(string campaign,string branch)=>$"r/{campaign}/{branch}/";
        static string CheckpointPrefix(string campaign)=>$"c/{campaign}/";
        static string JobPrefix(string campaign,string branch)=>$"j/{campaign}/{branch}/";
        static JObject Obj(object value)=>(JObject)SaveJson.ToToken(value);
        // DM job records live beside the head (design §2.2); they are not part of State, so state hashes are unaffected.
        DMJob? ReadJob(string campaign,string branch,string jobId){var raw=db.Get(JobPrefix(campaign,branch)+jobId);return raw==null?null:SaveJson.FromToken<DMJob>(SaveJson.Parse(raw));}
        void WriteJob(DMJob job)=>db.Put(JobPrefix(job.campaignId,job.branchId)+job.jobId,SaveJson.Stringify(job));
        public List<DMJob> Jobs(string campaign,string branch)=>db.Scan(JobPrefix(campaign,branch)).Select(entry=>SaveJson.FromToken<DMJob>(SaveJson.Parse(entry.Value))).ToList();
        /// <summary>The pending job on a branch, if any; hosts resume it after a reload when its revision still matches the head.</summary>
        public DMJob? OpenJob(string campaign,string branch)=>Jobs(campaign,branch).FirstOrDefault(j=>j.status=="pending");
        static string Id()=>Guid.NewGuid().ToString();
        void Write(State state){var json=SaveJson.Stringify(state);db.Put(Head(state.campaignId,state.branchId),SaveJson.Stringify(new {state=json,hash=SaveJson.HashText(json)}));}
        static State CheckedState(JToken row,string error="Save checksum failed. Restore an intact checkpoint or import an export."){
            var raw=(string?)row["state"];Require(raw!=null&&SaveJson.HashText(raw)==(string?)row["hash"],error,409);return SaveJson.ReadState(SaveJson.Parse(raw!));
        }
        public State Read(string campaign,string branch){Identity(campaign,"campaignId");Identity(branch,"branchId");var row=db.Get(Head(campaign,branch));Require(row!=null,"Save not found.",404);return CheckedState(SaveJson.Parse(row!));}
        public JArray List(){var rows=new JArray();foreach(var entry in db.Scan("h/").Reverse()){
            try{var row=SaveJson.Parse(entry.Value);var s=SaveJson.ReadState(SaveJson.Parse((string)row["state"]!));rows.Add(Obj(new {s.campaignId,s.branchId,s.title,hero=s.player.name,s.revision,s.clock,s.outcome,corrupt=SaveJson.HashText((string)row["state"]!)!=(string?)row["hash"]}));}catch{rows.Add(new JObject{["corrupt"]=true});}
        }return rows;}
        public State Create(CampaignOptions? options=null,uint? seed=null){var state=World.Create(Id(),seed??BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(),0),options);ValidateState(state);return db.Transaction(()=>{Write(state);AddCheckpoint(state,"Arrival");return Clone(state);});}
        public State Command(Command command){ValidateCommand(command);return db.Transaction(()=>{
            string key=RecordPrefix(command.campaignId,command.branchId)+command.commandId;string? old=db.Get(key);string request=SaveJson.Stringify(command);
            if(old!=null){var record=SaveJson.Parse(old);Require(JToken.DeepEquals(SaveJson.Parse((string)record["request"]!),SaveJson.Parse(request)),"Command ID reused for different input.",409);return CheckedState(record,"Committed result checksum failed.");}
            var priorRaw=db.Get(Head(command.campaignId,command.branchId));Require(priorRaw!=null,"Save not found.",404);var prior=SaveJson.Parse(priorRaw!);var state=CheckedState(prior);
            DMJob? job=null;
            if(command.type=="createJob"){
                job=OpenJob(command.campaignId,command.branchId);
                // A pending job the player has already moved past is reconciled as stale here rather than blocking new words.
                if(job!=null&&job.createdAtRevision!=state.revision){job.status="stale";job.statusRevision=state.revision;WriteJob(job);job=null;}
            }else if(OneOf(command.type,"applyProposal","cancelJob")){job=ReadJob(command.campaignId,command.branchId,command.jobId!);Require(job!=null,"Unknown DM job.",404);}
            var result=GameEngine.Resolve(state,command,dm,job);string json=SaveJson.Stringify(result.state);
            db.Put(key,SaveJson.Stringify(new {revision=result.state.revision,command=command.commandId,request,events=SaveJson.Stringify(result.events),state=json,hash=SaveJson.HashText(json),previous_hash=(string)prior["hash"]!}));Write(result.state);
            if(result.job!=null)WriteJob(result.job);return result.state;
        });}
        JObject AddCheckpoint(State state,string name){Text(name,80,"checkpoint name");Require(name.Trim().Length>0,"Name the checkpoint (1–80 characters).");string id=Id(),json=SaveJson.Stringify(state);db.Put(CheckpointPrefix(state.campaignId)+id,SaveJson.Stringify(new {id,branch=state.branchId,name=name.Trim(),state=json,hash=SaveJson.HashText(json)}));return Obj(new {id,name=name.Trim(),state.revision});}
        public JObject Checkpoint(string campaign,string branch,string name)=>db.Transaction(()=>AddCheckpoint(Read(campaign,branch),name));
        public JArray Checkpoints(string campaign)=>new JArray(db.Scan(CheckpointPrefix(campaign)).Reverse().Select(entry=>{var cp=SaveJson.Parse(entry.Value);return new JObject{["id"]=cp["id"],["branch"]=cp["branch"],["name"]=cp["name"]};}));
        static string CheckpointIdentity(State input){var s=Clone(input);s.branchId="checkpoint";s.revision=0;if(s.interruption.pending?.proposal!=null)s.interruption.pending.proposal.branchId="checkpoint";return SaveJson.Hash(s);}
        public State Restore(string campaign,string checkpoint)=>db.Transaction(()=>{
            string? row=db.Get(CheckpointPrefix(campaign)+checkpoint);Require(row!=null,"Checkpoint not found.",404);var cp=SaveJson.Parse(row!);var state=CheckedState(cp,"Checkpoint checksum failed.");string desired=CheckpointIdentity(state);
            foreach(var candidate in db.Scan($"h/{campaign}/").Reverse()){try{var head=CheckedState(SaveJson.Parse(candidate.Value));if(CheckpointIdentity(head)==desired)return head;}catch(Exception e)when(e is GameError||e is Newtonsoft.Json.JsonException){}}
            state.branchId=Id();if(state.interruption.pending?.proposal!=null)state.interruption.pending.proposal.branchId=state.branchId;
            // Pending jobs are future work and follow the fork (rebound to the new branch); resolved jobs are history and stay behind.
            foreach(var job in Jobs(campaign,(string)cp["branch"]!).Where(j=>j.status=="pending")){job.branchId=state.branchId;WriteJob(job);}
            Write(state);AddCheckpoint(state,"Fork: "+System.Text.RegularExpressions.Regex.Replace((string)cp["name"]!,"^(?:Fork: )+",""));return state;
        });
        public JObject DeleteParty(string campaign){Identity(campaign,"campaignId");return db.Transaction(()=>{int branches=db.Scan($"h/{campaign}/").Count;foreach(var prefix in new[]{$"h/{campaign}/",$"r/{campaign}/",CheckpointPrefix(campaign),$"j/{campaign}/"})foreach(var row in db.Scan(prefix))db.Delete(row.Key);return Obj(new {deleted=true,campaignId=campaign,branches});});}
        public JObject Export(string campaign,string branch)=>db.Transaction(()=>ExportSnapshot(campaign,branch));
        JObject ExportSnapshot(string campaign,string branch){
            Read(campaign,branch);var head=SaveJson.Parse(db.Get(Head(campaign,branch))!);
            var records=new JArray(db.Scan(RecordPrefix(campaign,branch)).Select(r=>SaveJson.Parse(r.Value)).OrderBy(r=>(long)r["revision"]!));
            var checkpoints=new JArray(db.Scan(CheckpointPrefix(campaign)).Select(r=>SaveJson.Parse(r.Value)).Where(r=>(string?)r["branch"]==branch).Select(cp=>new JObject{["name"]=cp["name"],["state"]=cp["state"],["hash"]=cp["hash"]}));
            var payload=new JObject{["version"]=Contracts.Version,["rulepack"]=Rulepack,["state"]=SaveJson.Parse((string)head["state"]!),["records"]=records,["checkpoints"]=checkpoints};
            // Additive: archives without jobs keep the legacy shape byte-for-byte; older readers ignore the key (owner decision D4, 2026-09-14).
            var jobs=new JArray(db.Scan(JobPrefix(campaign,branch)).Select(r=>SaveJson.Parse(r.Value)));if(jobs.Count>0)payload["jobs"]=jobs;
            return new JObject{["payload"]=payload,["checksum"]=SaveJson.Hash(payload)};
        }
        public State Import(string json)=>Import(SaveJson.Parse(json));
        public State Import(JToken archive){
            var payload=archive["payload"];Require(payload is JObject&&SaveJson.Hash(payload)==(string?)archive["checksum"],"Archive checksum failed.");
            Require((string?)payload!["version"]==Contracts.Version&&(string?)payload["rulepack"]==Rulepack,"Unsupported archive version.");
            var state=SaveJson.ReadState(payload["state"]!);Require(payload["records"] is JArray&&payload["checkpoints"] is JArray,"Archive records missing.");var records=(JArray)payload["records"]!;var checkpoints=(JArray)payload["checkpoints"]!;
            JToken? previous=null;var commandIds=new HashSet<string>();
            foreach(var record in records){var current=CheckedState(record,"Invalid archived commit.");Require(current.revision==(long?)record["revision"]&&current.campaignId==state.campaignId&&current.branchId==state.branchId,"Invalid archived commit.");
                var request=SaveJson.FromToken<Command>(SaveJson.Parse((string)record["request"]!));ValidateCommand(request);Require(request.commandId==(string?)record["command"]&&request.campaignId==state.campaignId&&request.branchId==state.branchId&&request.expectedRevision+1==current.revision&&commandIds.Add(request.commandId),"Invalid archived request.");Require(SaveJson.Parse((string)record["events"]!) is JArray,"Invalid archived events.");
                if(previous!=null)Require((string?)record["previous_hash"]==(string?)previous["hash"]&&(long)record["revision"]! ==(long)previous["revision"]!+1,"Broken event history.");previous=record;
            }
            foreach(var cp in checkpoints){var point=CheckedState(cp,"Invalid checkpoint in archive.");Require(point.campaignId==state.campaignId&&point.branchId==state.branchId,"Invalid checkpoint in archive.");Text((string?)cp["name"],80,"checkpoint name");}
            Require(checkpoints.Count>0,"Archive lacks a branch root checkpoint.");var root=CheckedState(checkpoints[0]);
            if(records.Count>0){Require((string?)records[0]["previous_hash"]==(string?)checkpoints[0]["hash"]&&(long)records[0]["revision"]! ==root.revision+1,"Invalid branch root.");Require((string?)previous!["hash"]==SaveJson.Hash(payload["state"]!),"Archive head does not match history.");}
            else Require((string?)checkpoints[0]["hash"]==SaveJson.Hash(payload["state"]!),"Archive state differs from its root.");
            Require(payload["jobs"]==null||payload["jobs"] is JArray,"Invalid archived DM jobs.");var jobs=payload["jobs"] as JArray;
            if(jobs!=null)foreach(var t in jobs){var j=SaveJson.FromToken<DMJob>(t);Identity(j.jobId,"jobId");Require(j.campaignId==state.campaignId&&j.branchId==state.branchId&&JobStatuses.Contains(j.status)&&JobKinds.Contains(j.kind),"Invalid archived DM job.");}
            return db.Transaction(()=>{
                Require(db.Get(Head(state.campaignId,state.branchId))==null,"This timeline already exists. Import into a fresh save directory to avoid overwriting it.",409);
                // Keep legacy bytes/hashes; new commits chain from this exact imported head.
                db.Put(Head(state.campaignId,state.branchId),SaveJson.Stringify(new {state=SaveJson.Stringify(payload["state"]!),hash=SaveJson.Hash(payload["state"]!)}));
                foreach(var r in records)db.Put(RecordPrefix(state.campaignId,state.branchId)+(string)r["command"]!,SaveJson.Stringify(r));
                foreach(var cp in checkpoints){string id=Id();db.Put(CheckpointPrefix(state.campaignId)+id,SaveJson.Stringify(new {id,branch=state.branchId,name=(string)cp["name"]!,state=(string)cp["state"]!,hash=(string)cp["hash"]!}));}
                if(jobs!=null)foreach(var t in jobs)db.Put(JobPrefix(state.campaignId,state.branchId)+(string)t["jobId"]!,SaveJson.Stringify(t));
                return state;
            });
        }
        public State Replay(string campaign,string branch){var payload=Export(campaign,branch)["payload"]!;var checkpoints=(JArray)payload["checkpoints"]!;Require(checkpoints.Count>0,"Archive lacks a branch root checkpoint.");string hash=(string)checkpoints[0]["hash"]!;State state=CheckedState(checkpoints[0]);foreach(var record in payload["records"]!){Require(hash==(string?)record["previous_hash"],"Replay chain mismatch.");state=CheckedState(record,"Replay state mismatch.");hash=(string)record["hash"]!;}Require(hash==SaveJson.Hash(payload["state"]!),"Replay head mismatch.");return state;}
        public void Dispose()=>db.Dispose();
    }
}
