// Modo oscuro y luz cálida en el Mac. WebKit sabe invertir la luz de los colores al pintar; aquí se decide dónde.
(() => {
  if (!/^(https?|file):$/.test(location.protocol)) return;
  let luz = /*LUZ*/0, quiere = /*OSCURO*/false;
  const propia = /*PROPIA*/false; // la última vez, esta web ya venía oscura
  const arriba = window === window.top, raiz = () => document.documentElement, motor = CSS.supports('-apple-color-filter', 'apple-invert-lightness()');
  const V = motor ? '-apple-color-filter:apple-invert-lightness()' : 'filter:invert(1) hue-rotate(180deg)', N = motor ? '-apple-color-filter:none' : V;
  // Sin el motor, se invierte la página entera y se devuelven a su sitio las imágenes y lo que ya era oscuro.
  const CSS_ = motor ? `html[zarpa]{${V}!important}html[zarpa]:not([zarpa-fondo]){background-color:#fff!important}html[zarpa] [zarpa-suyo]{${N}!important}html[zarpa] [zarpa-otra]{${V}!important}`
    : `html[zarpa]{${V}!important;background-color:#fff!important}html[zarpa] :is(img,video,canvas,iframe,embed,object,[zarpa-suyo]):not([zarpa-suyo] *){${V}!important}`;
  const rgb = c => { const m = c.match(/^rgba?\(([\d.]+), ([\d.]+), ([\d.]+)(?:, ([\d.]+))?\)$/); return m && { r: +m[1], g: +m[2], b: +m[3], a: m[4] === undefined ? 1 : +m[4] } };
  const brillo = c => .3 * c.r + .59 * c.g + .11 * c.b;
  let estilo = null, activo = false, nuevos = new Set, espera = 0;

  const enciende = si => {
    if (!raiz()) return;
    if (si && !estilo?.isConnected) { estilo ??= Object.assign(document.createElement('style'), { textContent: CSS_ }); (document.head || raiz()).append(estilo) }
    raiz().toggleAttribute('zarpa', activo = si);
    if (si) ojo.observe(raiz(), { childList: true, subtree: true }); else ojo.disconnect();
  };
  // ¿Ya es oscura por sí sola? Manda el fondo que de verdad se ve.
  function yaOscura() {
    for (const e of [document.body, raiz()]) { const c = e && rgb(getComputedStyle(e).backgroundColor); if (c && c.a > .5) return brillo(c) < 110 }
    const p = document.body && document.elementFromPoint(innerWidth / 2, innerHeight / 2);
    for (let e = p; e && e !== document.body; e = e.parentElement) { const c = rgb(getComputedStyle(e).backgroundColor); if (c && c.a > .9 && e.offsetWidth > innerWidth * .9) return brillo(c) < 110 }
    return /dark/.test(getComputedStyle(raiz()).colorScheme) && !/light/.test(getComputedStyle(raiz()).colorScheme);
  }
  // Letra clara o fondo oscuro: esa parte ya estaba pensada así y se deja como es.
  function mira(e, dentro) {
    const s = getComputedStyle(e), f = rgb(s.backgroundColor), tapa = s.maskImage || s.webkitMaskImage || 'none', hay = f && f.a > .5 && tapa === 'none', // con máscara es un icono, no un fondo
       t = rgb(s.color), oscuro = hay ? brillo(f) < 118 : t && t.a > .5 && brillo(t) > 178 && (dentro || s.backgroundImage !== 'none' || [...e.childNodes].some(n => n.nodeType === 3 && n.data.trim()));
    const claro = hay ? !oscuro : dentro && t && brillo(t) < 90;
    e.toggleAttribute('zarpa-suyo', !dentro && !!oscuro); e.toggleAttribute('zarpa-otra', dentro && !!claro);
    return dentro ? !claro : !!oscuro;
  }
  const cola = [];
  function anda(plazo) {
    espera = 0;
    for (const n of nuevos) if (n.isConnected) { const p = n.parentElement?.closest('[zarpa-suyo],[zarpa-otra]'); cola.push([n, !!p && p.hasAttribute('zarpa-suyo')]) }
    nuevos.clear();
    let k = 0;
    while (cola.length && (k++ < 60 || plazo.timeRemaining() > 2)) {
      const [e, d] = cola.pop();
      if (!e.isConnected || /^(SCRIPT|STYLE|LINK|META|HEAD|NOSCRIPT|ZARPA-LUZ|svg|IMG|VIDEO|CANVAS|IFRAME)$/.test(e.tagName)) continue;
      const m = e === document.body ? d : mira(e, d);
      for (const h of e.children) cola.push([h, m]);
    }
    if (cola.length) cita();
  }
  const cita = () => { espera ||= requestIdleCallback(anda, { timeout: 300 }) };
  const ojo = new MutationObserver(l => { for (const m of l) for (const n of m.addedNodes) if (n.nodeType === 1) nuevos.add(n); if (nuevos.size && activo) cita() });

  let dicho = null;
  function repasa() {
    if (!raiz() || !document.body) return;
    raiz().removeAttribute('zarpa'); const ya = yaOscura();
    if (arriba && ya !== dicho && (dicho !== null || ya !== propia)) webkit.messageHandlers.zarpa.postMessage(JSON.stringify({ t: 'oscura', si: ya })); dicho = ya;
    const c = rgb(getComputedStyle(raiz()).backgroundColor); raiz().toggleAttribute('zarpa-fondo', !!c && c.a > .5);
    if (!motor && !arriba) return;
    enciende(quiere && !ya);
    if (activo) { nuevos.add(document.body); cita() }
    ilumina();
  }

  // ── Luz cálida: el negro sigue negro y el blanco se vuelve crema. Con un vídeo en marcha se aparta. ──
  let capa = null, conVideo = false;
  function ilumina() {
    if (!arriba || !raiz()) return;
    if (luz <= .01 || conVideo) { capa?.remove(); return }
    capa ??= document.createElement('zarpa-luz');
    let c = [250, 190, 118].map(v => 1 - (1 - v / 255) * luz), modo = 'multiply';
    if (!motor && activo) {
      // La página está vista en negativo: teñirla por encima es aclararla con el color contrario.
      const [r, g, b] = c; modo = 'screen';
      c = [-.574 * r + 1.43 * g + .144 * b, .426 * r + .43 * g + .144 * b, .426 * r + 1.43 * g - .856 * b].map(v => 1 - Math.min(1, Math.max(0, v)));
    }
    capa.style.cssText = `all:initial;-apple-color-filter:none;position:fixed;inset:0;z-index:2147483647;pointer-events:none;mix-blend-mode:${modo};background:rgb(${c.map(v => Math.round(v * 255))})`;
    if (!capa.isConnected) raiz().append(capa);
  }
  const vivos = new Set;
  const video = e => { const v = e.target; if (!(v instanceof HTMLVideoElement)) return; if (!v.paused && !v.ended && v.offsetWidth >= 300) vivos.add(v); else vivos.delete(v); for (const x of vivos) if (!x.isConnected) vivos.delete(x); const h = vivos.size > 0; if (arriba) { conVideo = h; ilumina() } else window.top.postMessage({ zarpaVideo: h }, '*') };
  for (const t of ['play', 'playing', 'pause', 'ended', 'emptied']) document.addEventListener(t, video, true);
  if (arriba) addEventListener('message', e => { if (typeof e.data?.zarpaVideo === 'boolean') { conVideo = e.data.zarpaVideo || vivos.size > 0; ilumina() } });

  document.addEventListener('zarpa', e => { const d = JSON.parse(e.detail); luz = d.luz; quiere = d.oscuro; repasa(); ilumina() });
  const empieza = () => { if (motor || arriba) enciende(quiere && !propia); ilumina() };
  if (raiz()) empieza(); else new MutationObserver((_, o) => { if (raiz()) { o.disconnect(); empieza() } }).observe(document, { childList: true });
  document.addEventListener('DOMContentLoaded', repasa);
  addEventListener('load', () => { repasa(); setTimeout(repasa, 1500) });
})();
