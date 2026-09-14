#if UNITY_WEBGL && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using DungeonMaister.Engine;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace DungeonMaister.UnityGame
{
    // Explicit development-only smoke mode. Normal campaign storage is never opened.
    public sealed class BrowserRuntimeSmoke : MonoBehaviour
    {
        [DllImport("__Internal")]static extern void DM_TestStore(string token);
        [DllImport("__Internal")]static extern void DM_TestReport(string message);
        [DllImport("__Internal")]static extern void DM_TestReload(string archive);
        [DllImport("__Internal")]static extern string DM_TestExpected();
        public static string Token=>Regex.Match(Application.absoluteURL,@"[?&]dm-smoke=([a-zA-Z0-9-]{1,64})(?:&|$)").Groups[1].Value;
        public static void Configure(){if(Token.Length>0)DM_TestStore(Token);}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Boot(){if(Token.Length>0)new GameObject("Browser runtime verification").AddComponent<BrowserRuntimeSmoke>();}
        IEnumerator Start(){
            var routine=Run();
            while(true){object next;try{if(!routine.MoveNext())yield break;next=routine.Current;}catch(Exception error){DM_TestReport("FAIL: "+error);yield break;}yield return next;}
        }
        IEnumerator Ready(GameSession session){
            float until=Time.realtimeSinceStartup+30;
            while(!session.Ready||session.Busy){if(Time.realtimeSinceStartup>until)throw new Exception("Browser persistence timed out");yield return null;}
            if(session.Error.Length>0)throw new Exception(session.Error);
        }
        IEnumerator Run(){
            DM_TestReport("Running Unity/WebAssembly save verification…");
            GameSession session=null;float until=Time.realtimeSinceStartup+30;
            while(session==null){session=FindFirstObjectByType<GameSession>();if(Time.realtimeSinceStartup>until)throw new Exception("Session initialization timed out");yield return null;}
            // Iterate explicitly so all exceptions reach the reporting wrapper.
            IEnumerator wait=Ready(session);while(wait.MoveNext())yield return wait.Current;
            string expected=DM_TestExpected();
            if(Application.absoluteURL.Contains("dm-phase=reload")){
                if(string.IsNullOrEmpty(expected))throw new Exception("Missing pre-reload archive");
                var archive=SaveJson.Parse(expected);var state=archive["payload"]["state"];
                session.Load((string)state["campaignId"],(string)state["branchId"]);
                wait=Ready(session);while(wait.MoveNext())yield return wait.Current;
                if(session.Export()!=expected)throw new Exception("Reload changed the committed timeline archive");
                if((string)session.Scene["ui"]["draft"]!="Browser reload draft 🌙")throw new Exception("Draft did not survive page reload");
                session.Send("ui",draft:"Continued in WebAssembly after reload",addressee:"ferryman");
                wait=Ready(session);while(wait.MoveNext())yield return wait.Current;
                using(var copy=new CampaignStore(new MemoryStorage())){
                    var continued=copy.Import(session.Export());
                    if(continued.ui.draft!="Continued in WebAssembly after reload")throw new Exception("Continued browser archive did not import");
                }
                DM_TestReport("PASS: native archive imported into WebAssembly; browser save, exact archive reload, draft recovery and continued archive import verified.");
                yield break;
            }
            if(session.Parties().Count!=0)throw new Exception("Smoke requires a fresh test token; existing test data is preserved");
            using(var request=UnityWebRequest.Get(new Uri(new Uri(Application.absoluteURL),"qa/native-export.json").ToString())){
                yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success)throw new Exception("Native fixture unavailable: "+request.error);
                session.Import(request.downloadHandler.text);
            }
            wait=Ready(session);while(wait.MoveNext())yield return wait.Current;
            if(session.Scene==null)throw new Exception("Native archive did not load");
            session.Send("ui",draft:"Browser reload draft 🌙",addressee:"ferryman");
            session.Checkpoint("Browser persisted bookmark");
            wait=Ready(session);while(wait.MoveNext())yield return wait.Current;
            if(session.Checkpoints().Count<2)throw new Exception("Browser bookmark missing");
            string export=session.Export();if(export.Length==0)throw new Exception("Browser export empty");
            DM_TestReport("Native import and browser commit passed; reloading the page…");DM_TestReload(export);
        }
    }
}
#endif
