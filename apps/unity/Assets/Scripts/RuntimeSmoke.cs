using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonMaister.UnityGame
{
    public sealed class RuntimeSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Boot(){if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dm-smoke")>=0)new GameObject("Runtime checks").AddComponent<RuntimeSmoke>();}
        bool showFeedback;
        void LateUpdate(){if(!showFeedback)return;var world=FindFirstObjectByType<WorldView>();var session=FindFirstObjectByType<GameSession>();if(world==null||session?.Scene==null)return;world.SelectEntity("crate");world.PreviewDestination((double)session.Scene["player"]["x"]+1,(double)session.Scene["player"]["y"]);}
        IEnumerator Start(){
            string[] args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"--dm-smoke");string output=args[index+1];Directory.CreateDirectory(output);
            yield return new WaitForSeconds(2);ScreenCapture.CaptureScreenshot(Path.Combine(output,"menu.png"));yield return new WaitForSeconds(.5f);
            var session=FindFirstObjectByType<GameSession>();string failure=null;
            try{
                if(session==null||!session.Ready)throw new Exception("Game session did not initialize");session.Create("Unity runtime tester","","Wonder & wit","marsh-v1");
                if(session.Scene==null)throw new Exception("Campaign creation failed: "+session.Error);
                session.Send("navigate",target:"crate",action:"interact");
                if(session.Scene["inventory"].Count()!=3)throw new Exception("Inventory fixture did not collect supplies");
                var ui=FindFirstObjectByType<GameInterface>();
                var field=ui.GetComponent<UIDocument>().rootVisualElement.Query<TextField>().First();
                field.value="A runtime draft survives…";
                session.Send("navigate",x:6,y:7);
                if(session.Scene["navigation"]?.Type!=JTokenType.Object)throw new Exception("Panel regression journey did not begin");
                ui.OpenPanel("inventory");
                if(session.Scene["navigation"]?.Type==JTokenType.Object||(string)session.Scene["ui"]["draft"]!="A runtime draft survives…"||field.value!="A runtime draft survives…")throw new Exception("Inventory did not stop travel and preserve composer draft");
                ui.OpenPanel("journal");
                session.Send("ui",draft:"A runtime draft survives…",addressee:"ferryman");session.Send("move",x:9,y:7);
                if((string)session.Scene["ui"]["draft"]!="A runtime draft survives…"||(string)session.Scene["interruption"]["pending"]["id"]!="ferryman-call")throw new Exception("Movement interruption/draft mismatch");
                session.Send("utterance",text:"I hear you");session.Checkpoint("Runtime bookmark");var exported=session.Export();if(exported.Length==0)throw new Exception("Export failed");File.WriteAllText(Path.Combine(output,"runtime-export.json"),exported);
                if(session.Error.Length>0)throw new Exception(session.Error);
            }catch(Exception e){failure=e.ToString();}
            yield return new WaitForSeconds(1);ScreenCapture.CaptureScreenshot(Path.Combine(output,"scene.png"));yield return new WaitForSeconds(1);
            // Asynchronous DM job through the offline adapter in the live player (Update pumps Step each frame).
            session.UseJobs=true;session.Say("Thank you","ferryman");
            float jobUntil=Time.realtimeSinceStartup+5f;while((session.JobOpen||session.SubmissionPending)&&Time.realtimeSinceStartup<jobUntil)yield return null;
            try{
                if(session.JobOpen||session.SubmissionPending)throw new Exception("DM job did not complete in time");
                if(session.LastJobStatus!="applied")throw new Exception("DM job ended as "+session.LastJobStatus+": "+session.Error);
                if((string)session.Scene["log"].Last(e=>(string)e["type"]=="NPCSpoke")["speaker"]!="ferryman")throw new Exception("The job’s answer was not delivered as Tamsin’s speech");
            }catch(Exception e){failure=e.ToString();}
            session.UseJobs=false;
            var paletteUi=FindFirstObjectByType<GameInterface>();
            try{var before=session.Export();paletteUi.TogglePalette();if(session.Export()!=before)throw new Exception("Palette preview changed the saved timeline");}catch(Exception e){failure=e.ToString();}
            yield return new WaitForSeconds(.2f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"palette-preview.png"));yield return new WaitForSeconds(.5f);
            paletteUi.TogglePalette();
            showFeedback=true;yield return new WaitForSeconds(.2f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"navigation-feedback.png"));yield return new WaitForSeconds(.5f);
            showFeedback=false;var inventoryUi=FindFirstObjectByType<GameInterface>();inventoryUi.OpenPanel("inventory");inventoryUi.SelectInventoryItem("lantern");
            yield return new WaitForSeconds(.2f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"inventory.png"));yield return new WaitForSeconds(.5f);
            try{
                inventoryUi.OpenContext("crate");
                var buttons=inventoryUi.GetComponent<UIDocument>().rootVisualElement.Query<Button>().ToList();
                if(!buttons.Any(b=>b.text=="Examine")||buttons.Any(b=>b.text=="Take supplies"))throw new Exception("Empty crate context offered repeated supply pickup");
                inventoryUi.OpenContext("companion");buttons=inventoryUi.GetComponent<UIDocument>().rootVisualElement.Query<Button>().ToList();
                if(!buttons.Any(b=>b.text=="Talk")||buttons.Any(b=>b.text=="Examine"||b.text=="Interact"))throw new Exception("Companion context did not preserve talk-only interaction");
            }catch(Exception e){failure=e.ToString();}
            yield return new WaitForSeconds(.2f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"companion-context.png"));yield return new WaitForSeconds(.5f);
            File.WriteAllText(Path.Combine(output,"result.json"),new JObject{["passed"]=failure==null,["error"]=failure,["unity"]=Application.unityVersion}.ToString());
            Debug.Log(failure==null?"MIGRATION_RUNTIME_PASS":"MIGRATION_RUNTIME_FAIL: "+failure);Application.Quit(failure==null?0:1);
        }
    }
}
