# Zarpa

Navegador ligero para **Windows** y **Mac**: bloqueador propio, webs oscuras de noche y una página de inicio a tu gusto. Ocupa pocos megas porque usa el motor que ya trae cada sistema: WebView2 (Chromium) en Windows y WebKit (el de Safari) en Mac. Antes se llamaba Candil.

**[Instalar en Windows](#windows) · [Instalar en Mac](#mac)**

![Página de inicio de Zarpa](docs/inicio.jpg)

## Qué hace

- **A tu gusto.** Dieciocho temas de color o el tuyo propio, y cinco tonos de fondo, de negro puro a claro. El inicio admite trece fondos dibujados, un color liso o una imagen tuya.
- **Tus webs a mano.** El inicio enseña las que más usas, o las que tú pongas y ordenes. También admite widgets: el tiempo, notas, tareas, calendario, cuenta atrás y memoria.
- **Bloqueador propio.** Convierte listas públicas en reglas que el motor aplica solo, sin un proceso aparte. Quita anuncios de webs y de YouTube, y evita la espera de unos 5 segundos que YouTube impone a quien bloquea anuncios.
- **Modo oscuro propio.** Pinta de negro las webs que no tienen modo oscuro, atenúa las fotos claras que llevan texto encima y, al anochecer, baja la luz poco a poco.
- **Extensiones** (Windows). Se añaden desde la Chrome Web Store con el botón «Añadir a Zarpa», o desde un `.zip`, un `.crx` o una carpeta. Zarpa comprueba la firma, enseña los permisos antes de instalar y actualiza cada día las de la tienda.
- **Privacidad.** Bloquea cookies de terceros, disfraza los rasgos del equipo y limpia los enlaces. En Windows, además, cifra el DNS (Cloudflare con filtro de webs maliciosas, o Quad9) y corta la telemetría del motor.
- **Poca memoria.** Con 8 GB o menos se enciende solo un modo de ahorro: duerme las pestañas al minuto, o a los 15 segundos si hay más de cuatro, y descarga las olvidadas, salvo que tengan texto a medio escribir.
- **DRM.** Widevine y PlayReady en Windows, este último también por hardware (SL3000) si el equipo lo admite. FairPlay en Mac.
- **Contraseñas.** Pregunta si las guarda al iniciar sesión, las rellena cuando pulsas el campo e inventa una segura al crear una cuenta. Se guardan cifradas en tu equipo. Puedes traerlas de Chrome, Edge, Firefox o Safari y llevártelas cuando quieras.
- **Cuenta para sincronizar** (opcional). Ajustes, favoritos y webs del inicio, iguales en todos tus equipos con Windows o Mac. Se cifran antes de salir, y el servidor no puede leerlos. No pide correo. El historial, las contraseñas de las webs y las pestañas no se envían.
- **Se actualiza con un botón.** *Ajustes → Actualizar* baja la última versión de este repositorio, comprueba su huella y la instala. Las versiones de Windows y Mac se publican a la vez.

![Ajustes de Zarpa](docs/ajustes.jpg)

## Instalar

### Windows

1. Instala el [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) si no lo tienes.
2. Baja `Zarpa.zip` de la [última versión](../../releases/latest), descomprímelo y abre `Zarpa.exe`.

Hace falta Windows 10 u 11 de 64 bits. El motor WebView2 viene con Windows 11 y con casi todos los Windows 10; si falta, está en [la web de Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/). El programa no está firmado, así que Windows puede avisar la primera vez.

### Mac

Hace falta macOS 13 (Ventura) o posterior. Vale para Mac con chip Apple y con Intel, y no hay que instalar nada más.

1. Baja `Zarpa-mac.zip` de la [última versión](../../releases/latest) y ábrelo.
2. Arrastra **Zarpa** a la carpeta **Aplicaciones**. Desde otra carpeta no podrá actualizarse.
3. Ábrela. macOS dirá que no puede comprobar quién la ha hecho, porque Zarpa no paga el certificado de Apple. Cierra el aviso sin moverla a la papelera.
4. Ve a *Ajustes del Sistema → Privacidad y seguridad*, baja hasta *Seguridad* y pulsa **Abrir igualmente**. Te pedirá tu contraseña. El botón está ahí [durante una hora](https://support.apple.com/es-es/guide/mac-help/mh40617/mac) desde que intentas abrirla.

Solo hay que hacerlo una vez. Después se actualiza sola desde *Ajustes → Actualizar*.

La versión de Mac usa el motor de Safari, y eso cambia algunas cosas:

| | Windows | Mac |
|---|---|---|
| Bloqueador, modo oscuro, temas, inicio y widgets | sí | sí |
| Extensiones de la Chrome Web Store | sí | no |
| DRM | Widevine y PlayReady | FairPlay, el de Safari |
| Ver las contraseñas guardadas | pide Windows Hello, si está configurado | pide la huella o la contraseña del Mac |
| DNS cifrado dentro del navegador | sí | no, usa el del sistema |

## Medidas

En un PC con Windows y 32 GB, el 26 de diciembre de 2026, frente a la versión 1.0.0.

| | 1.0.0 | 2.0.0 |
|---|---|---|
| Trabajo del procesador en tres páginas de prueba (frenado ×3) | 6,9 / 10,8 / 22,5 s | 3,8 / 3,2 / 6,6 s |
| Abrir una pestaña nueva | 155 ms | 86 ms |
| Volver atrás | recarga la página | al instante |
| Ocho webs abiertas | 2.263 MB | 2.049 MB |
| Ocho webs, modo ahorro, a los 20 s | 1.844 MB | 1.276 MB |
| Ocho webs, modo ahorro, al minuto | 1.306 MB | 1.145 MB |
| Abrir un vídeo de YouTube (mediana de nueve) | 1,8 s | 1,7 s |

La 2.1.0, con la página de inicio nueva en reposo, ocupa unos 20 MB más que la 2.0.0 (161 frente a 142 MB). Las animaciones no gastan procesador cuando nada se mueve.

El modo de ahorro se probó haciendo creer al navegador que había 4 GB (`--memoria=4`), no en un equipo de 4 GB de verdad.

## Límites

- **SmartScreen viene apagado** para no enviar a Microsoft lo que visitas. A cambio, no hay avisos de estafas ni de descargas peligrosas. Se enciende en *Ajustes*.
- Para volver atrás al instante, las dos últimas páginas se guardan en memoria hasta tres minutos.
- **La versión de Mac se prueba en los Mac de GitHub**, no en uno de casa. Allí navega, bloquea, oscurece, reproduce vídeo y descarga. YouTube no deja reproducir desde esos servidores, así que los anuncios de sus vídeos no se han podido comprobar en Mac.
- La primera vez en Mac, el bloqueador tarda unos segundos en estar listo. Mientras tanto se puede navegar, pero algún anuncio aparecerá.
- **Las contraseñas de las webs no se sincronizan.** Para pasarlas de un equipo a otro, expórtalas e impórtalas. El archivo exportado no va cifrado: bórralo después.
- **Si no tienes Windows Hello**, cualquiera que use tu sesión de Windows abierta puede ver las contraseñas en Ajustes.
- **En el Mac, tras cada actualización,** macOS pregunta si Zarpa puede usar el Llavero. Pulsa *Permitir siempre*. Ocurre porque la aplicación no lleva firma de Apple.
- **Los formularios metidos dentro de otra web** (en un marco, como el del ID de Apple) no se rellenan solos.
- **Si olvidas la contraseña de la cuenta, no se puede recuperar.** Tampoco lo guardado en el servidor, porque nadie más tiene la clave. Lo que hay en tus equipos no se pierde.
- No todas las extensiones funcionan: el motor admite solo parte de lo que ofrece Chrome, y solo Manifest V3.
- Netflix, Disney+ y similares no se han probado con una cuenta. Sí los sistemas de DRM que usan, con vídeos de prueba.
- El botón de actualizar existe desde la 2.0.0: quien tenga Candil 1.0.0 debe bajar Zarpa a mano una vez. Conserva sus datos.
- YouTube cambia a menudo. Las listas se renuevan solas cada cuatro días, pero algún anuncio puede colarse mientras tanto.
- Google sigue siendo el buscador, y Google ve lo que buscas en él.

## Compilar

Para Windows, con el SDK de .NET 10:

```powershell
dotnet publish src -c Release -o app
```

Para Mac, con Xcode y el SDK de .NET 10: `bash mac/compila.sh`. Al subir una etiqueta `vX.Y.Z`, GitHub compila las dos versiones y las publica juntas.

`servidor/` es el servidor de cuentas para sincronizar varios equipos. Zarpa solo se conecta a él si creas una cuenta. [Cómo funciona](servidor/LEEME.md).

`pruebas/trampas.cjs` (Node) comprueba el bloqueador, `pruebas/firma.cs` la firma de las extensiones y `pruebas/empaqueta.sh` rehace las listas que van dentro.

## Licencia

[GPL-3.0](LICENSE). `src/escudo.zip` contiene reglas derivadas de [EasyList, EasyPrivacy y EasyList Spanish](https://easylist.to/) (GPL-3.0 o CC BY-SA 3.0) y de [uBlock filters](https://github.com/uBlockOrigin/uAssets) (GPL-3.0), convertidas al formato de Zarpa.

El tiempo del widget viene de [Open-Meteo](https://open-meteo.com/) (CC BY 4.0). Zarpa no tiene relación con Google, Microsoft, Apple ni YouTube.
