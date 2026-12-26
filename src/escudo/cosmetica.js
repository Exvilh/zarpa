// Oculta los huecos de anuncios propios de cada web. Los comunes a todas van en generico.css.
(() => {
  const indice = /*INDICE*/'', entradas = /*ENTRADAS*/'';
  const host = location.hostname.replace(/^www\./, '');
  const sitios = ['*'], partes = host.split('.');
  for (let i = 0; i < partes.length; i++) sitios.push(partes.slice(i).join('.'));
  for (const fin of [1, 2]) for (let i = 0; i < partes.length - fin; i++) sitios.push(partes.slice(i, -fin).join('.') + '.*');

  const mias = new Set(), fuera = new Set();
  for (const s of sitios) {
    const i = indice.indexOf('\n' + s + ':');
    if (i < 0) continue;
    for (const p of indice.slice(i + s.length + 2, indice.indexOf('\n', i + 1)).split(',')) {
      const n = parseInt(p, 36);
      for (const e of entradas.slice(n, entradas.indexOf('\n', n)).split('\x01')) e[0] === 'x' ? fuera.add(e.slice(1)) : mias.add(e);
    }
  }
  const ocultar = [], estilos = [], pasos = [];
  for (const e of mias) if (!fuera.has(e)) (e[0] === 'h' ? ocultar : e[0] === 'c' ? estilos : pasos).push(e.slice(1));

  const hoja = new CSSStyleSheet();
  hoja.replaceSync((ocultar.length ? ocultar.join(',') + '{display:none!important}' : '') + estilos.join('\n') + '[candil-fuera]{display:none!important}');
  // Algunas webs reemplazan la lista de hojas al cargar: se vuelve a poner.
  const pon = () => { if (!document.adoptedStyleSheets.includes(hoja)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hoja]; };
  if (ocultar.length || estilos.length || pasos.length) {
    pon();
    document.addEventListener('DOMContentLoaded', pon);
    addEventListener('load', () => { pon(); setTimeout(pon, 2000); });
  }
  if (!pasos.length) return;

  // ── Filtros procedimentales: los que CSS no sabe expresar ──
  const OPS = /^:(has-text|upward|remove|matches-css|matches-css-before|matches-css-after|matches-path|xpath|min-text-length|matches-attr|remove-attr|remove-class|-abp-contains|-abp-has|matches-media|has|not)\(/;
  const patron = t => {
    t = t.trim().replace(/^(['"])(.*)\1$/, '$2');
    const m = t.match(/^\/(.+)\/([a-z]*)$/);
    return m ? new RegExp(m[1], m[2].replace(/[gy]/g, '')) : { test: x => x.includes(t) };
  };
  const cierre = (s, i) => { let n = 1, q = ''; for (; i < s.length; i++) { const c = s[i]; if (c === '\\') i++; else if (q) { if (c === q) q = ''; } else if (c === '"' || c === "'") q = c; else if (c === '(') n++; else if (c === ')' && !--n) return i; } return -1; };
  const especial = /:(has-text|upward|matches-css|matches-path|xpath|min-text-length|matches-attr|-abp-)/;
  function lee(s) {
    const pasos = []; let css = '', i = 0;
    while (i < s.length) {
      const m = s[i] === ':' && s.slice(i).match(OPS);
      if (m) {
        const a = i + m[0].length, b = cierre(s, a);
        if (b < 0) throw 0;
        const arg = s.slice(a, b), nativo = (m[1] === 'has' || m[1] === 'not') && !especial.test(arg);
        if (!nativo) {
          if (css.trim()) pasos.push(['css', css]);
          css = '';
          const op = m[1] === '-abp-contains' ? 'has-text' : m[1] === '-abp-has' ? 'has' : m[1];
          pasos.push([op, op === 'has' || op === 'not' ? lee(arg) : op === 'has-text' ? patron(arg) : arg]);
        } else css += s.slice(i, b + 1);
        i = b + 1;
      } else css += s[i++];
    }
    if (css.trim()) pasos.push(['css', css]);
    return pasos;
  }
  function aplica(pasos, raices) {
    let n = raices, primero = true;
    for (const [op, a] of pasos) {
      if (op === 'css') {
        const r = new Set(), c = a.trim(), rel = /^[>+~]/.test(c);
        if (primero && n[0] === document) document.querySelectorAll(c).forEach(e => r.add(e));
        else for (const x of n) {
          if (rel || /^\s/.test(a) || primero) x.querySelectorAll((rel || primero ? ':scope ' : '') + c).forEach(e => r.add(e));
          else if (x.matches(c)) r.add(x);
        }
        n = [...r];
      } else if (op === 'has-text') n = n.filter(e => a.test(e.textContent));
      else if (op === 'min-text-length') n = n.filter(e => e.textContent.length >= +a);
      else if (op === 'upward') n = [...new Set(n.map(e => { if (!/^\d+$/.test(a)) return e.parentElement?.closest(a); let k = +a; while (k-- && e) e = e.parentElement; return e; }).filter(Boolean))];
      else if (op === 'has') n = n.filter(e => aplica(a, [e]).length);
      else if (op === 'not') n = n.filter(e => !(a[0][0] === 'css' && !/^\s*[>+~]/.test(a[0][1]) ? e.matches(a[0][1]) && aplica(a.slice(1), [e]).length : aplica(a, [e]).length));
      else if (op.startsWith('matches-css')) { const i = a.indexOf(':'), k = a.slice(0, i).trim(), p = patron(a.slice(i + 1).trim().replace(/^([^/].*)$/, '/^$1$/')), ps = op.slice(11).replace('-', '::') || null; n = n.filter(e => p.test(getComputedStyle(e, ps).getPropertyValue(k))); }
      else if (op === 'matches-attr') { const [k, v] = a.split(/=(.*)/s), pk = patron(k), pv = v === undefined ? null : patron(v); n = n.filter(e => [...e.attributes].some(t => (pk instanceof RegExp ? pk.test(t.name) : t.name === k.replace(/"/g, '')) && (!pv || pv.test(t.value)))); }
      else if (op === 'matches-path') { if (!patron(a).test(location.pathname + location.search)) return []; }
      else if (op === 'matches-media') { if (!matchMedia(a).matches) return []; }
      else if (op === 'xpath') { const r = []; for (const x of n) { const q = document.evaluate(a, x, null, 7, null); for (let i = 0; i < q.snapshotLength; i++) if (q.snapshotItem(i).nodeType === 1) r.push(q.snapshotItem(i)); } n = r; }
      primero = false;
      if (!n.length) break;
    }
    return n;
  }
  const reglas = [];
  for (const s of pasos) try {
    const p = lee(s), u = p.at(-1), fin = /^remove/.test(u[0]) ? p.pop() : null;
    reglas.push([p, fin]);
  } catch { } // filtro mal escrito
  let espera = 0, gasto = 0;
  function repasa() {
    espera = 0;
    const t = performance.now();
    for (const [p, fin] of reglas) try {
      for (const e of aplica(p, [document])) {
        if (e === document || e === document.documentElement || e === document.body) continue;
        if (!fin) e.setAttribute('candil-fuera', '');
        else if (fin[0] === 'remove') e.remove();
        else { const q = patron(fin[1]); if (fin[0] === 'remove-attr') { for (const a of [...e.attributes]) if (q instanceof RegExp ? q.test(a.name) : a.name === fin[1]) e.removeAttribute(a.name); } else for (const c of [...e.classList]) if (q instanceof RegExp ? q.test(c) : c === fin[1]) e.classList.remove(c); }
      }
    } catch { }
    gasto = performance.now() - t;
  }
  const pide = () => { espera ||= setTimeout(repasa, Math.min(2000, 80 + gasto * 12)); }; // si repasar cuesta, se repasa menos
  const empieza = () => { repasa(); new MutationObserver(pide).observe(document, { childList: true, subtree: true }); };
  document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', empieza) : empieza();
})();
