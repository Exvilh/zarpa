// Comprueba desde fuera que la cuenta se cifra como está escrito: node pruebas/cuenta.mjs [servidor nombre contraseña]
// Sin argumentos, saca el ejemplo fijo que también comprueban los programas.
import { createHash, createHmac, pbkdf2Sync, createDecipheriv, createCipheriv } from 'node:crypto';
const sha = s => createHash('sha256').update(s).digest();
export const claves = (u, p) => { const m = pbkdf2Sync(p.normalize(), sha('zarpa-sal:' + u), 600000, 32, 'sha256'), h = t => createHmac('sha256', m).update(t).digest(); return { id: sha('zarpa-cuenta:' + u).toString('base64url'), entrar: h('entrar').toString('base64url'), leer: h('leer') }; };
const [S, u, p] = process.argv.slice(2);
if (S) {
  const k = claves(u.toLowerCase(), p), cab = { 'Zarpa-Cuenta': k.id }, e = await (await fetch(S + '/entrar', { method: 'POST', headers: cab, body: JSON.stringify({ clave: k.entrar }) })).json();
  const d = await (await fetch(S + '/datos', { headers: { ...cab, Authorization: 'Bearer ' + e.llave } })).json(), b = Buffer.from(d.caja, 'base64');
  const c = createDecipheriv('aes-256-gcm', k.leer, b.subarray(0, 12)); c.setAAD(Buffer.from(k.id)); c.setAuthTag(b.subarray(-16));
  console.log(Object.keys(JSON.parse(c.update(b.subarray(12, -16), null, 'utf8') + c.final('utf8')).cosas).length, 'cosas');
} else {
  const k = claves('ana', 'una frase larga ñ 7'), n = Buffer.alloc(12, 7), c = createCipheriv('aes-256-gcm', k.leer, n); c.setAAD(Buffer.from(k.id));
  const x = Buffer.concat([n, c.update('{"f":1,"cosas":{"aj:Theme":{"t":5,"d":"añil"},"web:https://a.es/":{"t":6,"d":null}}}', 'utf8'), c.final()]);
  console.log(k.entrar); console.log(Buffer.concat([x, c.getAuthTag()]).toString('base64'));
}
