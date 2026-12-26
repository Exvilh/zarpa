# Zarpa

Navegador para Windows con fondo negro de noche, bloqueador propio, temas de color y DRM completo. Ocupa 4 MB, porque usa el motor WebView2 (Chromium) que Windows ya trae. Antes se llamaba Candil.

![Página de inicio de Zarpa](docs/inicio.jpg)

## Qué hace

- **A tu gusto.** Doce temas de color, el tuyo propio o uno distinto cada día. La página de inicio admite seis fondos dibujados o una imagen tuya.
- **Bloqueador propio.** Convierte listas públicas en reglas que el motor aplica solo, sin un proceso aparte. Quita anuncios de webs y de YouTube, y evita la espera de unos 5 segundos que YouTube impone a quien bloquea anuncios.
- **Modo oscuro propio.** Pinta de negro las webs que no tienen modo oscuro, atenúa las fotos claras que llevan texto encima y, al anochecer, baja la luz poco a poco.
- **Extensiones.** Se añaden desde la Chrome Web Store con el botón «Añadir a Zarpa», o desde un `.zip`, un `.crx` o una carpeta. Zarpa comprueba la firma, enseña los permisos antes de instalar y actualiza cada día las de la tienda.
- **Privacidad.** Bloquea cookies de terceros, cifra el DNS (Cloudflare con filtro de webs maliciosas, o Quad9), disfraza los rasgos del equipo, limpia los enlaces y corta la telemetría del motor.
- **Poca memoria.** Con 8 GB o menos se enciende solo un modo de ahorro: duerme las pestañas al minuto, o a los 15 segundos si hay más de cuatro, y descarga las olvidadas, salvo que tengan texto a medio escribir.
- **DRM.** Widevine y PlayReady, este último también por hardware (SL3000) si el equipo lo admite.
- **Se actualiza con un botón.** *Ajustes → Actualizar* baja la última versión de este repositorio, comprueba su huella y la instala.

![Ajustes de Zarpa](docs/ajustes.jpg)

## Instalar

1. Instala el [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) si no lo tienes.
2. Baja `Zarpa.zip` de la [última versión](../../releases/latest), descomprímelo y abre `Zarpa.exe`.

Hace falta Windows 10 u 11 de 64 bits. El motor WebView2 viene con Windows 11 y con casi todos los Windows 10; si falta, está en [la web de Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/). El programa no está firmado, así que Windows puede avisar la primera vez.

## Medidas

En un PC con 32 GB, el 26 de diciembre de 2026, frente a la versión 1.0.0.

| | 1.0.0 | 2.0.0 |
|---|---|---|
| Trabajo del procesador en tres páginas de prueba (frenado ×3) | 6,9 / 10,8 / 22,5 s | 3,8 / 3,2 / 6,6 s |
| Abrir una pestaña nueva | 155 ms | 86 ms |
| Volver atrás | recarga la página | al instante |
| Ocho webs abiertas | 2.263 MB | 2.049 MB |
| Ocho webs, modo ahorro, a los 20 s | 1.844 MB | 1.276 MB |
| Ocho webs, modo ahorro, al minuto | 1.306 MB | 1.145 MB |
| Abrir un vídeo de YouTube (mediana de nueve) | 1,8 s | 1,7 s |

El modo de ahorro se probó haciendo creer al navegador que había 4 GB (`--memoria=4`), no en un equipo de 4 GB de verdad.

## Límites

- **SmartScreen viene apagado** para no enviar a Microsoft lo que visitas. A cambio, no hay avisos de estafas ni de descargas peligrosas. Se enciende en *Ajustes*.
- Para volver atrás al instante, las dos últimas páginas se guardan en memoria hasta tres minutos.
- No todas las extensiones funcionan: el motor admite solo parte de lo que ofrece Chrome, y solo Manifest V3.
- Netflix, Disney+ y similares no se han probado con una cuenta. Sí los sistemas de DRM que usan, con vídeos de prueba.
- El botón de actualizar existe desde la 2.0.0: quien tenga Candil 1.0.0 debe bajar Zarpa a mano una vez. Conserva sus datos.
- YouTube cambia a menudo. Las listas se renuevan solas cada cuatro días, pero algún anuncio puede colarse mientras tanto.
- Google sigue siendo el buscador, y Google ve lo que buscas en él.

## Compilar

Con el SDK de .NET 10:

```powershell
dotnet publish src -c Release -o app
```

`pruebas/trampas.cjs` (Node) comprueba el bloqueador, `pruebas/firma.cs` la firma de las extensiones y `pruebas/empaqueta.sh` rehace las listas que van dentro.

## Licencia

[GPL-3.0](LICENSE). `src/escudo.zip` contiene reglas derivadas de [EasyList, EasyPrivacy y EasyList Spanish](https://easylist.to/) (GPL-3.0 o CC BY-SA 3.0) y de [uBlock filters](https://github.com/uBlockOrigin/uAssets) (GPL-3.0), convertidas al formato de Zarpa.

Zarpa no tiene relación con Google, Microsoft ni YouTube.
