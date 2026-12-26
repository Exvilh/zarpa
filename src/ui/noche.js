// Modo oscuro de Zarpa. Chromium invierte los colores al pintar; esto remata lo que él no hace:
// fondos grandes en negro puro, logos e iconos oscuros aclarados, y la luz cálida por encima.
(() => {
  if (location.hostname === 'zarpa.internal' || !/^(https?|file):$/.test(location.protocol)) return;
  let luz = /*LUZ*/0;
  const raiz = () => document.documentElement, arriba = window === window.top;
  const hoja = new CSSStyleSheet();
  hoja.replaceSync('html[zarpa] [zarpa-negro],html[zarpa][zarpa-negro]{background-color:var(--zarpa-negro,/*NEGRO*/#000)!important}' +
    'html[zarpa][zarpa-claro]{color-scheme:light!important}' +
    'html[zarpa] :is(img,video)[zarpa-tenue]{filter:brightness(.4)!important}' +
    'html[zarpa] [zarpa-tenue]:not(img,video){background-color:#5a5a5a!important;background-blend-mode:multiply!important}' +
    'html[zarpa] [zarpa-vuelta]{filter:invert(1) hue-rotate(180deg)!important}');

  const rgb = c => { const m = c.match(/^rgba?\(([\d.]+), ([\d.]+), ([\d.]+)(?:, ([\d.]+))?\)$/); return m && { r: +m[1], g: +m[2], b: +m[3], a: m[4] === undefined ? 1 : +m[4] }; };
  const brillo = c => .3 * c.r + .59 * c.g + .11 * c.b;
  const gris = c => Math.max(c.r, c.g, c.b) - Math.min(c.r, c.g, c.b) < 60;

  // ¿Está el motor oscureciendo esta página? No lo hace si la web ya trae tema oscuro propio.
  function oscurecida() {
    const h = raiz(), cab = document.querySelector('meta[name="color-scheme" i]');
    let pide = getComputedStyle(h).colorScheme;
    if (pide === 'normal' && cab) pide = cab.content.toLowerCase(); // dicho en la cabecera no aparece en el estilo
    // «only light» prohíbe al motor oscurecer la página.
    const obliga = () => { h.setAttribute('zarpa-claro', ''); if (cab) cab.content = 'light'; };
    if (/only/.test(pide) && !/dark/.test(pide)) obliga();
    else if (/dark/.test(pide)) {
      // Algunas webs dicen traer tema oscuro y siguen en blanco.
      const c = [document.body, h].filter(Boolean).map(e => rgb(getComputedStyle(e).backgroundColor)).find(c => c && c.a > .9);
      if (!c || brillo(c) < 200) return false;
      obliga();
    }
    const d = document.createElement('div');
    d.style.cssText = 'display:none;color-scheme:light;background-color:canvas';
    raiz().append(d);
    const c = getComputedStyle(d).backgroundColor;
    d.remove();
    return c !== 'rgb(255, 255, 255)';
  }

  // ── Repaso ──
  // Todo se mide dentro de un IntersectionObserver: el motor avisa justo después de colocar la página y ya trae
  // el tamaño de cada elemento. Así no hay que preguntárselo, que le obligaría a recolocarla entera cada vez.
  // Primero se lee todo y después se escribe todo, por la misma razón.
  const ICONOS = 'img,svg,i,span:empty,a:empty,button:empty,div:empty,label:empty';
  const nivel = new WeakMap(); // elementos que pueden ser un fondo grande → a qué profundidad están
  let negros = [], vueltas = [], tenues = [], fondoDe = new Map();
  // A cada elemento se le mira una vez. Los que quedan lejos de la pantalla (o aún no se ven) esperan apuntados en «lejos»,
  // porque vigilarlos sin parar costaba más que todo lo demás junto.
  const lejos = new Set();
  const aLaVista = r => r.width > 0 && r.height > 0 && r.bottom > -innerHeight * .6 && r.top < innerHeight * 1.6;
  const ojo = new IntersectionObserver(es => {
    for (const { target: e, boundingClientRect: r } of es) {
      ojo.unobserve(e);
      const n = nivel.get(e);
      if (n !== undefined) { nivel.delete(e); fondo(e, r, n); if (!e.matches(ICONOS)) continue; }
      if (aLaVista(r)) dibujo(e, r); else lejos.add(e);
    }
    escribe();
  });
  let vuelta = 0;
  function acerca() {
    vuelta = 0;
    for (const e of lejos) {
      if (!e.isConnected) { lejos.delete(e); continue; }
      const r = e.getBoundingClientRect(); // tras pintar, no obliga a recolocar nada
      if (aLaVista(r)) { lejos.delete(e); dibujo(e, r); }
    }
    otraVez();
    escribe();
  }
  const seMueve = () => { if (activo && lejos.size + esperan.size) vuelta ||= setTimeout(() => requestAnimationFrame(() => setTimeout(acerca)), 90); };
  for (const t of ['scroll', 'click', 'keydown', 'resize']) addEventListener(t, seMueve, { capture: true, passive: true });
  function escribe() {
    for (const e of negros) e.setAttribute('zarpa-negro', '');
    for (const e of vueltas) e.setAttribute('zarpa-vuelta', '');
    for (const e of tenues) e.setAttribute('zarpa-tenue', '');
    if (tenues.length) tenues = [];
    if (negros.length) negros = [];
    if (vueltas.length) vueltas = [];
    fondoDe.clear();
  }

  // ── Fondos grandes ──
  function sigue(e, n) { if (!nivel.has(e)) { nivel.set(e, n); ojo.unobserve(e); ojo.observe(e); } }
  function fondo(e, r, n) {
    const base = e === document.body;
    if (!base && (r.width < innerWidth * .6 || r.height < innerHeight * .4)) return;
    const c = rgb(getComputedStyle(e).backgroundColor);
    if (c && c.a > .9 && gris(c) && brillo(c) > (base ? 225 : 245)) negros.push(e);
    if (/url\(/.test(getComputedStyle(e).backgroundImage)) bajoTexto(e, e, r);
    if (n < 9 && e.children.length < 400) for (const h of e.children) if (!/^(SCRIPT|STYLE|LINK|TEMPLATE)$/.test(h.tagName)) sigue(h, n + 1);
  }
  function lienzo() {
    const h = raiz(), b = document.body, ch = rgb(getComputedStyle(h).backgroundColor);
    const transp = c => !c || c.a === 0;
    if (transp(ch) ? transp(rgb(getComputedStyle(b).backgroundColor)) : ch.a > .9 && gris(ch) && brillo(ch) > 225) h.setAttribute('zarpa-negro', '');
  }

  // ── Fotos con texto encima ──
  // El motor aclara la letra, pero no toca la foto. Si la letra era oscura es que la foto es clara: hay que atenuarla o no se lee.
  const esperan = new Set(); // fotos sin texto todavía: muchas webs lo añaden después
  function otraVez() { for (const e of [...esperan]) { esperan.delete(e); if (!e.isConnected) continue; const r = e.getBoundingClientRect(); if (e.localName === 'img') grande(e, r); else bajoTexto(e, e, r); } }
  function bajoTexto(foto, caja, r) {
    const letras = document.createTreeWalker(caja, NodeFilter.SHOW_TEXT);
    for (let k = 0, todos = 0; k < 30 && todos < 400 && letras.nextNode(); todos++) {
      const e = letras.currentNode.parentElement;
      if (letras.currentNode.nodeValue.trim().length < 3 || !e || e.closest('button,script,style,noscript')) continue;
      const t = e.getBoundingClientRect(), x = t.left + t.width / 2, y = t.top + t.height / 2;
      if (!t.width || !t.height || x < r.left || x > r.right || y < r.top || y > r.bottom) continue;
      k++;
      const c = rgb(getComputedStyle(e).color);
      if (!c || c.a < .5 || brillo(c) > 120) continue;
      let p = e, tapado = false;
      for (; p && !p.contains(foto) && !tapado; p = p.parentElement) { const f = rgb(getComputedStyle(p).backgroundColor); tapado = f && f.a > .5; }
      if (!tapado) { esperan.delete(foto); return void tenues.push(foto); }
    }
    if (esperan.size < 12) esperan.add(foto);
  }
  function grande(e, r) {
    if (r.width < innerWidth * .3 || r.height < 160) return;
    // La caja que comparten la foto y su texto: la mayor que no se salga mucho de la foto.
    let caja = e.parentElement;
    for (let n = 0; n < 7 && caja?.parentElement && caja.parentElement !== document.body; n++) { const q = caja.parentElement.getBoundingClientRect(); if (q.height > r.height * 1.35 || q.width > r.width * 1.6) break; caja = caja.parentElement; }
    if (caja) bajoTexto(e, caja, r);
  }

  // ── Logos e iconos ──
  const sabidos = new Map();
  let analisis = 0;
  // Solo se aclara lo que está sobre un fondo que el motor va a volver oscuro.
  function sobreClaro(e) {
    const p = e.parentElement;
    if (!p) return true;
    let v = fondoDe.get(p);
    if (v === undefined) {
      const c = rgb(getComputedStyle(p).backgroundColor);
      v = c && c.a > .5 ? p.hasAttribute('zarpa-negro') || brillo(c) >= 205 : sobreClaro(p);
      fondoDe.set(p, v);
    }
    return v;
  }
  const marca = e => { if (sobreClaro(e)) vueltas.push(e); };

  function dibujoOscuro(url) {
    if (sabidos.has(url)) return sabidos.get(url);
    // Las fotos no tienen transparencia: no son logos y no hace falta mirarlas.
    if (analisis > 40 || /\.jpe?g(\?|$)|^data:image\/jpe?g/i.test(url)) return Promise.resolve(false);
    analisis++;
    const p = new Promise(ok => {
      const i = new Image();
      i.crossOrigin = 'anonymous';
      i.decoding = 'async';
      i.fetchPriority = 'low';
      i.onerror = () => ok(false);
      i.onload = () => {
        try {
          const k = document.createElement('canvas'), an = k.width = 64, al = k.height = 32, x = k.getContext('2d', { willReadFrequently: true });
          x.drawImage(i, 0, 0, an, al);
          const d = x.getImageData(0, 0, an, al).data;
          let opacos = 0, oscuros = 0;
          for (let j = 0; j < d.length; j += 4) if (d[j + 3] > 60) { opacos++; if (.3 * d[j] + .59 * d[j + 1] + .11 * d[j + 2] < 95) oscuros++; }
          ok(opacos > 12 && opacos < an * al * .85 && oscuros > opacos * .75);
        } catch { ok(false); }
      };
      i.src = url;
    });
    sabidos.set(url, p);
    return p;
  }
  let pendientes = [];
  const analiza = (e, url) => dibujoOscuro(url).then(s => {
    if (!s) return;
    if (!pendientes.length) requestAnimationFrame(() => setTimeout(() => { pendientes.forEach(marca); pendientes = []; escribe(); }));
    pendientes.push(e);
  });

  function dibujo(e, r) {
    const img = e.localName === 'img', svg = e.localName === 'svg';
    if (r.width > (img ? 420 : svg ? 220 : 72) || r.height > (img || svg ? 170 : 72)) return void (img && grande(e, r));
    if (img) {
      if (!e.complete) return void e.addEventListener('load', () => ojo.observe(e), { once: true });
      if (e.currentSrc) analiza(e, e.currentSrc);
      return;
    }
    if (svg) {
      if (e.parentElement?.closest('svg') || e.querySelector('text,image,foreignObject')) return;
      let n = 0, k = 0;
      for (const f of e.querySelectorAll('path,circle,rect,polygon,polyline,ellipse,line,use')) {
        if (k++ > 5) break;
        const s = getComputedStyle(f);
        for (const v of [s.fill, s.stroke]) {
          const c = rgb(v);
          if (!c || c.a < .2) continue;
          if (brillo(c) > 115 || !gris(c)) return;
          n++;
        }
      }
      if (n) marca(e);
      return;
    }
    const cs = getComputedStyle(e);
    if (cs.maskImage !== 'none') {
      const c = rgb(cs.backgroundColor);
      if (c && c.a > .2 && brillo(c) < 125 && gris(c)) marca(e);
    } else if (cs.backgroundImage !== 'none') {
      const u = cs.backgroundImage.match(/^url\("([^"]+)"\)$/);
      if (u && !e.textContent.trim()) analiza(e, u[1]);
    }
  }

  // ── Lo que la página va añadiendo ──
  let activo = false, espera = 0, nuevos = new Set();
  function encola(n) {
    if (n.matches(ICONOS)) ojo.observe(n);
    for (const e of n.querySelectorAll(ICONOS)) ojo.observe(e);
  }
  function recoge(plazo) {
    espera = 0;
    for (const n of nuevos) {
      nuevos.delete(n);
      if (!n.isConnected) continue;
      if (n.childElementCount) sigue(n, 3);
      encola(n);
      if (plazo.timeRemaining() < 2 && !plazo.didTimeout) break;
    }
    if (nuevos.size) espera = requestIdleCallback(recoge, { timeout: 400 });
  }
  const vigia = new MutationObserver(ms => {
    for (const m of ms) for (const n of m.addedNodes) if (n.nodeType === 1) nuevos.add(n);
    if (nuevos.size && !espera) espera = requestIdleCallback(recoge, { timeout: 400 });
  });

  let empezado = false;
  function repasa() {
    if (!raiz()) return;
    activo = oscurecida();
    raiz().toggleAttribute('zarpa', activo);
    if (!activo) { vigia.disconnect(); return; }
    if (!document.adoptedStyleSheets.includes(hoja)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hoja];
    if (!document.body) return;
    // Un marco pequeño casi siempre es un botón o un hueco: con lo que hace el motor basta.
    if (!arriba && innerWidth * innerHeight < 40000) return;
    lienzo();
    acerca();
    sigue(document.body, 0);
    if (!empezado) { empezado = true; encola(document.body); }
    vigia.observe(raiz(), { childList: true, subtree: true });
  }
  // Justo después de pintar, cuando preguntar por un estilo no cuesta nada.
  let citado = false;
  const cita = () => { if (citado) return; citado = true; const f = () => { citado = false; repasa(); }; document.hidden ? setTimeout(f, 60) : requestAnimationFrame(() => setTimeout(f)); };

  // ── Luz cálida: capa cálida que multiplica. El negro sigue negro y el blanco se vuelve crema. ──
  let capa = null, conVideo = false;
  function ilumina() {
    if (!arriba || !raiz()) return;
    if (luz <= 0.01 || conVideo) { capa?.remove(); return; }
    capa ??= document.createElement('zarpa-luz');
    const m = v => Math.round(255 - (255 - v) * luz);
    capa.style.cssText = `all:initial;color-scheme:dark;position:fixed;inset:0;z-index:2147483647;pointer-events:none;mix-blend-mode:multiply;background:rgb(${m(250)},${m(190)},${m(118)})`;
    if (!capa.isConnected) raiz().append(capa);
  }
  // Un vídeo protegido se queda en negro si algo se mezcla encima: con vídeo en marcha la capa se quita.
  const vivos = new Set();
  function video(hay) {
    if (!arriba) return void window.top.postMessage({ zarpaVideo: hay }, '*');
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
  if (arriba) addEventListener('message', e => { if (typeof e.data?.zarpaVideo === 'boolean') { conVideo = e.data.zarpaVideo || vivos.size > 0; ilumina(); } });

  document.addEventListener('zarpa', e => { if (typeof e.detail?.luz === 'number') luz = e.detail.luz; if (/^#[0-9A-F]{6}$/.test(e.detail?.negro)) raiz().style.setProperty('--zarpa-negro', e.detail.negro); ilumina(); empezado = false; cita(); });
  const empieza = () => { ilumina(); activo = oscurecida(); raiz().toggleAttribute('zarpa', activo); if (activo) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hoja]; };
  // La misma prohibición, escrita en la cabecera: se quita antes de que la página llegue a pintarse.
  const cabecera = () => { const m = document.querySelector('meta[name="color-scheme" i]'); if (m && activo && /only/i.test(m.content) && !/dark/i.test(m.content)) m.content = 'light'; return m || document.body; };
  new MutationObserver((_, o) => { if (cabecera()) o.disconnect(); }).observe(document, { childList: true, subtree: true });
  if (raiz()) empieza(); else new MutationObserver((_, o) => { if (raiz()) { o.disconnect(); empieza(); } }).observe(document, { childList: true });
  document.addEventListener('DOMContentLoaded', cita);
  addEventListener('load', () => { cita(); setTimeout(cita, 1500); setTimeout(cita, 4000); });
  addEventListener('pageshow', e => { if (e.persisted) { ilumina(); cita(); } });
})();
