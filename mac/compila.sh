#!/bin/bash
# Compila Zarpa para Mac (Apple y Intel) y la deja en mac/sal/Zarpa-mac.zip. Hace falta un Mac con Xcode y .NET 10.
set -euo pipefail
cd "$(dirname "$0")/.."
V=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Zarpa.csproj) # la misma versión que en Windows
S=mac/sal; A=$S/Zarpa.app; C=$A/Contents
mkdir -p "$C/MacOS" "$C/Helpers" "$C/Resources/ui" "$S/icono.iconset"

for a in arm64 x86_64; do swiftc -O -swift-version 5 -target $a-apple-macos13.0 mac/fuente/*.swift -o $S/Zarpa-$a & done; for j in $(jobs -p); do wait "$j"; done # wait con número: así se entera si falla
lipo -create $S/Zarpa-arm64 $S/Zarpa-x86_64 -output "$C/MacOS/Zarpa"; strip "$C/MacOS/Zarpa" 2>/dev/null

for r in arm64 x64; do dotnet publish mac/listas -c Release -r osx-$r -o $S/listas-$r -p:BaseIntermediateOutputPath="$PWD/$S/obj-$r/" -v q -nologo & done; for j in $(jobs -p); do wait "$j"; done
lipo -create $S/listas-arm64/zarpa-listas $S/listas-x64/zarpa-listas -output "$C/Helpers/zarpa-listas"; strip "$C/Helpers/zarpa-listas" 2>/dev/null
codesign -f -s - "$C/Helpers/zarpa-listas"

sed "s/VERSION/$V/" mac/Info.plist > "$C/Info.plist"; cp LICENSE "$C/Resources/"; cp servidor/direccion.txt "$C/Resources/cuentas.txt"
cp src/ui/{inicio,ajustes,historial}.html src/ui/{base,fondos}.css src/ui/{widgets,claves}.js mac/ui/noche.js src/escudo/{guardia,youtube}.js "$C/Resources/ui/"
for n in 16 32 128 256 512; do sips -z $n $n mac/icono.png --out $S/icono.iconset/icon_${n}x$n.png >/dev/null; sips -z $((n*2)) $((n*2)) mac/icono.png --out $S/icono.iconset/icon_${n}x$n@2x.png >/dev/null; done
iconutil -c icns $S/icono.iconset -o "$C/Resources/Zarpa.icns"
"$C/Helpers/zarpa-listas" "$C/Resources/listas" | tail -6

codesign -f -s - "$A"; codesign --verify --deep --strict "$A"
ditto -c -k --keepParent "$A" $S/Zarpa-mac.zip
echo "Zarpa $V: $(du -h $S/Zarpa-mac.zip | cut -f1)"; lipo -archs "$C/MacOS/Zarpa"
