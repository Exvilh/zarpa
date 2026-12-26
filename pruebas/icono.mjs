// Convierte docs/logo.svg en src/zarpa.ico con un navegador abierto con --depurar. Uso: node pruebas/icono.mjs <puerto> [vista.png]
import fs from 'fs';
const [, , P, vista] = process.argv, svg = fs.readFileSync('docs/logo.svg', 'utf8'), T = [256, 128, 64, 48, 40, 32, 24, 20, 16];
const l = (await (await fetch(`http://127.0.0.1:${P}/json`)).json()).find(t => t.type === 'page'), w = new WebSocket(l.webSocketDebuggerUrl);
await new Promise(r => w.onopen = r);
const ev = x => new Promise(r => { w.onmessage = e => r(JSON.parse(e.data).result.result.value); w.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { expression: x, returnByValue: true, awaitPromise: true } })); });
const pinta = `(async()=>{const T=${JSON.stringify(T)},i=new Image();i.src='data:image/svg+xml,'+encodeURIComponent(${JSON.stringify(svg.replace('<svg ', '<svg width="1024" height="1024" '))});await i.decode();
const una=n=>{const c=document.createElement('canvas');c.width=c.height=n;const x=c.getContext('2d');x.imageSmoothingQuality='high';let f=i,m=1024;while(m/2>=n*1.01){const k=document.createElement('canvas');k.width=k.height=m/=2;const q=k.getContext('2d');q.imageSmoothingQuality='high';q.drawImage(f,0,0,m,m);f=k}x.drawImage(f,0,0,n,n);return c};
const C=T.map(una);if(${!!vista}){const v=document.createElement('canvas');v.width=1000;v.height=290;const x=v.getContext('2d');x.fillStyle='#1b1512';x.fillRect(0,0,1000,290);x.fillStyle='#f3f3f3';x.fillRect(620,0,380,290);x.drawImage(C[0],16,16);let a=290;for(const c of C.slice(2)){x.drawImage(c,a,20+(a%2));a+=c.width+8}a=640;for(const c of C.slice(2)){x.drawImage(c,a,110);a+=c.width+8}x.imageSmoothingEnabled=false;x.drawImage(C[8],300,120,128,128);x.drawImage(C[5],450,120,128,128);return JSON.stringify([v.toDataURL()])}return JSON.stringify(C.map(c=>c.toDataURL()))})()`;
const r = JSON.parse(await ev(pinta)).map(u => Buffer.from(u.split(',')[1], 'base64'));
if (vista) fs.writeFileSync(vista, r[0]);
else {
  const h = Buffer.alloc(6 + 16 * T.length); h.writeUInt16LE(1, 2); h.writeUInt16LE(T.length, 4);
  let o = h.length;
  T.forEach((n, i) => { const e = 6 + 16 * i; h[e] = h[e + 1] = n % 256; h.writeUInt16LE(1, e + 4); h.writeUInt16LE(32, e + 6); h.writeUInt32LE(r[i].length, e + 8); h.writeUInt32LE(o, e + 12); o += r[i].length; });
  fs.writeFileSync('src/zarpa.ico', Buffer.concat([h, ...r]));
}
process.exit();
