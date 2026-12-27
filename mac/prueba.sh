#!/bin/bash
# Usa la aplicación como lo haría una persona y comprueba el resultado. Deja capturas en pru/.
mkdir -p pru datos
(cd servidor && npm install --no-audit --no-fund --ignore-scripts >/dev/null && WRANGLER_SEND_METRICS=false npx wrangler dev --ip 127.0.0.1 --port 8787 >/tmp/servidor.log 2>&1) &
S=$!
node pruebas/acceso.mjs 8790 & L=$!
for i in $(seq 60); do curl -s -o /dev/null http://127.0.0.1:8787/ && break; sleep 1; done
touch /tmp/marca
perl -e 'alarm 420; exec @ARGV' "$1/Contents/MacOS/Zarpa" --prueba="$PWD/pru" --datos="$PWD/datos" --cuentas=http://127.0.0.1:8787 2>&1 | tee pru/resultado.txt | grep -v "^20"
R=${PIPESTATUS[0]}; pkill -P $S; kill $L
if [ $R -gt 1 ]; then # se ha cerrado sola: el informe de macOS dice dónde
  for i in $(seq 15); do F=$(find ~/Library/Logs/DiagnosticReports -name 'Zarpa*.ips' -newer /tmp/marca 2>/dev/null | head -1); [ -n "$F" ] && break; sleep 2; done
  [ -n "$F" ] && { sleep 1; python3 mac/informe.py "$F" | tee pru/cierre.txt; }
fi
exit $R
