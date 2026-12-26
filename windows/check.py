"""Read-only CLI/MCP and current-user Windows background acceptance."""
import json, subprocess, sys, time, pathlib, os
dist=pathlib.Path(sys.argv[1]).resolve()
def check_breakdown(d):
    metrics=('requests','input','output','cacheRead','cacheWrite','tokens','unpriced','estimates')
    def check(rows,total):
        for field in metrics:
            assert sum(x[field] for x in rows)==total[field],field
        assert abs(sum(x['usd'] or 0 for x in rows)-(total['usd'] or 0)) <= (len(rows)+1)*1e-6
    for key in ('models','channels','projects','channelModels','series'):
        check(d[key],d['total'])
    for axis,key in (('models','model'),('channels','source')):
        for group in d[axis]:
            pairs=[p for p in d['channelModels'] if p[key].lower()==group['name'].lower()]
            check(pairs,group)
            assert max(p['sessions'] for p in pairs)<=group['sessions']<=sum(p['sessions'] for p in pairs)
def cli(*args,ok=True):
    proc=subprocess.run([dist/'tokenscope.exe',*args,'--json'],capture_output=True,timeout=35,creationflags=subprocess.CREATE_NO_WINDOW)
    reply=json.loads(proc.stdout)
    if reply['ok']!=ok:
        raise ValueError((args[0],reply.get('error')))
    return reply.get('data')
p=None
process=None
try:
    if '--launch' in sys.argv:
        assert (dist/'isolated-test.txt').is_file(), 'Only launch the isolated test build'
        process=subprocess.Popen([dist/'TokenScope.Desktop.exe','--background'],creationflags=subprocess.CREATE_NO_WINDOW)
        time.sleep(2)
        assert process.poll() is None
    if process: time.sleep(2)
    for tries in range(60):
        status=cli('doctor')
        if not status['progress']['busy']: break
        time.sleep(1)
    print('health',status['totals'],status['progress'],flush=True)
    sources=cli('sources')
    assert len(sources)>0 and all('root' not in s for s in sources)
    print('sources',len(sources),flush=True)
    for args in [('usage',),('usage','--days','30'),('cache','--from','20:30','--to','20:35'),('compare','--channel','Codex','--days','90')]:
        before=time.perf_counter()
        d=cli(*args)
        t=d['total']
        print(args[0],t['requests'],len(d['series']),round(time.perf_counter()-before,2),flush=True)
        check_breakdown(d)
        print('channels / models / pairs',len(d['channels']),len(d['models']),len(d['channelModels']),flush=True)
    before_ms=int(time.time()*1000)
    rolling=cli('usage','--hours','24')
    assert rolling['end']-rolling['start']==86_400_000
    assert before_ms<=rolling['end']<=int(time.time()*1000)
    assert all(0<=r['bucket']<24 for r in rolling['series'])
    check_breakdown(rolling)
    bounded=cli('usage','--from',str(rolling['start']),'--to',str(rolling['end']))
    for field in ('total','channels','channelModels','models','projects'):
        assert bounded[field]==rolling[field],field
    if process:
        assert rolling['total']['requests']==40
        assert [r['bucket'] for r in rolling['series']]==[3,14,20,23]
        one=cli('usage','--hours','1')
        assert one['total']['requests']==10 and [r['bucket'] for r in one['series']]==[0]
        for arg in ('0','25','1.5'):
            cli('usage','--hours',arg,ok=False)
        cli('usage','--hours','24','--from','00:00',ok=False)
    cli('usage','--hours','24','--days','1',ok=False)
    print('Last 24 hours OK',rolling['total']['requests'],flush=True)
    historic=cli('usage','--days','3660')
    check_breakdown(historic)
    if process:
        assert (len(sources),len(historic['models']),len(historic['channelModels']))==(10,5,20)
        assert historic['total']['requests']==190
        cross=cli('usage','--channel',sources[0]['id'],'--model','model-shared','--days','7')
        check_breakdown(cross)
        assert cross['total']['requests']==6 and len(cross['channelModels'])==1
    print('all history',historic['total']['requests'],len(historic['channels']),len(historic['models']),len(historic['channelModels']),flush=True)
    rows=cli('sessions','search','--limit','5')
    assert rows['count']==status['totals']['sessions'] and len(rows['items'])==5
    for row in rows['items']:
        assert 'title' not in row
        detail=cli('sessions','get',row['id'])
        assert row['tokens']==detail['total']['tokens']
    print('sessions',rows['count'],flush=True)
    p=subprocess.Popen([dist/'tokenscope.exe','mcp'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,creationflags=subprocess.CREATE_NO_WINDOW)
    def rpc(op,params):
        p.stdin.write((json.dumps({'id':42,'jsonrpc':'2.0','method':op,'params':params})+'\n').encode())
        p.stdin.flush()
        res=json.loads(p.stdout.readline())
        assert res['id']==42 and res['jsonrpc']=='2.0'
        return res
    assert rpc('initialize',{'protocolVersion':'2025-11-25'})['result']['protocolVersion']=='2025-11-25'
    p.stdin.write(b'{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
    assert len(rpc('tools/list',{})['result']['tools'])==9
    assert not rpc('tools/call',{'name':'get_usage','arguments':{'days':7}})['result']['isError']
    for tool in ('get_usage','analyze_cache','compare_models'):
        result=rpc('tools/call',{'name':tool,'arguments':{'hours':24}})['result']
        assert not result['isError']
        report=json.loads(result['content'][0]['text'])['data']
        assert report['hours']==24 and report['end']-report['start']==86_400_000
    assert 'error' in rpc('tools/call',{'name':'messages'})
    print('MCP OK',flush=True)
    if '--readonly' in sys.argv:
        cli('sync',ok=False)
        cli('open','sessions',ok=False)
        print('read-only controls OK',flush=True)
finally:
    if p:
        p.stdin.close()
        try:p.wait(timeout=4)
        except subprocess.TimeoutExpired:p.kill();p.wait()
    if process and process.poll() is None:
        process.terminate()
        process.wait(timeout=8)
