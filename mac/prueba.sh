#!/bin/bash
# Usa la aplicación como lo haría una persona y comprueba el resultado. Deja capturas en pru/.
mkdir -p pru datos
(cd servidor && npm install --no-audit --no-fund --ignore-scripts >/dev/null && WRANGLER_SEND_METRICS=false npx wrangler dev --ip 127.0.0.1 --port 8787 >/tmp/servidor.log 2>&1) &
S=$!
node pruebas/acceso.mjs 8790 & L=$!
for i in $(seq 60); do curl -s -o /dev/null http://127.0.0.1:8787/ && break; sleep 1; done
perl -e 'alarm 420; exec @ARGV' "$1/Contents/MacOS/Zarpa" --prueba="$PWD/pru" --datos="$PWD/datos" --cuentas=http://127.0.0.1:8787 2>&1 | tee pru/resultado.txt | grep -v "^20"
R=${PIPESTATUS[0]}; pkill -P $S; kill $L; exit $R
