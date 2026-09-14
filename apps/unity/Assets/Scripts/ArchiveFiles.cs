using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DungeonMaister.UnityGame
{
    public sealed class ArchiveFiles : MonoBehaviour
    {
        public const int MaximumBytes=8*1024*1024;
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]static extern void DM_DownloadArchive(string json,string filename);
        [DllImport("__Internal")]static extern void DM_SelectArchive(string receiver,string token,int maximumBytes);
#endif
        string selectionToken;Action<string> selected;Action<string> rejected;
        public static string DefaultDirectory=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Dungeon mAIster","Save transfers");
        public static string Read(string path){
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(stream.Length>MaximumBytes)throw new IOException("This save exceeds the 8 MB import limit.");
                using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true))return reader.ReadToEnd();
            }
        }
        public static string Write(string directory,string json){
            Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,"dungeon-maister-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
            byte[] bytes=new UTF8Encoding(false,true).GetBytes(json);
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes,0,bytes.Length);file.Flush(true);}
            return path;
        }
        public void Download(string json,Action<string> done,Action<string> error){
            try{
#if UNITY_WEBGL && !UNITY_EDITOR
                DM_DownloadArchive(json,"dungeon-maister-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".json");done("Download requested. Check your browser's downloads.");
#else
                done("Saved to "+Write(DefaultDirectory,json));
#endif
            }catch(Exception e){error(e.Message);}
        }
        public void Choose(Action<string> ready,Action<string> error){
            selectionToken=Guid.NewGuid().ToString("N");selected=ready;rejected=error;
#if UNITY_WEBGL && !UNITY_EDITOR
            DM_SelectArchive(gameObject.name,selectionToken,MaximumBytes);
#else
            error("Select a local JSON file from the file browser.");
#endif
        }
        public void ArchiveSelected(string payload){
            try{var value=JObject.Parse(payload);if((string)value["token"]!=selectionToken)return;
                var ready=selected;var error=rejected;selected=null;rejected=null;
                if(value["error"]!=null)error?.Invoke((string)value["error"]);
                else if(value["json"]!=null)ready?.Invoke((string)value["json"]);
            }catch(Exception e){rejected?.Invoke(e.Message);}
        }
    }
}
