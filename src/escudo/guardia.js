// Contra la huella digital: cada web ve un equipo corriente, y un dibujo o sonido con un grano distinto al de las demás.
(() => {
  const clave = /*CLAVE*/1;
  let sitio = location.hostname;
  try { if (location.ancestorOrigins.length) sitio = new URL(location.ancestorOrigins[location.ancestorOrigins.length - 1]).hostname; } catch { }
  let k = clave | 0;
  for (const c of sitio.split('.').slice(-2).join('.')) k = Math.imul(k ^ c.charCodeAt(0), 0x01000193);
  k = (k ^ (k >>> 15)) >>> 0;

  const lee = (o, n, v) => { const d = o && Object.getOwnPropertyDescriptor(o, n); if (d?.get) Object.defineProperty(o, n, { ...d, get: new Proxy(d.get, { apply: (f, t, a) => { Reflect.apply(f, t, a); return v; } }) }); };
  const envuelve = (o, n, f) => { if (o && typeof o[n] === 'function') o[n] = new Proxy(o[n], { apply: f }); };

  Object.defineProperty(Navigator.prototype, 'globalPrivacyControl', { get: () => true, enumerable: true, configurable: true });
  lee(Navigator.prototype, 'hardwareConcurrency', 8);
  lee(Navigator.prototype, 'deviceMemory', 8);
  delete Navigator.prototype.getBattery;

  // ── Dibujos: se altera en 1/255 un píxel de cada 61. No se nota, pero cambia la huella. ──
  function grano(d, w, h, x0 = 0, y0 = 0) {
    if (w * h < 64 || w * h > 1.7e7) return;
    for (let y = 0; y < h; y++) for (let x = (((k - (x0 + (y + y0) * 37)) % 61) + 61) % 61; x < w; x += 61) {
      const i = (y * w + x) * 4;
      if (d[i + 3] === 255) d[i + (k >>> 8) % 3] ^= 1;
    }
  }
  const gid = CanvasRenderingContext2D.prototype.getImageData, put = CanvasRenderingContext2D.prototype.putImageData, dib = CanvasRenderingContext2D.prototype.drawImage, { getContext } = HTMLCanvasElement.prototype;
  const nuevo = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; return c; };
  function copia(c) {
    if (!c.width || !c.height || c.width * c.height > 1.7e7) return null;
    try {
      const n = nuevo(c.width, c.height), x = getContext.call(n, '2d');
      dib.call(x, c, 0, 0);
      const d = gid.call(x, 0, 0, n.width, n.height);
      grano(d.data, n.width, n.height); put.call(x, d, 0, 0);
      return n;
    } catch { return null; } // lienzo con imágenes de otra web: que falle como siempre
  }
  for (const C of [CanvasRenderingContext2D, self.OffscreenCanvasRenderingContext2D]) envuelve(C?.prototype, 'getImageData', (f, t, a) => { const r = Reflect.apply(f, t, a); if (r.data instanceof Uint8ClampedArray) grano(r.data, r.width, r.height, a[0] | 0, a[1] | 0); return r; });
  const tarjeta = C => {
    if (!C) return;
    // Una de las tarjetas más corrientes: identifica poco y las webs no bajan la calidad.
    envuelve(C.prototype, 'getParameter', (f, t, a) => { const r = Reflect.apply(f, t, a); return !r ? r : a[0] === 37445 ? 'Google Inc. (NVIDIA)' : a[0] === 37446 ? 'ANGLE (NVIDIA, NVIDIA GeForce RTX 3060 (0x00002504) Direct3D11 vs_5_0 ps_5_0, D3D11)' : r; });
    envuelve(C.prototype, 'readPixels', (f, t, a) => { const r = Reflect.apply(f, t, a); if (a[6] instanceof Uint8Array) grano(a[6], a[2], a[3], a[0], a[1]); return r; });
  };
  // Preparar la parte 3D cuesta un milisegundo por marco y casi ninguno la usa: en los marcos se espera a que la pidan.
  if (self === top) { tarjeta(self.WebGLRenderingContext); tarjeta(self.WebGL2RenderingContext); }
  else {
    const hechos = new Set(), alPedir = (f, t, a) => {
      const n = /webgl2/i.test(a[0]) ? 'WebGL2RenderingContext' : /webgl/i.test(a[0]) ? 'WebGLRenderingContext' : '';
      if (n && !hechos.has(n)) { hechos.add(n); tarjeta(self[n]); }
      return Reflect.apply(f, t, a);
    };
    envuelve(HTMLCanvasElement.prototype, 'getContext', alPedir);
    envuelve(self.OffscreenCanvas?.prototype, 'getContext', alPedir);
  }
  for (const m of ['toDataURL', 'toBlob']) envuelve(HTMLCanvasElement.prototype, m, (f, t, a) => Reflect.apply(f, copia(t) ?? t, a));
  const g = 1 + ((k % 1999) - 999) * 1e-9 * 40;
  envuelve(self.OfflineAudioContext?.prototype, 'startRendering', (f, t, a) => {
    t.addEventListener('complete', e => { for (let c = 0; c < e.renderedBuffer.numberOfChannels; c++) { const d = e.renderedBuffer.getChannelData(c); for (let i = 0; i < d.length; i++) d[i] *= g; } }, { once: true });
    return Reflect.apply(f, t, a).then(b => new Promise(ok => setTimeout(ok, 0, b)));
  });
})();
