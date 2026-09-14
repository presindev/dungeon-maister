using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DungeonMaister.Engine;
using DungeonMaister.Persistence;
using Newtonsoft.Json.Linq;

if(args.Length!=2)throw new ArgumentException("Usage: SaveImport LEGACY_EXPORT_DIRECTORY NEW_DESTINATION_DIRECTORY");
string source=Path.GetFullPath(args[0]),destination=Path.GetFullPath(args[1]);
if(Directory.Exists(destination)||File.Exists(destination))throw new IOException("Destination already exists; migration never overwrites a store.");
var manifest=JObject.Parse(File.ReadAllText(Path.Combine(source,"manifest.json")));
if((string?)manifest["format"]!="dungeon-maister-legacy-copy-v1")throw new Exception("Unsupported migration manifest");
string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
if(Hash(File.ReadAllBytes(Path.Combine(source,"legacy-snapshot.sqlite")))!=(string?)manifest["snapshotSha256"])throw new Exception("Legacy snapshot checksum mismatch");
var entries=(JArray)manifest["entries"]!;
var archives=entries.Select(entry=>{
    string file=(string)entry["file"]!;
    if(Path.GetFileName(file)!=file)throw new Exception("Invalid archive filename");
    byte[] bytes=File.ReadAllBytes(Path.Combine(source,file));
    if(Hash(bytes)!=(string?)entry["sha256"])throw new Exception("Archive file checksum mismatch");
    var archive=SaveJson.Parse(System.Text.Encoding.UTF8.GetString(bytes));var state=archive["payload"]!["state"]!;
    if((string?)state["campaignId"]!=(string?)entry["campaign"]||(string?)state["branchId"]!=(string?)entry["branch"]||(long?)state["revision"]!=(long?)entry["revision"]||SaveJson.Hash(state)!=(string?)entry["stateHash"])throw new Exception("Archive identity/head mismatch");
    if(archive["payload"]!["records"]!.Count()!=(int)entry["records"]!||archive["payload"]!["checkpoints"]!.Count()!=(int)entry["checkpoints"]!)throw new Exception("Archive count mismatch");
    return archive;
}).ToArray();
if(entries.Count!=(int)manifest["counts"]!["branches"]!||entries.Sum(e=>(int)e["records"]!)!=(int)manifest["counts"]!["commits"]!||entries.Sum(e=>(int)e["checkpoints"]!)!=(int)manifest["counts"]!["checkpoints"]!)throw new Exception("Manifest totals mismatch");
string staging=destination+".staging-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(staging);
string database=Path.Combine(staging,"campaigns.sqlite");
using(var store=new CampaignStore(new SqliteStorage(database)))foreach(var archive in archives)store.Import(archive);
// Verify after a true database close/reopen, not against an in-memory result.
using(var store=new CampaignStore(new SqliteStorage(database))){
    if(store.List().Count!=archives.Length)throw new Exception("Reopened timeline count mismatch");
    foreach(var archive in archives){var state=archive["payload"]!["state"]!;string campaign=(string)state["campaignId"]!,branch=(string)state["branchId"]!;
        store.Replay(campaign,branch);
        if(SaveJson.Stringify(store.Export(campaign,branch))!=SaveJson.Stringify(archive))throw new Exception("Reopened archive differs from legacy source");
    }
}
var report=new JObject{["verified"]=true,["counts"]=manifest["counts"]!.DeepClone(),["snapshotSha256"]=manifest["snapshotSha256"],["databaseSha256"]=Hash(File.ReadAllBytes(database)),["verifiedAt"]=DateTime.UtcNow.ToString("O"),["verification"]="Every reopened C# archive exactly matches its legacy archive; all histories replay."};
File.WriteAllText(Path.Combine(staging,"migration-verification.json"),report.ToString()+"\n");
Directory.Move(staging,destination);
Console.WriteLine("PASS: verified legacy migration into "+destination+"; "+archives.Length+" timelines, "+manifest["counts"]!["commits"]+" commits.");
