"""Exercise the real bundled Windows adapter against a disposable loopback server, never Unity."""
import http.server
import json
import os
import pathlib
import subprocess
import threading
import unittest
import shutil

SCRIPT = pathlib.Path(__file__).resolve().parents[1] / 'com.timingplanet.projectbridge/Editor/TPMCP-Stdio.ps1'
TOKEN = '0123456789abcdef0123456789abcdef'
PATH = '/mcp/' + TOKEN + '/'

@unittest.skipUnless(os.name == 'nt' and shutil.which('powershell.exe'), 'Windows PowerShell required')
class WindowsStdioTests(unittest.TestCase):
    def setUp(self):
        self.requests = []
        seen = self.requests
        class Handler(http.server.BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass
            def do_POST(self):
                payload = json.loads(self.rfile.read(int(self.headers['Content-Length'])))
                seen.append((self.path, payload))
                if self.path != PATH:
                    self.send_error(403)
                    return
                if payload.get('method') == 'redirect':
                    self.send_response(302)
                    self.send_header('Location', '/do-not-follow')
                    self.send_header('Content-Length', '0')
                    self.end_headers()
                    return
                if payload.get('method') == 'ping' and payload.get('params',{}).get('transient') and sum(1 for _,p in seen if p.get('id')==payload.get('id'))==1:
                    self.send_error(503)
                    return
                if payload.get('method') == 'tools/call' and payload.get('params',{}).get('arguments',{}).get('simulate_failure'):
                    self.send_error(503)
                    return
                if payload.get('method') == 'failure':
                    self.send_error(503)
                    return
                if 'id' not in payload:
                    self.send_response(202)
                    self.send_header('Content-Length', '0')
                    self.end_headers()
                    return
                data = json.dumps({'jsonrpc':'2.0','id':payload['id'],'result':{'echo':payload.get('params',{})}}, ensure_ascii=False, separators=(',',':')).encode('utf-8')
                self.send_response(200)
                self.send_header('Content-Type','application/json')
                self.send_header('Content-Length',str(len(data)))
                self.end_headers()
                self.wfile.write(data)
        self.http = http.server.ThreadingHTTPServer(('127.0.0.1',0), Handler)
        self.thread = threading.Thread(target=self.http.serve_forever, daemon=True)
        self.thread.start()
        self.addCleanup(self.http.server_close)
        self.addCleanup(self.thread.join, 3)
        self.addCleanup(self.http.shutdown)
        self.endpoint = 'http://127.0.0.1:' + str(self.http.server_port) + PATH

    def run_adapter(self, lines, endpoint=None):
        env = dict(os.environ, TPMCP_ENDPOINT=self.endpoint if endpoint is None else endpoint)
        return subprocess.run(['powershell.exe','-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',str(SCRIPT)],
            env=env, input=('\n'.join(lines)+'\n').encode('utf-8'), stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)

    def test_forwarding_notification_errors_and_no_retry(self):
        payloads = [
            {'jsonrpc':'2.0','id':1,'method':'initialize'},
            {'jsonrpc':'2.0','method':'notifications/initialized'},
            {'jsonrpc':'2.0','id':'unicode','method':'tools/list','params':{'label':'Astral \u2728'}},
            {'jsonrpc':'2.0','id':3,'method':'failure'},
            {'jsonrpc':'2.0','id':4,'method':'redirect'},
            {'jsonrpc':'2.0','id':5,'method':'ping'},
        ]
        p = self.run_adapter([json.dumps(x,ensure_ascii=False) for x in payloads])
        self.assertEqual(p.returncode,0,p.stderr.decode('utf-8',errors='replace'))
        output = [json.loads(x) for x in p.stdout.decode('utf-8-sig').splitlines()]
        self.assertEqual([o['id'] for o in output],[1,'unicode',3,4,5])
        self.assertEqual(output[1]['result']['echo']['label'],'Astral \u2728')
        self.assertEqual(output[2]['error']['code'],-32000)
        self.assertEqual(output[3]['error']['code'],-32000)
        self.assertEqual(len(self.requests),len(payloads))
        self.assertEqual([x[0] for x in self.requests],[PATH]*len(payloads))
        self.assertNotIn(TOKEN,p.stderr.decode('utf-8',errors='replace'))

    def test_operation_receipt_is_added_without_replaying(self):
        payload={'jsonrpc':'2.0','id':11,'method':'tools/call','params':{'name':'gameobject','arguments':{'action':'create'}}}
        p=self.run_adapter([json.dumps(payload)])
        self.assertEqual(p.returncode,0)
        self.assertEqual(len(self.requests),1)
        self.assertRegex(self.requests[0][1]['params']['_meta']['timingplanet/operation_id'],r'^[a-f0-9]{32}$')
        self.assertEqual(self.requests[0][1]['params']['arguments'],payload['params']['arguments'])
        self.assertNotIn(TOKEN,p.stderr.decode('utf-8',errors='replace'))

    def test_only_safe_read_retries_transient_503(self):
        read={'jsonrpc':'2.0','id':20,'method':'ping','params':{'transient':True}}
        write={'jsonrpc':'2.0','id':21,'method':'tools/call','params':{'name':'gameobject','arguments':{'action':'create','simulate_failure':True}}}
        p=self.run_adapter([json.dumps(read),json.dumps(write)])
        self.assertEqual(p.returncode,0,p.stderr.decode('utf-8',errors='replace'))
        self.assertEqual([r[1]['id'] for r in self.requests],[20,20,21])
        output=[json.loads(x) for x in p.stdout.decode('utf-8-sig').splitlines()]
        self.assertEqual(output[0]['id'],20)
        self.assertIn('result',output[0])
        self.assertEqual(output[1]['error']['code'],-32000)
        receipt=self.requests[-1][1]['params']['_meta']['timingplanet/operation_id']
        self.assertIn(receipt,output[1]['error']['message'])

    def test_reject_non_loopback(self):
        p=self.run_adapter([], 'http://localhost:1234'+PATH)
        self.assertNotEqual(p.returncode,0)
        self.assertFalse(self.requests)
        self.assertNotIn(TOKEN,p.stderr.decode('utf-8',errors='replace'))

if __name__ == '__main__':
    unittest.main()
