using System;
using System.Runtime.InteropServices;
using DungeonMaister.Engine;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DungeonMaister.UnityGame
{
    public sealed class BrowserPersistence : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]static extern void DM_LoadStore(string receiver);
        [DllImport("__Internal")]static extern void DM_SaveStore(string receiver,string json,int revision);
#endif
        GameSession session;MemoryStorage storage;int revision;string before;Action success;Action<Exception> failed;
        public void Initialize(GameSession owner){session=owner;
#if UNITY_WEBGL && !UNITY_EDITOR
#if DEVELOPMENT_BUILD
            BrowserRuntimeSmoke.Configure();
#endif
            DM_LoadStore(gameObject.name);
#else
            Loaded("{\"revision\":0,\"json\":\"[]\"}");
#endif
        }
        public void Loaded(string envelope){try{var parsed=SaveJson.Parse(envelope);revision=(int)parsed["revision"];storage=MemoryStorage.Import((string)parsed["json"]);session.Initialize(new CampaignStore(storage));}catch(Exception e){session.Failure(e);}}
        public void Transaction(Func<object> operation,Action committed,Action<Exception> rejected){
            before=storage.Export();success=committed;failed=rejected;
            try{operation();string json=storage.Export();
#if UNITY_WEBGL && !UNITY_EDITOR
                DM_SaveStore(gameObject.name,json,revision);
#else
                Saved((revision+1).ToString());
#endif
            }catch(Exception e){Rejected(e.Message);}
        }
        public void Saved(string nextRevision){revision=int.Parse(nextRevision);var callback=success;success=null;failed=null;before=null;callback?.Invoke();}
        public void Rejected(string message){if(before!=null){storage.Restore(before);before=null;}var callback=failed;success=null;failed=null;if(callback!=null)callback(new GameError(message,409));else session.Failure(new GameError(message));}
    }
}
