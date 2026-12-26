#!/bin/bash
# Compila Zarpa y deja dentro las listas ya convertidas. Uso: pruebas/empaqueta.sh <carpeta con las 8 listas>
set -e
L="$1"; T="$(cygpath -m "$(mktemp -d)")"
dotnet publish src -c Release -o app -v q -nologo
timeout 90 ./app/Zarpa.exe "--datos=$T" "--compilar=$L"
python - "$T/extensiones/escudo.nuevo" src/escudo.zip <<'P'
import sys, zipfile, os
d, z = sys.argv[1:]
with zipfile.ZipFile(z, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as o:
    for b, _, fs in os.walk(d):
        for f in sorted(fs):
            p = os.path.join(b, f); o.write(p, os.path.relpath(p, d).replace('\\', '/'))
P
dotnet publish src -c Release -o app -v q -nologo
grep -E 'reglas de red|generales' "$T/compilado.txt"
rm -rf "$T"
