// El servidor de la cuenta de Zarpa. Guarda, por cada cuenta, una caja cifrada que no puede abrir:
// la contraseña nunca sale del equipo y aquí solo llega una clave derivada de ella, que sirve para entrar pero no para leer.
import { DurableObject } from 'cloudflare:workers';

const MAX = 1_000_000;                 // tamaño de la caja, en letras
const EQUIPOS = 20, INTENTOS = 10, ESPERA = 15 * 60e3;
const ID = /^[A-Za-z0-9_-]{43}$/;      // 32 bytes en base64url
const texto = new TextEncoder();
const b64 = b => btoa(String.fromCharCode(...new Uint8Array(b))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
const huella = async s => b64(await crypto.subtle.digest('SHA-256', texto.encode(s)));
const igual = (a, b) => { let d = a.length ^ b.length; for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i); return d === 0; };
const di = (codigo, cuerpo = {}) => Response.json(cuerpo, { status: codigo, headers: { 'Cache-Control': 'no-store' } });

export default {
  async fetch(q, env) {
    const u = new URL(q.url);
    if (u.pathname === '/') return new Response('Servidor de cuentas de Zarpa\n');
    const id = q.headers.get('Zarpa-Cuenta') || '';
    if (!['/cuenta', '/entrar', '/salir', '/datos'].includes(u.pathname) || !ID.test(id)) return di(404, { error: 'ruta' });
    if (+q.headers.get('Content-Length') > MAX + 2000) return di(413, { error: 'grande' });
    // Crear cuentas y probar contraseñas: pocas veces por minuto desde el mismo sitio.
    if (q.method === 'POST' && env.FRENO && !(await env.FRENO.limit({ key: q.headers.get('CF-Connecting-IP') || 'x' })).success) return di(429, { error: 'espera' });
    return env.CUENTAS.get(env.CUENTAS.idFromName(id)).fetch(q);
  }
};

/// Una cuenta. Sus peticiones pasan de una en una, así que dos equipos no pueden pisarse.
export class Cuenta extends DurableObject {
  async fetch(q) {
    const ruta = new URL(q.url).pathname, s = this.ctx.storage, c = await s.get('cuenta');
    let m = {};
    if (q.method === 'POST' || q.method === 'PUT') {
      const t = await q.text();
      if (t.length > MAX + 1000) return di(413, { error: 'grande' });
      try { m = JSON.parse(t); } catch { return di(400, { error: 'formato' }); }
      if (!m || typeof m !== 'object') return di(400, { error: 'formato' });
    }

    if (q.method === 'POST' && (ruta === '/cuenta' || ruta === '/entrar')) {
      if (typeof m.clave !== 'string' || !ID.test(m.clave)) return di(400, { error: 'formato' });
      if (ruta === '/cuenta') {
        if (c) return di(409, { error: 'existe' });
        const sal = b64(crypto.getRandomValues(new Uint8Array(16)));
        await s.put('cuenta', { sal, clave: await huella(sal + m.clave), version: 0, equipos: [], fallos: 0, hasta: 0 });
      } else {
        // La misma respuesta si no existe que si la contraseña está mal: así no se puede averiguar quién tiene cuenta.
        if (!c) return di(403, { error: 'clave' });
        if (c.hasta > Date.now()) return di(429, { error: 'espera' });
        if (!igual(await huella(c.sal + m.clave), c.clave)) {
          if (++c.fallos >= INTENTOS) { c.fallos = 0; c.hasta = Date.now() + ESPERA; }
          await s.put('cuenta', c);
          return di(403, { error: 'clave' });
        }
      }
      const n = await s.get('cuenta'), llave = b64(crypto.getRandomValues(new Uint8Array(32)));
      n.fallos = 0;
      n.equipos.push({ llave: await huella(llave), visto: Date.now() });
      if (n.equipos.length > EQUIPOS) n.equipos.sort((a, b) => b.visto - a.visto).length = EQUIPOS;
      await s.put('cuenta', n);
      return di(200, { llave, version: n.version });
    }

    // De aquí en adelante, solo con la llave que se dio al entrar.
    const h = await huella((q.headers.get('Authorization') || '').replace(/^Bearer /, ''));
    const e = c?.equipos.find(x => igual(x.llave, h));
    if (!e) return di(401, { error: 'llave' });
    if (Date.now() - e.visto > 864e5) { e.visto = Date.now(); await s.put('cuenta', c); }

    if (ruta === '/datos' && q.method === 'GET') {
      if (q.headers.get('If-None-Match') === `"${c.version}"`) return new Response(null, { status: 304 });
      return di(200, { version: c.version, caja: (await s.get('caja')) ?? null });
    }
    if (ruta === '/datos' && q.method === 'PUT') {
      if (typeof m.caja !== 'string' || !/^[A-Za-z0-9+/=]+$/.test(m.caja)) return di(400, { error: 'formato' });
      if (m.version !== c.version) return di(409, { error: 'version', version: c.version });
      c.version++;
      await s.put({ cuenta: c, caja: m.caja });
      return di(200, { version: c.version });
    }
    if (ruta === '/salir' && q.method === 'POST') {
      c.equipos = m.todos === true ? [] : c.equipos.filter(x => x !== e);
      await s.put('cuenta', c);
      return di(200);
    }
    if (ruta === '/cuenta' && q.method === 'DELETE') { await s.deleteAll(); return di(200); }
    return di(405, { error: 'ruta' });
  }
}
