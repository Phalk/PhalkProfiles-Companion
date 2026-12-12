from http.server import HTTPServer, BaseHTTPRequestHandler
from urllib.parse import urlparse, parse_qs
import json

store = {}
quota = 209715200
uploads = 0
class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args): pass
    def do_GET(self):
        global quota
        q = parse_qs(urlparse(self.path).query)
        if q.get('action', ['list'])[0] == 'mock_quota':
            quota = int(q.get('limit', ['209715200'])[0])
            self.send_response(200); self.end_headers(); self.wfile.write(json.dumps({'uploads': uploads}).encode()); return
        if q.get('action', ['list'])[0] == 'locations':
            data = json.dumps({'game': q.get('game', [''])[0], 'ludusavi': {'paths': [{'path': '<winDocuments>/Game/Saves', 'when': [{'os': 'windows'}]}]}, 'community_paths': ['<winDocuments>/Game/Saves']}).encode()
            self.send_response(200); self.end_headers(); self.wfile.write(data); return
        if q.get('action', ['list'])[0] == 'download':
            game = q.get('game', [''])[0]
            if game not in store: self.send_error(404); return
            self.send_response(200); self.end_headers(); self.wfile.write(store[game]); return
        used = sum(map(len, store.values()))
        data = json.dumps({'saves': [{'game': k, 'size_bytes': len(v)} for k, v in store.items()], 'used_bytes': used, 'limit_bytes': quota, 'available_bytes': quota-used, 'save_count': len(store)}).encode()
        self.send_response(200); self.end_headers(); self.wfile.write(data)
    def do_POST(self):
        global uploads
        uploads += 1
        raw = self.rfile.read(int(self.headers['Content-Length']))
        boundary = self.headers['Content-Type'].split('boundary=')[1].encode()
        parts = raw.split(b'--' + boundary)
        game = parts[1].split(b'\r\n\r\n', 1)[1][:-2].decode()
        store[game] = parts[2].split(b'\r\n\r\n', 1)[1][:-2]
        self.send_response(200); self.end_headers(); self.wfile.write(b'{"success":true}')
HTTPServer(('127.0.0.1', 18746), Handler).serve_forever()
