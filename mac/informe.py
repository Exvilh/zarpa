# Resume un informe de cierre de macOS (.ips): por qué se cerró Zarpa y qué estaba haciendo.
import json, subprocess, sys
b = json.loads(open(sys.argv[1]).read().split('\n', 1)[1]); im = b.get('usedImages', []); arch = 'arm64' if 'ARM' in b.get('cpuType', '') else 'x86_64'
print('CIERRE', b.get('exception'), b.get('termination'), json.dumps(b.get('asi'))[:800])
def fila(fs):
    for f in fs[:30]:
        i = im[f['imageIndex']]; s = f.get('symbol')
        if i.get('name') == 'Zarpa': s = subprocess.run(['atos', '-o', 'mac/sal/Zarpa-' + arch, '-arch', arch, '-offset', hex(f['imageOffset'])], capture_output=True, text=True).stdout.strip() or s
        print('   ', i.get('name'), s or hex(f['imageOffset']), f.get('symbolLocation', ''))
if b.get('lastExceptionBacktrace'): print('  excepción:'); fila(b['lastExceptionBacktrace'])
print('  hilo:'); fila(b['threads'][b.get('faultingThread', 0)]['frames'])
