// Modo oscuro de Candil. Chromium invierte los colores al pintar; esto remata lo que él no hace:
// fondos grandes en negro puro, logos e iconos oscuros aclarados, y la luz cálida por encima.
(() => {
  if (location.hostname === 'candil.internal' || !/^(https?|file):$/.test(location.protocol)) return;
  let luz = /*LUZ*/0;
  const raiz = () => document.documentElement, arriba = window === window.top;
  const hoja = new CSSStyleSheet();
  hoja.replaceSync('html[candil] [candil-negro],html[candil][candil-negro]{background-color:#000!important}' +
    'html[candil] [candil-vuelta]{filter:invert(1) hue-rotate(180deg)!important}');

  const rgb = c => { const m = c.match(/^rgba?\(([\d.]+), ([\d.]+), ([\d.]+)(?:, ([\d.]+))?\)$/); return m && { r: +m[1], g: +m[2], b: +m[3], a: m[4] === undefined ? 1 : +m[4] }; };
  const brillo = c => .3 * c.r + .59 * c.g + .11 * c.b;
  const gris = c => Math.max(c.r, c.g, c.b) - Math.min(c.r, c.g, c.b) < 60;

  // ¿Está el motor oscureciendo esta página? No lo hace si la web ya trae tema oscuro propio.
  function oscurecida() {
    if (/dark/.test(getComputedStyle(raiz()).colorScheme)) return false;
    const d = document.createElement('div');
    d.style.cssText = 'display:none;color-scheme:light;background-color:canvas';
    raiz().append(d);
    const c = getComputedStyle(d).backgroundColor;
    d.remove();
    return c !== 'rgb(255, 255, 255)';
  }

  // ── Fondos ──
  function fondos() {
    const b = document.body, h = raiz();
    if (!b) return;
    const w = innerWidth, a = innerHeight, transp = e => { const c = rgb(getComputedStyle(e).backgroundColor); return !c || c.a === 0; };
    if (transp(h) && transp(b)) h.setAttribute('candil-negro', '');
    let capa = [h, b];
    for (let n = 0; n < 9 && capa.length; n++) {
      const sig = [];
      for (const e of capa) {
        const r = e.getBoundingClientRect(), base = e === h || e === b;
        if (!base && (r.width < w * .6 || r.height < a * .4)) continue;
        const c = rgb(getComputedStyle(e).backgroundColor);
        if (c && c.a > .9 && gris(c) && brillo(c) > (base ? 225 : 245)) e.setAttribute('candil-negro', '');
        if (e !== h) sig.push(...e.children);
      }
      capa = sig.slice(0, 400);
    }
  }

  // ── Logos e iconos ──
  const vistos = new WeakSet(), sabidos = new Map();
  let analisis = 0;
  // Solo se aclara lo que está sobre un fondo que el motor va a volver oscuro.
  function sobreClaro(e) {
    for (let p = e.parentElement; p; p = p.parentElement) {
      const c = rgb(getComputedStyle(p).backgroundColor);
      if (c && c.a > .5) return p.hasAttribute('candil-negro') || brillo(c) >= 205;
    }
    return true;
  }
  const marca = e => { if (sobreClaro(e)) e.setAttribute('candil-vuelta', ''); };

  function dibujoOscuro(url) {
    if (sabidos.has(url)) return sabidos.get(url);
    if (analisis++ > 60) return Promise.resolve(false);
    const p = new Promise(ok => {
      const i = new Image();
      i.crossOrigin = 'anonymous';
      i.onerror = () => ok(false);
      i.onload = () => {
        try {
          const k = document.createElement('canvas'), an = k.width = 128, al = k.height = 48, x = k.getContext('2d', { willReadFrequently: true });
          x.drawImage(i, 0, 0, an, al);
          const d = x.getImageData(0, 0, an, al).data;
          let opacos = 0, oscuros = 0;
          for (let j = 0; j < d.length; j += 4) if (d[j + 3] > 60) { opacos++; if (.3 * d[j] + .59 * d[j + 1] + .11 * d[j + 2] < 95) oscuros++; }
          ok(opacos > 30 && opacos < an * al * .85 && oscuros > opacos * .75);
        } catch { ok(false); }
      };
      i.src = url;
    });
    sabidos.set(url, p);
    return p;
  }

  function dibujo(e) {
    if (vistos.has(e)) return;
    const r = e.getBoundingClientRect();
    if (!r.width || !r.height) return;
    const img = e.localName === 'img', svg = e.localName === 'svg';
    if (r.width > (img ? 420 : svg ? 220 : 72) || r.height > (img || svg ? 170 : 72)) return void vistos.add(e);
    if (img) {
      if (!e.complete) return void e.addEventListener('load', () => dibujo(e), { once: true });
      vistos.add(e);
      if (e.currentSrc) dibujoOscuro(e.currentSrc).then(s => s && marca(e));
      return;
    }
    vistos.add(e);
    const cs = getComputedStyle(e);
    if (svg) {
      if (e.parentElement?.closest('svg') || e.querySelector('text,image,foreignObject')) return;
      let n = 0;
      for (const f of [...e.querySelectorAll('path,circle,rect,polygon,polyline,ellipse,line,use')].slice(0, 8)) {
        const s = getComputedStyle(f);
        for (const v of [s.fill, s.stroke]) {
          const c = rgb(v);
          if (!c || c.a < .2 || v === 'none') continue;
          if (brillo(c) > 115 || !gris(c)) return;
          n++;
        }
      }
      if (n) marca(e);
    } else if (cs.maskImage !== 'none') {
      const c = rgb(cs.backgroundColor);
      if (c && c.a > .2 && brillo(c) < 125 && gris(c)) marca(e);
    } else {
      const u = cs.backgroundImage.match(/^url\("([^"]+)"\)$/);
      if (u && !e.textContent.trim()) dibujoOscuro(u[1]).then(s => s && marca(e));
    }
  }

  // ── Repaso por tandas, sin frenar la página ──
  let activo = false, cola = [], pedido = 0;
  function tanda(plazo) {
    pedido = 0;
    let n = 0;
    while (cola.length && (n++ < 40 || plazo.timeRemaining() > 3) && n < 600) { const e = cola.pop(); if (e.isConnected) dibujo(e); }
    if (cola.length) pedido = requestIdleCallback(tanda, { timeout: 500 });
  }
  function encola(n) {
    const sel = 'img,svg,i,span:empty,a:empty,button:empty,div:empty,label:empty';
    if (n.matches?.(sel)) cola.push(n);
    cola.push(...n.querySelectorAll(sel));
    if (cola.length > 6000) cola.length = 6000;
    if (cola.length && !pedido) pedido = requestIdleCallback(tanda, { timeout: 500 });
  }
  let temporizador = 0, nuevos = new Set();
  const vigia = new MutationObserver(ms => {
    for (const m of ms) for (const n of m.addedNodes) if (n.nodeType === 1) nuevos.add(n);
    if (nuevos.size && !temporizador) temporizador = setTimeout(() => { temporizador = 0; fondos(); nuevos.forEach(encola); nuevos.clear(); }, 250);
  });

  function repasa() {
    if (!raiz()) return;
    activo = oscurecida();
    raiz().toggleAttribute('candil', activo);
    if (!activo) return vigia.disconnect();
    if (!document.adoptedStyleSheets.includes(hoja)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hoja];
    fondos();
    if (document.body) encola(document.body);
    vigia.observe(raiz(), { childList: true, subtree: true });
  }

  // ── Luz de candil: capa cálida que multiplica. El negro sigue negro y el blanco se vuelve crema. ──
  let capa = null, conVideo = false;
  function ilumina() {
    if (!arriba || !raiz()) return;
    if (luz <= 0.01 || conVideo) { capa?.remove(); return; }
    capa ??= document.createElement('candil-luz');
    const m = v => Math.round(255 - (255 - v) * luz);
    capa.style.cssText = `all:initial;color-scheme:dark;position:fixed;inset:0;z-index:2147483647;pointer-events:none;mix-blend-mode:multiply;background:rgb(${m(250)},${m(190)},${m(118)})`;
    if (!capa.isConnected) raiz().append(capa);
  }
  // Un vídeo protegido se queda en negro si algo se mezcla encima: con vídeo en marcha la capa se quita.
  const vivos = new Set();
  function video(hay) {
    if (!arriba) return void window.top.postMessage({ candilVideo: hay }, '*');
    conVideo = hay; ilumina();
  }
  let ronda = 0;
  function cuenta() {
    for (const v of vivos) if (!v.isConnected) vivos.delete(v);
    video(vivos.size > 0);
    // Si la web retira el reproductor sin avisar, la luz tiene que volver.
    if (vivos.size && !ronda) ronda = setInterval(cuenta, 3000);
    if (!vivos.size) { clearInterval(ronda); ronda = 0; }
  }
  const mira = e => {
    const v = e.target;
    if (!(v instanceof HTMLVideoElement)) return;
    // Los protegidos cuentan también en pausa.
    const cuentaEste = e.type === 'encrypted' || (e.type !== 'emptied' && (v.mediaKeys || (!v.paused && !v.ended && v.offsetWidth >= 300)));
    if (cuentaEste) vivos.add(v); else vivos.delete(v);
    cuenta();
  };
  for (const t of ['encrypted', 'play', 'playing', 'pause', 'ended', 'emptied']) document.addEventListener(t, mira, true);
  if (arriba) addEventListener('message', e => { if (typeof e.data?.candilVideo === 'boolean') { conVideo = e.data.candilVideo || vivos.size > 0; ilumina(); } });

  document.addEventListener('candil', e => { if (typeof e.detail?.luz === 'number') luz = e.detail.luz; ilumina(); repasa(); });
  const empieza = () => { ilumina(); repasa(); };
  if (raiz()) empieza(); else new MutationObserver((_, o) => { if (raiz()) { o.disconnect(); empieza(); } }).observe(document, { childList: true });
  document.addEventListener('DOMContentLoaded', repasa);
  addEventListener('load', () => { repasa(); setTimeout(repasa, 1500); });
})();
