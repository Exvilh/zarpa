# Servidor de cuentas de Zarpa

Guarda, por cada cuenta, una caja cifrada de hasta 1 MB. No puede abrirla: la contraseña no sale del equipo y aquí solo llega una clave derivada de ella, que sirve para entrar pero no para leer. No pide correo y no guarda registros de quién se conecta.

## Ponerlo en marcha

Funciona en Cloudflare Workers, cuyo plan gratuito basta para empezar.

1. Crea una cuenta en [Cloudflare](https://dash.cloudflare.com/sign-up).
2. En esta carpeta:

   ```
   npm install
   npx wrangler login
   npx wrangler deploy
   ```

3. Copia la dirección que sale al final (`https://zarpa-cuentas.….workers.dev`) en `direccion.txt`. Mientras ese archivo esté vacío, Zarpa no enseña la sección *Cuenta*.

Para probarlo sin publicar nada: `npm run dev`, después `npm run prueba`, y abre Zarpa con `--cuentas=http://127.0.0.1:8787`.

## Cómo se cifra

Para hacer una aplicación compatible (Android, iPhone…) hay que seguir esto al pie de la letra. `pruebas/cuenta.mjs` trae un ejemplo fijo para comprobarlo.

- `nombre`: sin espacios alrededor, en Unicode NFC y en minúsculas. `contraseña`: en NFC.
- `cuenta` = base64url(SHA-256(`"zarpa-cuenta:" + nombre`)). Es lo único que el servidor sabe del nombre.
- `maestra` = PBKDF2-SHA-256(contraseña, sal = SHA-256(`"zarpa-sal:" + nombre`), 600.000 vueltas, 32 bytes).
- `clave para entrar` = base64url(HMAC-SHA-256(maestra, `"entrar"`)); `clave para leer` = HMAC-SHA-256(maestra, `"leer"`).
- `caja` = base64(12 bytes al azar + AES-256-GCM(clave para leer, datos, añadido = cuenta) + etiqueta de 16 bytes).

Los datos son `{"f":1,"cosas":{"<nombre>":{"t":<cuándo cambió, en ms>,"d":"<valor, o null si se quitó>"}}}`. Al mezclar gana, cosa por cosa, el `t` mayor. Los nombres que no se conozcan se conservan como están.

| Nombre | Valor |
|---|---|
| `aj:<ajuste>` | el ajuste: texto, número, o `1` y `0` |
| `fav:<dirección>`, `web:<dirección>` | posición, salto de línea y título |
| `oculta:<web>`, `claro:<web>`, `anuncios:<web>` | vacío |

## Peticiones

Todas llevan la cabecera `Zarpa-Cuenta: <cuenta>`; las cuatro últimas, además, `Authorization: Bearer <llave>`.

| | Envía | Devuelve |
|---|---|---|
| `POST /cuenta` | `{"clave"}` | `{"llave","version"}`, o 409 si el nombre existe |
| `POST /entrar` | `{"clave"}` | `{"llave","version"}`, 403, o 429 tras diez fallos |
| `GET /datos` | `If-None-Match: "<version>"` | `{"version","caja"}`, o 304 si no hay cambios |
| `PUT /datos` | `{"version","caja"}` | `{"version"}`, o 409 si otro equipo guardó antes: hay que leer, mezclar y repetir |
| `POST /salir` | `{}` | cierra la sesión de ese equipo |
| `DELETE /cuenta` | | borra todo |
