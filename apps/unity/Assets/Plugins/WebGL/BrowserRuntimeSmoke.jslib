mergeInto(LibraryManager.library, {
  DM_TestStore: function(tokenPointer) {
    var token=UTF8ToString(tokenPointer);
    if(!/^[a-zA-Z0-9-]{1,64}$/.test(token))throw new Error('Invalid test namespace');
    Module['dmStoreName']='DungeonMaister.RuntimeTest.'+token;
  },
  DM_TestReport: function(messagePointer) {
    var text=UTF8ToString(messagePointer), result=document.getElementById('dm-runtime-result');
    if(!result){result=document.createElement('pre');result.id='dm-runtime-result';result.style.cssText='position:fixed;top:0;left:0;right:0;z-index:9999;background:#142730;color:#fff;padding:16px;white-space:pre-wrap';document.body.appendChild(result);}
    result.textContent=text;document.title=text;
  },
  DM_TestReload: function(archivePointer) {
    sessionStorage.setItem(Module['dmStoreName']+'.expected',UTF8ToString(archivePointer));
    var url=new URL(location.href);url.searchParams.set('dm-phase','reload');location.assign(url.href);
  },
  DM_TestExpected: function() {
    var text=sessionStorage.getItem(Module['dmStoreName']+'.expected')||'';
    var pointer=_malloc(lengthBytesUTF8(text)+1);stringToUTF8(text,pointer,lengthBytesUTF8(text)+1);return pointer;
  }
});
