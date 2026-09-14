using System;
using System.IO;
using System.Collections.Generic;
using DungeonMaister.Engine;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using DungeonMaister.Persistence;
#endif

namespace DungeonMaister.UnityGame
{
    // Presentation receives only the allowlisted projection, never the authoritative state.
    public sealed class GameSession : MonoBehaviour
    {
        CampaignStore store;State current; readonly Queue<Func<object>> queued=new Queue<Func<object>>();
        public JObject Scene {get;private set;}
        public string Error {get;private set;}="";
        public event Action Changed;
        public bool Ready=>store!=null;
        public bool Busy {get;private set;}
        public bool SubmissionPending {get;private set;}
        public string LastUtteranceId {get;private set;}="";
        public string LastUtteranceText {get;private set;}="";
        public string ExportedArchive {get;private set;}="";
        // Asynchronous DM jobs (docs/design/proposals-claude-01.md §6). The composer keeps the legacy synchronous
        // utterance path until UseJobs is on; --dm-jobs or DM_UNITY_JOBS=1 enables it for smokes and playtests.
        public bool UseJobs {get;set;}
        public bool JobOpen {get;private set;}
        public string LastJobStatus {get;private set;}="";
        public IDMAdapterAsync Adapter {get;set;}=new OfflineAsyncAdapter();
        public float AdapterTimeoutSeconds {get;set;}=20f;
        sealed class JobCall{public string campaign="",branch="",jobId="",text="";public int phase;public DMResult answer;public string error="";public float deadline;}
        JobCall call;bool resumeCheck;
        void Awake(){
            UseJobs=Array.IndexOf(Environment.GetCommandLineArgs(),"--dm-jobs")>=0||Environment.GetEnvironmentVariable("DM_UNITY_JOBS")=="1";
#if UNITY_WEBGL && !UNITY_EDITOR
            gameObject.AddComponent<BrowserPersistence>().Initialize(this);
#else
            try{string directory=Environment.GetEnvironmentVariable("DM_UNITY_SAVE_DIR");if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dm-smoke")>=0&&string.IsNullOrEmpty(directory))throw new InvalidOperationException("Runtime smoke requires a separate DM_UNITY_SAVE_DIR.");if(string.IsNullOrEmpty(directory))directory=Path.Combine(Application.persistentDataPath,"campaigns-v1");Directory.CreateDirectory(directory);Initialize(new CampaignStore(new SqliteStorage(Path.Combine(directory,"campaigns.sqlite"))));}catch(Exception e){Failure(e);}
#endif
        }
        public void Initialize(CampaignStore repository){store=repository;Changed?.Invoke();}
        public JArray Parties()=>store?.List()??new JArray();
        public JArray Checkpoints()=>current==null?new JArray():store.Checkpoints(current.campaignId);
        public void Create(string name,string premise,string tone,string pack)=>Commit(()=>store.Create(new CampaignOptions{name=name,premise=premise,tone=tone,pack=pack}));
        public void Load(string campaign,string branch)=>Commit(()=>store.Read(campaign,branch));
        public void Shelf()=>Mutate(()=>{current=null;Scene=null;return null;});
        public void Send(string type,string target=null,double? x=null,double? y=null,string text=null,string draft=null,string addressee=null,string action=null){
            if(current==null)return;
            if(type=="ui"&&JobOpen)return; // owner decision D3: a draft flush must not advance the revision while the DM is answering
            if(type=="utterance"){if(SubmissionPending)return;SubmissionPending=true;}
            string campaign=current.campaignId,branch=current.branchId;
            string id=Guid.NewGuid().ToString();Commit(()=>{RequireScope(campaign,branch);var result=store.Command(new Command{campaignId=current.campaignId,branchId=current.branchId,expectedRevision=current.revision,commandId=id,type=type,target=target,x=x,y=y,text=text,draft=draft,addressee=addressee,action=action});if(type=="utterance"){LastUtteranceId=id;LastUtteranceText=text;}return result;});
        }
        public void StopTravel(){
            if(current==null)return;string campaign=current.campaignId,branch=current.branchId,id=Guid.NewGuid().ToString();
            Commit(()=>{RequireScope(campaign,branch);return current.navigation==null?current:store.Command(new Command{campaignId=campaign,branchId=branch,expectedRevision=current.revision,commandId=id,type="stop"});});
        }
        /// <summary>Player speech through the job pipeline: createJob now, adapter call outside any transaction, applyProposal or cancelJob later (see Step).</summary>
        public void Say(string text,string addressee){
            if(current==null||SubmissionPending||string.IsNullOrWhiteSpace(text))return;SubmissionPending=true;
            string campaign=current.campaignId,branch=current.branchId,jobId=Guid.NewGuid().ToString(),id=Guid.NewGuid().ToString();
            Commit(()=>{RequireScope(campaign,branch);var result=store.Command(new Command{campaignId=campaign,branchId=branch,expectedRevision=current.revision,commandId=id,type="createJob",jobId=jobId,kind="interpretUtterance",text=text,addressee=addressee});JobOpen=true;LastJobStatus="pending";call=new JobCall{campaign=campaign,branch=branch,jobId=jobId,text=text};return result;});
        }
        void Update()=>Step();
        /// <summary>
        /// Advances the open DM job by one phase. Safe to call every frame and by hand in editor checks: verifies the job is
        /// still the head's pending job, rebuilds the view from the head and checks its recorded hash, calls the adapter
        /// outside any transaction, then commits applyProposal (answer) or cancelJob (failure or timeout). A job whose
        /// revision the player has moved past is dropped here and reconciled as stale by the store on the next job.
        /// </summary>
        public void Step(){
            if(!Ready||Busy||queued.Count>0)return;
            if(call==null){if(resumeCheck){resumeCheck=false;ResumeOpenJob();}return;}
            var c=call;
            switch(c.phase){
                case 0:{
                    if(current==null||current.campaignId!=c.campaign||current.branchId!=c.branch){Drop("The timeline changed; the DM’s pending answer stays with its own timeline.");return;}
                    var job=store.OpenJob(c.campaign,c.branch);
                    if(job==null||job.jobId!=c.jobId||job.createdAtRevision!=current.revision){Drop("");return;}
                    var view=DMView.Build(current);
                    if(DMView.Hash(view)!=job.input.viewHash){c.error="The recorded DM view no longer matches the head.";c.phase=3;Step();return;}
                    if(Adapter==null||Adapter.Paid){c.error="Paid DM adapters are not enabled.";c.phase=3;Step();return;}
                    c.phase=1;c.deadline=Time.realtimeSinceStartup+AdapterTimeoutSeconds;
                    try{Adapter.Interpret(view,job,r=>{if(c.phase==1){c.answer=r;c.phase=2;}},e=>{if(c.phase==1){c.error=e.Message;c.phase=3;}});}
                    catch(Exception e){c.error=e.Message;c.phase=3;}
                    if(c.phase!=1)Step();return;}
                case 1:if(Time.realtimeSinceStartup>c.deadline){c.error="The DM did not answer in time.";c.phase=3;Step();}return;
                case 2:{call=null;string id=Guid.NewGuid().ToString();var provenance=(JObject)SaveJson.ToToken(new DMProvenance{adapterId=Adapter.Id});
                    Commit(()=>{RequireScope(c.campaign,c.branch);var result=store.Command(new Command{campaignId=c.campaign,branchId=c.branch,expectedRevision=current.revision,commandId=id,type="applyProposal",jobId=c.jobId,result=(JObject)SaveJson.ToToken(c.answer),provenance=provenance});Finish(c);return result;});return;}
                default:{call=null;string id=Guid.NewGuid().ToString();
                    Commit(()=>{RequireScope(c.campaign,c.branch);var result=store.Command(new Command{campaignId=c.campaign,branchId=c.branch,expectedRevision=current.revision,commandId=id,type="cancelJob",jobId=c.jobId,reason="adapterFailed"});Finish(c);return result;});return;}
            }
        }
        void Finish(JobCall c){LastUtteranceId=c.jobId;LastUtteranceText=c.text;JobOpen=false;LastJobStatus=store.Jobs(c.campaign,c.branch).Find(j=>j.jobId==c.jobId)?.status??"";}
        void Drop(string message){call=null;JobOpen=false;SubmissionPending=false;LastJobStatus="dropped";if(message.Length>0)Error=message;Changed?.Invoke();}
        // After a load or timeline change, a pending job that still matches the head is resumed with the same jobId (design §2.5).
        void ResumeOpenJob(){
            if(!UseJobs||current==null)return;var job=store.OpenJob(current.campaignId,current.branchId);
            if(job==null||job.createdAtRevision!=current.revision)return;
            call=new JobCall{campaign=current.campaignId,branch=current.branchId,jobId=job.jobId,text=job.input.utterance??""};JobOpen=true;SubmissionPending=true;LastJobStatus="pending";
        }
        public void Checkpoint(string name){if(current==null)return;string campaign=current.campaignId,branch=current.branchId;Mutate(()=>{RequireScope(campaign,branch);return store.Checkpoint(campaign,branch,name);});}
        public void Restore(string id){if(current==null)return;string campaign=current.campaignId,branch=current.branchId;Commit(()=>{RequireScope(campaign,branch);return store.Restore(campaign,id);});}
        public void Delete(string campaign)=>Mutate(()=>store.DeleteParty(campaign));
        public void Import(string json)=>Commit(()=>store.Import(json));
        public string Export(){if(current==null)return "";try{if(Busy||queued.Count>0)throw new GameError("Wait for the current save to finish before exporting.",409);ExportedArchive=SaveJson.Stringify(store.Export(current.campaignId,current.branchId));return ExportedArchive;}catch(Exception e){Failure(e);return "";}}
        public System.Collections.IEnumerator ExportCommitted(Action<string> ready){
            if(current==null)yield break;
            string campaign=current.campaignId,branch=current.branchId;
            while(Busy||queued.Count>0)yield return null;
            try{RequireScope(campaign,branch);}catch(Exception e){Failure(e);yield break;}
            string archive=Export();if(archive.Length>0)ready(archive);
        }
        public void ClearError(){Error="";Changed?.Invoke();}
        void RequireScope(string campaign,string branch){if(current==null||current.campaignId!=campaign||current.branchId!=branch)throw new GameError("The active timeline changed. Try the action again in the intended timeline.",409);}
        void Commit(Func<State> operation)=>Mutate(()=>{current=operation();Scene=Visibility.PublicScene(current);resumeCheck=UseJobs;return null;});
        void Mutate(Func<object> operation){if(!Ready)return;if(Busy){queued.Enqueue(operation);return;}Error="";Busy=true;var prior=current;var priorUtterance=LastUtteranceId;var priorText=LastUtteranceText;
            void Complete(){if(LastUtteranceId!=priorUtterance)SubmissionPending=false;Busy=false;Changed?.Invoke();if(queued.Count>0)Mutate(queued.Dequeue());}
            void Reject(Exception e){SubmissionPending=false;JobOpen=false;call=null;LastUtteranceId=priorUtterance;LastUtteranceText=priorText;current=prior;Scene=current==null?null:Visibility.PublicScene(current);Busy=false;queued.Clear();Failure(e);}
#if UNITY_WEBGL && !UNITY_EDITOR
            GetComponent<BrowserPersistence>().Transaction(operation,Complete,Reject);
#else
            try{operation();}catch(Exception e){Reject(e);return;}Complete();
#endif
        }
        public void Failure(Exception e){Error=e.Message;Debug.LogException(e);Changed?.Invoke();}
        void OnDestroy(){store?.Dispose();}
    }
}
