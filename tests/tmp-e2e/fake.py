import json,sys,http.server
# Falsche Messages-API: 1. Zug = Werkzeug laut MODE-Datei, danach Text
class H(http.server.BaseHTTPRequestHandler):
    protocol_version='HTTP/1.1'
    def log_message(self,*a): pass
    def do_GET(self): self.out(b'{}','application/json')
    def out(self,b,t):
        self.send_response(200); self.send_header('content-type',t); self.send_header('content-length',str(len(b))); self.end_headers(); self.wfile.write(b)
    def do_POST(self):
        body=self.rfile.read(int(self.headers.get('content-length',0)))
        if 'count_tokens' in self.path: return self.out(b'{"input_tokens":10}','application/json')
        try: r=json.loads(body)
        except Exception: return self.out(b'{}','application/json')
        if 'messages' not in r: return self.out(b'{}','application/json')
        open('req.log','a').write(json.dumps(r['messages'][-1])[:3000]+'\n')
        n=max([i for i,m in enumerate(r['messages']) if m['role']=='user' and 'GO' in json.dumps(m['content']) and 'tool_result' not in json.dumps(m['content'])]+[0]); last=json.dumps(r['messages'][n:]); mode='bash'
        tools=[t.get('name') for t in r.get('tools',[])]
        block={'type':'text','text':'Fertig. Letzte Nachricht war angekommen.'}
        if tools and 'GO' in last and 'tool_result' not in last and 'assistant' not in [m['role'] for m in r['messages'][n:]]:
            if mode=='bash': block={'type':'tool_use','id':'toolu_1','name':'Bash','input':{'command':'echo hallo > ok.txt','description':'Create file'}}
            if mode=='ask': block={'type':'tool_use','id':'toolu_2','name':'AskUserQuestion','input':{'questions':[{'question':'Which color?','header':'Color','options':[{'label':'Red','description':'warm'},{'label':'Blue','description':'cold'}],'multiSelect':False}]}}
        ev=[]
        def e(t,**k): ev.append('event: %s\ndata: %s\n\n'%(t,json.dumps(dict(type=t,**k))))
        e('message_start',message={'id':'msg_1','type':'message','role':'assistant','model':r['model'],'content':[],'stop_reason':None,'stop_sequence':None,'usage':{'input_tokens':10,'output_tokens':1}})
        if block['type']=='text':
            e('content_block_start',index=0,content_block={'type':'text','text':''}); e('content_block_delta',index=0,delta={'type':'text_delta','text':block['text']})
        else:
            e('content_block_start',index=0,content_block=dict(block,input={})); e('content_block_delta',index=0,delta={'type':'input_json_delta','partial_json':json.dumps(block['input'])})
        e('content_block_stop',index=0); e('message_delta',delta={'stop_reason':'end_turn' if block['type']=='text' else 'tool_use','stop_sequence':None},usage={'output_tokens':5}); e('message_stop')
        if r.get('stream'): self.out(''.join(ev).encode(),'text/event-stream')
        else: self.out(json.dumps({'id':'msg_1','type':'message','role':'assistant','model':r['model'],'content':[block],'stop_reason':'end_turn','usage':{'input_tokens':1,'output_tokens':1}}).encode(),'application/json')
http.server.ThreadingHTTPServer(('127.0.0.1',8765),H).serve_forever()
