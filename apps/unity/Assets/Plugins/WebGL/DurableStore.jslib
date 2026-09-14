mergeInto(LibraryManager.library, {
  DM_LoadStore: function(receiverPointer) {
    var receiver = UTF8ToString(receiverPointer);
    var request = indexedDB.open(Module['dmStoreName'] || 'DungeonMaister.Campaigns.v1', 1);
    request.onupgradeneeded = function() { request.result.createObjectStore('campaigns'); };
    request.onerror = function() { SendMessage(receiver, 'Rejected', 'Browser save storage could not be opened: ' + request.error); };
    request.onsuccess = function() {
      var db = request.result;
      var transaction = db.transaction('campaigns', 'readonly');
      var read = transaction.objectStore('campaigns').get('store');
      var result;
      read.onsuccess = function() { result = read.result || {revision:0, json:'[]'}; };
      transaction.oncomplete = function() { db.close(); SendMessage(receiver, 'Loaded', JSON.stringify(result)); };
      transaction.onabort = function() { db.close(); SendMessage(receiver, 'Rejected', 'Reading browser saves failed. Reload to retry.'); };
    };
  },
  DM_SaveStore: function(receiverPointer, jsonPointer, expectedRevision) {
    var receiver = UTF8ToString(receiverPointer), json = UTF8ToString(jsonPointer);
    var request = indexedDB.open(Module['dmStoreName'] || 'DungeonMaister.Campaigns.v1', 1);
    request.onerror = function() { SendMessage(receiver, 'Rejected', 'Browser save storage is unavailable. Your action was not committed.'); };
    request.onsuccess = function() {
      var db = request.result;
      var transaction = db.transaction('campaigns', 'readwrite');
      var store = transaction.objectStore('campaigns');
      var read = store.get('store');
      var conflict = false;
      read.onsuccess = function() {
        var current = read.result || {revision:0};
        if(current.revision !== expectedRevision) { conflict=true; transaction.abort(); return; }
        store.put({revision:expectedRevision+1,json:json}, 'store');
      };
      transaction.oncomplete = function() { db.close(); SendMessage(receiver, 'Saved', String(expectedRevision+1)); };
      transaction.onabort = function() { db.close(); SendMessage(receiver, 'Rejected', conflict ? 'Another tab changed these saves. Reload before continuing; this action was not committed.' : 'Browser storage rejected the save. Your action was not committed. Export a backup or free storage and try again.'); };
    };
  }
});
