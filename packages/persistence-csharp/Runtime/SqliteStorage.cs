#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using DungeonMaister.Engine;

namespace DungeonMaister.Persistence
{
    /// <summary>Native SQLite transactions. No platform/rendering dependency enters gameplay.</summary>
    public sealed class SqliteStorage : IAtomicStorage
    {
        IntPtr database;bool inTransaction;
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        // Runtime soname: do not require the development-only libsqlite3.so symlink.
        const string Library="libsqlite3.so.0";
#else
        const string Library="sqlite3";
#endif
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int milliseconds);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg(IntPtr db);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr stmt,IntPtr tail);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr stmt,int index,byte[] value,int length,IntPtr destructor);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr stmt,int column);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr stmt,int column);
        static byte[] Utf8(string value)=>Encoding.UTF8.GetBytes(value+"\0");
        void Check(int result){if(result!=0)throw new GameError("SQLite: "+(Marshal.PtrToStringUTF8(sqlite3_errmsg(database))??"storage error"),500);}
        public SqliteStorage(string path){
            int result=sqlite3_open_v2(Utf8(path),out database,2|4|0x10000,IntPtr.Zero);
            try{Check(result);Check(sqlite3_busy_timeout(database,5000));Execute("PRAGMA journal_mode=WAL");Execute("PRAGMA synchronous=FULL");Execute("CREATE TABLE IF NOT EXISTS entries (sequence INTEGER PRIMARY KEY AUTOINCREMENT, key TEXT NOT NULL UNIQUE, value TEXT NOT NULL)");}
            catch{Dispose();throw;}
        }
        IntPtr Prepare(string sql,string[] parameters){if(database==IntPtr.Zero)throw new ObjectDisposedException(nameof(SqliteStorage));Check(sqlite3_prepare_v2(database,Utf8(sql),-1,out var stmt,IntPtr.Zero));try{for(int i=0;i<parameters.Length;i++){var bytes=Utf8(parameters[i]);Check(sqlite3_bind_text(stmt,i+1,bytes,bytes.Length-1,new IntPtr(-1)));}return stmt;}catch{sqlite3_finalize(stmt);throw;}}
        static string Column(IntPtr statement,int index){var p=sqlite3_column_text(statement,index);int length=sqlite3_column_bytes(statement,index);var bytes=new byte[length];if(length>0)Marshal.Copy(p,bytes,0,length);return Encoding.UTF8.GetString(bytes);}
        void Execute(string sql,params string[] parameters){var stmt=Prepare(sql,parameters);try{int result;do{result=sqlite3_step(stmt);}while(result==100);if(result!=101)Check(result);}finally{sqlite3_finalize(stmt);}}
        public string? Get(string key){var stmt=Prepare("SELECT value FROM entries WHERE key=?",new[]{key});try{int result=sqlite3_step(stmt);if(result==100)return Column(stmt,0);if(result!=101)Check(result);return null;}finally{sqlite3_finalize(stmt);}}
        public void Put(string key,string value)=>Execute("INSERT INTO entries(key,value) VALUES(?,?) ON CONFLICT(key) DO UPDATE SET value=excluded.value",key,value);
        public void Delete(string key)=>Execute("DELETE FROM entries WHERE key=?",key);
        public IReadOnlyList<KeyValuePair<string,string>> Scan(string prefix){var stmt=Prepare("SELECT key,value FROM entries WHERE substr(key,1,length(?))=? ORDER BY sequence",new[]{prefix,prefix});try{var rows=new List<KeyValuePair<string,string>>();int result;while((result=sqlite3_step(stmt))==100)rows.Add(new KeyValuePair<string,string>(Column(stmt,0),Column(stmt,1)));if(result!=101)Check(result);return rows;}finally{sqlite3_finalize(stmt);}}
        public T Transaction<T>(Func<T> action){if(inTransaction)throw new InvalidOperationException("Nested storage transaction.");Execute("BEGIN IMMEDIATE");inTransaction=true;try{T result=action();Execute("COMMIT");return result;}catch{Execute("ROLLBACK");throw;}finally{inTransaction=false;}}
        public void Dispose(){if(database!=IntPtr.Zero){sqlite3_close_v2(database);database=IntPtr.Zero;}}
    }
}
