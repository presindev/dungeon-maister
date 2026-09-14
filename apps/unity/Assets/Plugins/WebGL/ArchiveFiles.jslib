mergeInto(LibraryManager.library, {
  DM_DownloadArchive: function(jsonPointer, filenamePointer) {
    var blob = new Blob([UTF8ToString(jsonPointer)], {type:'application/json;charset=utf-8'});
    var url = URL.createObjectURL(blob), anchor = document.createElement('a');
    anchor.href = url; anchor.download = UTF8ToString(filenamePointer);
    document.body.appendChild(anchor); anchor.click(); anchor.remove();
    setTimeout(function() { URL.revokeObjectURL(url); }, 60000);
  },
  DM_SelectArchive: function(receiverPointer, tokenPointer, maximumBytes) {
    var receiver = UTF8ToString(receiverPointer), token = UTF8ToString(tokenPointer);
    var input = document.createElement('input'); input.type = 'file'; input.accept = '.json,application/json'; input.style.display = 'none';
    var finished = false;
    function finish(value) { if(finished) return; finished = true; input.remove(); value.token = token; SendMessage(receiver, 'ArchiveSelected', JSON.stringify(value)); }
    input.oncancel = function() { finish({}); };
    input.onchange = function() {
      var file = input.files[0]; if(!file) { finish({}); return; }
      if(file.size > maximumBytes) { finish({error:'This save exceeds the 8 MB import limit.'}); return; }
      var reader = new FileReader();
      reader.onerror = function() { finish({error:'The selected save could not be read.'}); };
      reader.onload = function() { finish({json:reader.result}); };
      reader.readAsText(file, 'UTF-8');
    };
    document.body.appendChild(input); input.click();
  }
});
