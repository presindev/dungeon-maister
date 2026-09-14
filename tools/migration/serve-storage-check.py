#!/usr/bin/env python3
"""Serve only the storage regression page and real plugin on a loopback test origin."""
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
FILES = {
    '/': ('tools/migration/browser-storage-check.html', 'text/html; charset=utf-8'),
    '/ArchiveFiles.jslib': ('apps/unity/Assets/Plugins/WebGL/ArchiveFiles.jslib', 'text/javascript'),
    '/DurableStore.jslib': ('apps/unity/Assets/Plugins/WebGL/DurableStore.jslib', 'text/javascript'),
}
class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        entry = FILES.get(self.path)
        if entry is None:
            self.send_error(404)
            return
        data = (ROOT / entry[0]).read_bytes()
        self.send_response(200)
        self.send_header('Content-Type', entry[1])
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(data)
HTTPServer(('127.0.0.1', 3213), Handler).serve_forever()
