#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMaister.Engine
{
    /// <summary>All writes in Transaction either commit together or leave storage unchanged.</summary>
    public interface IAtomicStorage : IDisposable
    {
        string? Get(string key);
        void Put(string key,string value);
        void Delete(string key);
        IReadOnlyList<KeyValuePair<string,string>> Scan(string prefix);
        T Transaction<T>(Func<T> action);
    }
    /// <summary>Staging store for browser transactions and isolated headless tests.</summary>
    public sealed class MemoryStorage : IAtomicStorage
    {
        private List<KeyValuePair<string,string>> entries=new List<KeyValuePair<string,string>>();
        private bool transaction;
        public string? Get(string key)=>entries.FirstOrDefault(p=>p.Key==key).Value;
        public void Put(string key,string value){var index=entries.FindIndex(p=>p.Key==key);if(index<0)entries.Add(new KeyValuePair<string,string>(key,value));else entries[index]=new KeyValuePair<string,string>(key,value);}
        public void Delete(string key)=>entries.RemoveAll(p=>p.Key==key);
        public IReadOnlyList<KeyValuePair<string,string>> Scan(string prefix)=>entries.Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
        public T Transaction<T>(Func<T> action){if(transaction)throw new InvalidOperationException("Nested storage transaction.");var before=new List<KeyValuePair<string,string>>(entries);transaction=true;try{return action();}catch{entries=before;throw;}finally{transaction=false;}}
        public string Export()=>SaveJson.Stringify(entries);
        public static MemoryStorage Import(string json){var storage=new MemoryStorage();var data=SaveJson.FromToken<List<KeyValuePair<string,string>>>(SaveJson.Parse(json));Contracts.Require(data!=null&&data.All(p=>p.Key!=null&&p.Value!=null)&&data.Select(p=>p.Key).Distinct().Count()==data.Count,"Invalid browser store.");storage.entries=data!;return storage;}
        public void Restore(string json){entries=Import(json).entries;}
        public void Dispose(){}
    }
}
