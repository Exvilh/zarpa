import json,sys
t=open(sys.argv[1]).read().split('\n',1); b=json.loads(t[1]); im=b.get('usedImages',[])
print('EXC',b.get('exception'),b.get('termination'),json.dumps(b.get('asi'))[:600])
def fr(fs,n):
    for f in fs[:n]: print('   ',im[f['imageIndex']].get('name'),f.get('symbol'),f.get('symbolLocation'))
if b.get('lastExceptionBacktrace'): print('  excepción:'); fr(b['lastExceptionBacktrace'],25)
print('  hilo:'); fr(b['threads'][b.get('faultingThread',0)]['frames'],30)
