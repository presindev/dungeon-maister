using System;
using System.IO;
using System.Linq;
using DungeonMaister.Engine;
using DungeonMaister.Persistence;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static class UnityVerification
{
    static void Same(JToken expected,JToken actual,string path)
    {
        if(expected is JObject eo&&actual is JObject ao){
            var ep=eo.Properties().Where(p=>p.Name!="navigation"||p.Value.Type!=JTokenType.Null).Select(p=>p.Name).OrderBy(p=>p).ToArray();
            var ap=ao.Properties().Where(p=>p.Name!="navigation"||p.Value.Type!=JTokenType.Null).Select(p=>p.Name).OrderBy(p=>p).ToArray();
            if(!ep.SequenceEqual(ap))throw new Exception("Keys differ: "+path);foreach(var key in ep)Same(eo[key],ao[key],path+"."+key);return;
        }
        if(expected is JArray ea&&actual is JArray aa){if(ea.Count!=aa.Count)throw new Exception("Count differs: "+path);for(int i=0;i<ea.Count;i++)Same(ea[i],aa[i],path+"["+i+"]");return;}
        bool Number(JToken t)=>t.Type==JTokenType.Integer||t.Type==JTokenType.Float;
        if(Number(expected)&&Number(actual)&&((double)expected==(double)actual||(path.Contains(".light[")&&Math.Abs((double)expected-(double)actual)<1e-12)))return;
        if(!JToken.DeepEquals(expected,actual))throw new Exception($"Mismatch {path}: {expected} != {actual}");
    }
    public static void Run()
    {
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        var fixtures=SaveJson.Parse(File.ReadAllText(Path.Combine(root,"tests/migration/reference-v1.json")));
        int commands=0;
        foreach(var trace in fixtures["cases"]){
            var state=SaveJson.ReadState(trace["input"]);
            foreach(var step in trace["steps"]){
                var command=step["command"].ToObject<Command>();var before=JObject.FromObject(state);DungeonMaister.Engine.Resolution result=null;GameError error=null;
                try{result=GameEngine.Resolve(state,command);}catch(GameError e){error=e;}
                Same(before,JObject.FromObject(state),"immutability");
                if(step["error"]!=null){if(error==null)throw new Exception("Expected rejection");Same(step["error"],JObject.FromObject(new {message=error.Message,status=error.Status}),"error");}
                else {if(error!=null)throw error;Same(step["result"],JObject.FromObject(result),"result");Same(step["publicScene"],Visibility.PublicScene(result.state),"projection");state=result.state;}
                commands++;
            }
        }
        var legacy=SaveJson.Parse(File.ReadAllText(Path.Combine(root,"tests/migration/legacy-archives-v1.json")));
        foreach(var entry in legacy["hashCases"])if(SaveJson.Hash(entry["value"])!=(string)entry["hash"])throw new Exception("Unity legacy JSON hash mismatch");
        string temporary=Path.Combine(Path.GetTempPath(),"dm-unity-check-"+Guid.NewGuid());Directory.CreateDirectory(temporary);
        try{
            using(var store=new CampaignStore(new SqliteStorage(Path.Combine(temporary,"save.sqlite"))))foreach(var archive in legacy["archives"]){
                var state=store.Import(archive);Same(archive["payload"]["state"],JObject.FromObject(store.Replay(state.campaignId,state.branchId)),"legacy replay");
                var next=store.Command(new Command{campaignId=state.campaignId,branchId=state.branchId,expectedRevision=state.revision,commandId="unity-continued",type="acceptRuling"});
                using(var copy=new CampaignStore(new MemoryStorage()))Same(JObject.FromObject(next),JObject.FromObject(copy.Import(store.Export(next.campaignId,next.branchId))),"Unity continued archive");
            }
            VerifyArchiveFiles(temporary);
        }finally{Directory.Delete(temporary,true);}
        VerifyQueuedScope();
        VerifyJobHost();
        Debug.Log($"MIGRATION_UNITY_PASS: {commands} command/state/event/projection comparisons, legacy hash cases and 4 SQLite archive continuations.");
    }
    static void VerifyJobHost()
    {
        var host=new GameObject("Job host regression");host.SetActive(false);
        using(var store=new CampaignStore(new MemoryStorage()))try{
            var session=host.AddComponent<DungeonMaister.UnityGame.GameSession>();session.Initialize(store);session.UseJobs=true;
            session.Create("Job party","","","marsh-v1");session.Send("move",x:4,y:7);
            long revision=(long)session.Scene["revision"];
            session.Say("I take the rope","dm");
            if(!session.JobOpen||!session.SubmissionPending||(long)session.Scene["revision"]!=revision+1)throw new Exception("Say did not open a job");
            session.Send("ui",draft:"typing while the DM thinks");
            if((long)session.Scene["revision"]!=revision+1)throw new Exception("A draft flush advanced the revision while a job was open");
            session.Step();
            if(session.JobOpen||session.SubmissionPending||session.LastJobStatus!="applied"||session.Scene["inventory"].Count()!=3)throw new Exception($"Job host did not apply the offline answer: {session.LastJobStatus} {session.Error}");
            session.Say("I take the rope again","dm");session.Send("stop");session.Step();
            if(session.JobOpen||session.SubmissionPending||session.LastJobStatus!="dropped")throw new Exception("A moved-past job must be dropped by the host, not applied");
            session.Say("I take the bell","dm");session.Step();
            if(session.LastJobStatus!="rejected"||session.Error.Length>0)throw new Exception("An illegal proposal must be recorded as rejected without a session error: "+session.Error);
            string campaign=(string)session.Scene["campaignId"],branch=(string)session.Scene["branchId"];
            var jobs=store.Jobs(campaign,branch);
            if(jobs.Count!=3||jobs.Count(j=>j.status=="applied")!=1||jobs.Count(j=>j.status=="stale")!=1||jobs.Count(j=>j.status=="rejected")!=1)throw new Exception("Job records: "+string.Join(",",jobs.Select(j=>j.status)));
            Debug.Log("MIGRATION_JOBS_PASS: the session runs DM jobs through the offline adapter; drafts wait, moved-past jobs are dropped and reconciled, refusals are recorded.");
        }finally{UnityEngine.Object.DestroyImmediate(host);}
    }
    static void VerifyArchiveFiles(string directory)
    {
        string json="{\"name\":\"Rowan — río 🌙\"}";
        string first=DungeonMaister.UnityGame.ArchiveFiles.Write(directory,json);
        string second=DungeonMaister.UnityGame.ArchiveFiles.Write(directory,json);
        if(first==second||DungeonMaister.UnityGame.ArchiveFiles.Read(first)!=json||DungeonMaister.UnityGame.ArchiveFiles.Read(second)!=json)throw new Exception("Archive file roundtrip/uniqueness failed");
        string large=Path.Combine(directory,"oversize.json");using(var file=File.Create(large))file.SetLength(DungeonMaister.UnityGame.ArchiveFiles.MaximumBytes+1);
        bool refused=false;try{DungeonMaister.UnityGame.ArchiveFiles.Read(large);}catch(IOException){refused=true;}
        if(!refused)throw new Exception("Oversized file import accepted");
        Debug.Log("MIGRATION_FILE_PASS: Unicode file roundtrip, unique exports and import size boundary.");
    }
    static void VerifyQueuedScope()
    {
        var host=new GameObject("Scope regression");host.SetActive(false);
        using(var store=new CampaignStore(new MemoryStorage()))try{
            var session=host.AddComponent<DungeonMaister.UnityGame.GameSession>();session.Initialize(store);
            session.Create("First party","","","marsh-v1");
            var other=store.Create(new CampaignOptions{name="Other party"});
            var before=SaveJson.Stringify(store.Export(other.campaignId,other.branchId));
            var type=typeof(DungeonMaister.UnityGame.GameSession);
            string firstBefore=session.Export();session.StopTravel();if(session.Export()!=firstBefore)throw new Exception("Idle cancellation altered the timeline");
            type.GetProperty("Busy").SetValue(session,true);
            session.Send("navigate",x:6,y:7);session.StopTravel();
            var pending=(System.Collections.Generic.Queue<Func<object>>)type.GetField("queued",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(session);
            pending.Dequeue()();if(session.Scene["navigation"]?.Type!=JTokenType.Object)throw new Exception("Queued navigation did not start");
            pending.Dequeue()();if(session.Scene["navigation"]?.Type==JTokenType.Object)throw new Exception("Cancellation missed a queued journey");
            Debug.Log("MIGRATION_CANCEL_PASS: idle cancellation is inert; queued navigation is stopped.");
            session.Load(other.campaignId,other.branchId);
            session.Send("ui",draft:"Must remain with first party");
            var queue=(System.Collections.Generic.Queue<Func<object>>)type.GetField("queued",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(session);
            queue.Dequeue()(); // Earlier queued timeline switch completes first.
            bool rejected=false;
            try{queue.Dequeue()();}catch(GameError e){rejected=e.Status==409;}
            if(!rejected)throw new Exception("A queued command crossed timeline scope");
            if(before!=SaveJson.Stringify(store.Export(other.campaignId,other.branchId)))throw new Exception("Queued command changed another party");
            string exported=null;
            var export=session.ExportCommitted(value=>exported=value);
            if(!export.MoveNext()||exported!=null)throw new Exception("Archive exposed before pending save completed");
            type.GetProperty("Busy").SetValue(session,false);
            if(export.MoveNext()||exported!=before)throw new Exception("Committed archive was not delivered after saving");
            Debug.Log("MIGRATION_EXPORT_PASS: archive waits for pending save completion.");
            Debug.Log("MIGRATION_SCOPE_PASS: delayed command cannot cross a queued timeline switch.");
        }finally{UnityEngine.Object.DestroyImmediate(host);}
    }

}
