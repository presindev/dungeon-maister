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
        void Awake(){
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
            if(current==null)return;if(type=="utterance"){if(SubmissionPending)return;SubmissionPending=true;}
            string campaign=current.campaignId,branch=current.branchId;
            string id=Guid.NewGuid().ToString();Commit(()=>{RequireScope(campaign,branch);var result=store.Command(new Command{campaignId=current.campaignId,branchId=current.branchId,expectedRevision=current.revision,commandId=id,type=type,target=target,x=x,y=y,text=text,draft=draft,addressee=addressee,action=action});if(type=="utterance"){LastUtteranceId=id;LastUtteranceText=text;}return result;});
        }
        public void StopTravel(){
            if(current==null)return;string campaign=current.campaignId,branch=current.branchId,id=Guid.NewGuid().ToString();
            Commit(()=>{RequireScope(campaign,branch);return current.navigation==null?current:store.Command(new Command{campaignId=campaign,branchId=branch,expectedRevision=current.revision,commandId=id,type="stop"});});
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
        void Commit(Func<State> operation)=>Mutate(()=>{current=operation();Scene=Visibility.PublicScene(current);return null;});
        void Mutate(Func<object> operation){if(!Ready)return;if(Busy){queued.Enqueue(operation);return;}Error="";Busy=true;var prior=current;var priorUtterance=LastUtteranceId;var priorText=LastUtteranceText;
            void Complete(){if(LastUtteranceId!=priorUtterance)SubmissionPending=false;Busy=false;Changed?.Invoke();if(queued.Count>0)Mutate(queued.Dequeue());}
            void Reject(Exception e){SubmissionPending=false;LastUtteranceId=priorUtterance;LastUtteranceText=priorText;current=prior;Scene=current==null?null:Visibility.PublicScene(current);Busy=false;queued.Clear();Failure(e);}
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
