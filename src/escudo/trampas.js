// Trampas: desactivan antibloqueadores, ventanas emergentes y anuncios de vídeo antes de que la web arranque.
(() => {
  const indice = /*INDICE*/'', entradas = /*ENTRADAS*/'';
  let host = location.hostname;
  if (!host) try { host = new URL(location.ancestorOrigins[0]).hostname; } catch { return; }
  host = host.replace(/^www\./, '');
  const sitios = ['*'], partes = host.split('.'), W = window;
  for (let i = 0; i < partes.length; i++) sitios.push(partes.slice(i).join('.'));
  for (const fin of [1, 2]) for (let i = 0; i < partes.length - fin; i++) sitios.push(partes.slice(i, -fin).join('.') + '.*');
  if (host !== location.hostname) sitios.push(location.hostname);
  const mias = new Set(), fuera = new Set();
  for (const s of sitios) {
    const i = indice.indexOf('\n' + s + ':');
    if (i < 0) continue;
    for (const p of indice.slice(i + s.length + 2, indice.indexOf('\n', i + 1)).split(',')) {
      const n = parseInt(p, 36);
      for (const e of entradas.slice(n, entradas.indexOf('\n', n)).split('\x01')) (e[0] === 'x' ? fuera : mias).add(e.slice(1));
    }
  }
  if (!mias.size || fuera.has('')) return;

  // ── Herramientas ──
  const nada = () => { }, AP = Reflect.apply, lee = JSON.parse, escribe = JSON.stringify, ficha = Math.random().toString(36).slice(2);
  const corta = () => { throw new ReferenceError(ficha); };
  addEventListener('error', e => { if (e.message?.includes(ficha) || e.error?.message === ficha) { e.preventDefault(); e.stopImmediatePropagation(); } }, true);
  const patron = (s = '') => {
    if (s === '' || s === '*') return /^/;
    const m = s.match(/^\/(.+)\/([a-z]*)$/s);
    try { if (m) return new RegExp(m[1], m[2].replace(/[gy]/g, '')); } catch { }
    return new RegExp(s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
  };
  const casa = s => { const no = s?.[0] === '!', p = patron(no ? s.slice(1) : s); return t => p.test(t) !== no; };
  const envuelve = (ruta, f) => { const c = ruta.split('.'), n = c.pop(); let o = W; for (const k of c) o = o?.[k]; if (typeof o?.[n] === 'function') try { o[n] = new Proxy(o[n], typeof f === 'function' ? { apply: f } : f); } catch { } };
  const pila = p => { if (!p) return true; const s = new Error().stack || ''; return patron(p).test(s.split('\n').slice(2).join('\n')); };
  // Vigila «a.b.c» aunque «a» todavía no exista.
  const propios = new WeakSet();
  function vigila(o, ruta, get, set) {
    const i = ruta.indexOf('.');
    if (i < 0) {
      const d = Object.getOwnPropertyDescriptor(o, ruta);
      if (d && !d.configurable) return;
      let v = d?.get ? undefined : o[ruta];
      const lee = () => d?.get ? AP(d.get, o, []) : v;
      try { Object.defineProperty(o, ruta, { configurable: false, enumerable: d?.enumerable ?? true, get: () => get(lee), set: x => { if (set(x)) d?.set ? AP(d.set, o, [x]) : v = x; } }); } catch { }
      return;
    }
    const k = ruta.slice(0, i), resto = ruta.slice(i + 1), sirve = x => x !== null && (typeof x === 'object' || typeof x === 'function');
    let v; try { v = o[k]; } catch { return; }
    if (sirve(v)) vigila(v, resto, get, set);
    const d = Object.getOwnPropertyDescriptor(o, k);
    if (d && propios.has(d.get)) { // otra trampa ya vigila este objeto: se encadenan
      const get2 = () => AP(d.get, o, []), set2 = x => { AP(d.set, o, [x]); if (sirve(x)) vigila(x, resto, get, set); };
      propios.add(get2);
      Object.defineProperty(o, k, { configurable: true, enumerable: true, get: get2, set: set2 });
      return;
    }
    if (d ? !d.configurable || d.get : sirve(v)) return;
    const get1 = () => v;
    propios.add(get1);
    try { Object.defineProperty(o, k, { configurable: true, enumerable: true, get: get1, set: x => { v = x; if (sirve(x)) vigila(x, resto, get, set); } }); } catch { }
  }
  const VALORES = {
    undefined: () => undefined, false: () => false, true: () => true, null: () => null, "''": () => '', '': () => '', emptyStr: () => '', '[]': () => [], '{}': () => ({}), emptyArr: () => [], emptyObj: () => ({}), noopArray: () => [], noopObj: () => ({}),
    noopFunc: () => nada, trueFunc: () => () => true, falseFunc: () => () => false, throwFunc: () => () => { throw ''; }, noopCallbackFunc: () => () => nada, noopPromiseResolve: () => () => Promise.resolve(new Response()), noopPromiseReject: () => () => Promise.reject(''),
    yes: () => 'yes', no: () => 'no', on: () => 'on', off: () => 'off',
  };
  const valor = (s, fiable) => {
    if (s in VALORES) return VALORES[s]();
    if (fiable) { if (s.startsWith('json:')) return lee(s.slice(5)); if (s.startsWith('{')) try { const o = lee(s); return 'value' in o ? o.value : o; } catch { } if (s === '$now$') return Date.now(); if (s === '$currentDate$') return String(new Date()); }
    if (s !== '' && !isNaN(s)) { const n = +s; if (fiable || Math.abs(n) <= 0x7fff) return n; }
    if (fiable) return s;
    throw 0;
  };
  const alListo = f => document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', f, { once: true }) : f();
  // Se repasa como mucho lo que cuesta: si una vuelta tarda, la siguiente espera más. En equipos lentos se nota.
  const siempre = (f, atributos) => alListo(() => {
    let t = 0, gasto = 0;
    const g = () => { t = 0; const a = performance.now(); f(); gasto = performance.now() - a; };
    g();
    new MutationObserver(() => { t ||= setTimeout(g, Math.min(2000, 120 + gasto * 15)); }).observe(document, { childList: true, subtree: true, ...(atributos ? { attributes: true, attributeFilter: atributos } : {}) });
  });
  const extras = a => { const o = {}; for (let i = 0; i + 1 < a.length; i += 2) o[a[i]] = a[i + 1]; return o; };

  // ── JSON ──
  function recorre(o, ruta, hacer) {
    if (o === null || typeof o !== 'object') return false;
    const i = ruta.indexOf('.'), k = i < 0 ? ruta : ruta.slice(0, i), resto = i < 0 ? '' : ruta.slice(i + 1);
    if (k === '[-]' || k === '{-}') { let h = false; for (const x of Object.keys(o).reverse()) if (recorre(o[x], resto, null)) { if (!hacer) return true; Array.isArray(o) ? o.splice(x, 1) : delete o[x]; h = true; } return h; }
    if (k === '[]' || k === '{}' || k === '*') { let h = false; for (const x of Object.keys(o)) { if (resto ? recorre(o[x], resto, hacer) : true) { h = true; if (!resto && hacer) delete o[x]; } if (h && !hacer) return true; } return h; }
    if (!Object.hasOwn(o, k)) return false;
    if (!resto) { if (hacer) delete o[k]; return true; }
    return recorre(o[k], resto, hacer);
  }
  function poda(o, rutas, precisa) {
    if (o === null || typeof o !== 'object') return o;
    if (precisa && !precisa.split(/ +/).every(r => recorre(o, r, null))) return o;
    for (const r of rutas.split(/ +/)) if (r) recorre(o, r, true);
    return o;
  }
  // ── Peticiones: condiciones «url:… method:…» ──
  const condiciones = s => {
    if (!s) return () => true;
    const l = s.split(/\s+(?=[a-z]+:)|\s+(?=\/)/).map(p => { const m = p.match(/^(url|method|body|mode|headers|credentials|cache|referrer|priority|type):(.*)$/s); return m ? [m[1], casa(m[2])] : ['url', casa(p)]; });
    return d => l.every(([k, t]) => t(String(d[k] ?? '')));
  };
  const datos = a => { const r = a[0] instanceof Request ? a[0] : null, o = a[1] || {}; return { url: r?.url ?? String(a[0]), method: (o.method ?? r?.method ?? 'GET').toUpperCase(), body: typeof o.body === 'string' ? o.body : '', mode: o.mode ?? r?.mode, credentials: o.credentials ?? r?.credentials }; };
  const relleno = s => s === 'true' || s === 'emptyObj' ? '{}' : s === 'emptyArr' ? '[]' : /^length:/.test(s || '') ? 'x'.repeat(Math.min(5e5, parseInt(s.slice(7)) || 0)) : s === '' || s === undefined || s === 'emptyStr' ? '' : /^war:/.test(s) ? '' : s;
  const contesta = (r, texto) => { const n = new Response(texto, { status: r?.status || 200, statusText: r?.statusText || 'OK', headers: r?.headers }); for (const k of ['url', 'type', 'redirected']) Object.defineProperty(n, k, { value: r?.[k] }); return n; };
  // Todos los cambios de respuestas pasan por una sola envoltura: el texto se lee una vez, no una por regla.
  const deFetch = [], deXhr = [];
  const cambiaFetch = (cond, f) => {
    deFetch.push([condiciones(cond), f]);
    if (deFetch.length > 1) return;
    envuelve('fetch', (o, t, a) => {
      const p = AP(o, t, a), d = datos(a), l = deFetch.filter(([c]) => c(d));
      return l.length ? p.then(r => r.clone().text().then(x => { let y = x; for (const [, g] of l) y = g(y); return y === x ? r : contesta(r, y); }).catch(() => r)) : p;
    });
  };
  const abiertas = new WeakMap(); let xhrLista = false;
  const conXhr = () => { if (xhrLista) return; xhrLista = true; envuelve('XMLHttpRequest.prototype.open', (o, t, a) => { try { abiertas.set(t, { method: String(a[0]).toUpperCase(), url: new URL(a[1], document.baseURI).href }); } catch { } return AP(o, t, a); }); };
  const cambiaXhr = (cond, f) => {
    deXhr.push([condiciones(cond), f]);
    if (deXhr.length > 1) return;
    conXhr();
    const P = XMLHttpRequest.prototype, hechos = new WeakMap();
    for (const k of ['response', 'responseText']) {
      const d = Object.getOwnPropertyDescriptor(P, k);
      Object.defineProperty(P, k, { ...d, get() {
        const v = AP(d.get, this, []), i = abiertas.get(this);
        if (this.readyState !== 4 || !i || v === null) return v;
        const l = deXhr.filter(([c]) => c(i));
        if (!l.length) return v;
        const todo = x => { for (const [, g] of l) x = g(x); return x; };
        if (typeof v === 'string') { let h = hechos.get(this); if (h?.de !== v) hechos.set(this, h = { de: v, a: todo(v) }); return h.a; }
        if (this.responseType === 'json') { let h = hechos.get(this); if (h?.de !== v) { h = { de: v, a: v }; try { const x = escribe(v), n = todo(x); if (n !== x) h.a = lee(n); } catch { } hechos.set(this, h); } return h.a; }
        return v;
      } });
    }
  };
  const conJson = f => t => { try { const o = lee(t); return f(o) ? escribe(o) : t; } catch { return t; } };
  // Antes de descifrar una respuesta entera se mira si contiene alguno de los nombres que se buscan.
  const podaTexto = (rutas, precisa) => {
    const l = rutas.split(/ +/).filter(Boolean), pistas = [...new Set(l.map(x => '"' + x.split('.').filter(y => !/^[[{*]/.test(y)).at(-1) + '"'))];
    const f = conJson(o => { if (precisa && !precisa.split(/ +/).every(x => recorre(o, x, null))) return false; let h = false; for (const x of l) h = recorre(o, x, true) || h; return h; });
    return t => pistas.some(x => t.includes(x)) ? f(t) : t;
  };

  // ── Rutas JSON: «..node[?.tipo=="anuncio"]» borra; con «=», «+=» o «=repl(…)» cambia ──
  function rutaJson(s) {
    let i = 0;
    const cita = () => { const m = s.slice(i).match(/^"((?:[^"\\]|\\.)*)"/); if (!m) throw 0; i += m[0].length; return lee(m[0]); };
    const clave = () => { const m = s.slice(i).match(/^[\w$-]+|^\*/); if (!m) throw 0; i += m[0].length; return m[0]; };
    function pasos() {
      const l = [];
      if (s[i] === '$') i++;
      while (i < s.length) {
        if (s.startsWith('..', i)) { i += 2; l.push({ t: 'todo' }); if (s[i] !== '[') l.push({ t: 'k', k: clave() }); }
        else if (s[i] === '.') { i++; l.push({ t: 'k', k: clave() }); }
        else if (s.startsWith('[?', i)) {
          i += 2; const no = s[i] === '!'; if (no) i++;
          const r = pasos(), m = s.slice(i).match(/^(==|!=|\*=|\^=|\$=|>=|<=|=(?=\/)|>|<)/); let prueba = () => true;
          if (m) {
            i += m[0].length;
            if (m[0] === '=') { const e = s.slice(i).match(/^\/((?:[^/\\]|\\.)+)\/([a-z]*)/); i += e[0].length; const q = new RegExp(e[1], e[2]); prueba = x => q.test(String(x)); }
            else { let v; if (s[i] === '"') v = cita(); else { const e = s.slice(i).match(/^[^\]]+/)[0]; i += e.length; v = lee(e); } prueba = { '==': x => x === v, '!=': x => x !== v, '*=': x => String(x).includes(v), '^=': x => String(x).startsWith(v), '$=': x => String(x).endsWith(v), '>': x => x > v, '<': x => x < v, '>=': x => x >= v, '<=': x => x <= v }[m[0]]; }
          }
          if (s[i++] !== ']') throw 0;
          l.push({ t: 'si', no, r, prueba });
        } else if (s[i] === '[') { i++; const k = s[i] === '"' ? cita() : clave(); if (s[i++] !== ']') throw 0; l.push({ t: 'k', k }); }
        else break;
      }
      return l;
    }
    const l = pasos(), fin = s.slice(i).trim(), obj = x => x !== null && typeof x === 'object';
    let cambio = null;
    if (fin.startsWith('+=')) { const v = lee(fin.slice(2)); cambio = (p, k) => { if (!obj(p[k])) return false; Object.assign(p[k], v); return true; }; }
    else if (fin.startsWith('=repl(')) { const v = lee(fin.slice(6, -1)), q = new RegExp(v.regex.replace(/^\/(.+)\/$/, '$1'), v.flags ?? ''); cambio = (p, k) => { if (typeof p[k] !== 'string') return false; const n = p[k].replace(q, v.replacement); if (n === p[k]) return false; p[k] = n; return true; }; }
    else if (fin.startsWith('=')) { const v = lee(fin.slice(1)); cambio = (p, k) => { p[k] = v; return true; }; }
    else if (fin) throw 0;
    const busca = (l, raiz) => {
      let n = [[{ v: raiz }, 'v']];
      for (const q of l) {
        const r = [];
        for (const [p, k] of n) {
          const v = p[k];
          if (q.t === 'si') { if (busca(q.r, v).some(([a, b]) => q.prueba(a[b])) !== q.no) r.push([p, k]); }
          else if (!obj(v)) continue;
          else if (q.t === 'todo') { const pila = [[p, k]]; while (pila.length) { const [a, b] = pila.pop(); r.push([a, b]); if (obj(a[b])) for (const c of Object.keys(a[b])) if (obj(a[b][c])) pila.push([a[b], c]); } }
          else if (q.k === '*') for (const c of Object.keys(v)) r.push([v, c]);
          else if (Object.hasOwn(v, q.k)) r.push([v, q.k]);
        }
        n = r; if (!n.length) break;
      }
      return n;
    };
    return { hay: o => busca(l, o).length > 0, aplica: o => { let h = false; for (const [p, k] of busca(l, o).reverse()) { if (cambio) h = cambio(p, k) || h; else { Array.isArray(p) ? p.splice(k, 1) : delete p[k]; h = true; } } return h; } };
  }
  const editaPeticion = (ruta, cond) => { const j = rutaJson(ruta), c = condiciones(cond), f = conJson(o => j.aplica(o)); envuelve('fetch', (o, t, a) => {
    if (!c(datos(a))) return AP(o, t, a);
    if (typeof a[1]?.body === 'string') { a[1] = { ...a[1], body: f(a[1].body) }; return AP(o, t, a); }
    if (a[0] instanceof Request && !a[1] && /^(POST|PUT)$/.test(a[0].method)) return a[0].clone().text().then(x => { const y = f(x); return AP(o, t, y === x ? a : [new Request(a[0], { body: y })]); }, () => AP(o, t, a));
    return AP(o, t, a);
  }); };
  const reemplaza = (p, r) => { if (p === '*') return () => r; const m = p.match(/^\/(.+)\/([a-z]*)$/s), q = m ? new RegExp(m[1], m[2]) : null; return t => q ? t.replace(q, r) : t.replaceAll(p, r); };

  // ── Temporizadores ──
  const temporizador = (cual, texto, plazo) => {
    if (!texto && !plazo) return;
    const t = casa(texto), no = plazo?.[0] === '!', n = parseInt(no ? plazo.slice(1) : plazo);
    envuelve(cual, (o, th, a) => { const src = typeof a[0] === 'function' ? Function.prototype.toString.call(a[0]) : String(a[0]); if (t(src) && (isNaN(n) || (+a[1] === n) !== no)) a[0] = nada; return AP(o, th, a); });
  };
  const acelera = (cual, texto, plazo = '1000', factor = '0.05') => { const p = patron(texto), n = parseInt(plazo), f = Math.min(50, Math.max(.001, +factor || .05)); envuelve(cual, (o, th, a) => { if ((plazo === '*' || +a[1] === (n || 1000)) && p.test(String(a[0]))) a[1] *= f; return AP(o, th, a); }); };
  // ── Textos de nodos ──
  // Con «Trusted Types» (YouTube, Google) un script cambiado a mano no se ejecuta: hay que firmarlo.
  let firma = null;
  try { firma = W.trustedTypes?.createPolicy('candil', { createScript: x => x }) ?? null; } catch { }
  const nodos = (nombre, f) => {
    const n = casa(nombre), mira = e => { if (n(e.nodeName.toLowerCase()) || n(e.nodeName)) for (const t of e.nodeName === '#text' ? [e] : e.childNodes) if (t.nodeType === 3 && t.nodeValue) { const v = f(t.nodeValue); if (v !== undefined && v !== t.nodeValue) { if (e.nodeName === 'SCRIPT' && firma) e.textContent = firma.createScript(v); else t.nodeValue = v; } } };
    const o = new MutationObserver(ms => { for (const m of ms) for (const e of m.addedNodes) { if (e.nodeType === 1 || e.nodeType === 3) mira(e); } });
    o.observe(document, { childList: true, subtree: true });
    for (const e of document.querySelectorAll('*')) mira(e);
    alListo(() => setTimeout(() => o.disconnect(), 4000));
  };
  const galleta = (n, v, extra = '') => { document.cookie = `${encodeURIComponent(n)}=${v}; path=/${extra}`; };
  const guarda = (alm, k, v, fiable) => { try { if (v === '$remove$') { const p = patron(k); for (const x of k[0] === '/' ? Object.keys(W[alm]).filter(x => p.test(x)) : [k]) W[alm].removeItem(x); return; } const x = /^(accept|reject|accepted|rejected|essential|necessary|required|enable|disable|enabled|disabled|allow|deny|allowed|denied|hide|hidden|none|done|closed|dismissed|ok|t|f|y|n)$/i.test(v) ? v : valor(v, fiable); W[alm].setItem(k, typeof x === 'object' ? escribe(x) : String(x)); } catch { } };

  // ── Catálogo ──
  const T = {
    'abort-on-property-read': c => vigila(W, c, corta, () => true),
    'abort-on-property-write': c => vigila(W, c, l => l(), corta),
    'abort-on-stack-trace': (c, p) => vigila(W, c, l => { if (pila(p)) corta(); return l(); }, () => { if (pila(p)) corta(); return true; }),
    'abort-current-script': (c, texto, ctx) => {
      const yo = document.currentScript, t = casa(texto), q = ctx ? patron(ctx) : null;
      const prueba = () => { const s = document.currentScript; if (s && s !== yo && (!q || q.test(s.src)) && t(s.textContent || (s.src.startsWith('data:') ? decodeURIComponent(s.src) : ''))) corta(); };
      vigila(W, c, l => { prueba(); return l(); }, () => { prueba(); return true; });
    },
    'set-constant': (c, v) => { const x = valor(v, false); vigila(W, c, () => x, () => false); },
    'trusted-set': (c, v) => { const x = valor(v, true); vigila(W, c, () => x, () => false); },
    'addEventListener-defuser': (tipo, texto) => { const a = casa(tipo), b = casa(texto); envuelve('EventTarget.prototype.addEventListener', (o, t, p) => { let s = ''; try { s = typeof p[1] === 'function' ? Function.prototype.toString.call(p[1]) : String(p[1]?.handleEvent ?? p[1]); } catch { } return a(String(p[0])) && b(s) ? undefined : AP(o, t, p); }); },
    'no-setTimeout-if': (a, b) => temporizador('setTimeout', a, b), 'no-setInterval-if': (a, b) => temporizador('setInterval', a, b), 'no-requestAnimationFrame-if': a => a && temporizador('requestAnimationFrame', a),
    'adjust-setTimeout': (...a) => acelera('setTimeout', ...a), 'adjust-setInterval': (...a) => acelera('setInterval', ...a),
    'window.open-defuser': (p = '', plazo) => {
      let no = false; if (p === '0' || p === '1') { no = p === '0'; p = ''; }
      const t = casa(p);
      envuelve('open', (o, th, a) => {
        if (t(a.join(' ')) === no) return AP(o, th, a);
        if (plazo === undefined || plazo === '') return null;
        const f = document.createElement('iframe'); f.style.cssText = 'position:fixed;top:-1px;height:1px;width:1px;opacity:0'; document.body?.append(f); setTimeout(() => f.remove(), (parseInt(plazo) || 1) * 1000);
        return f.contentWindow;
      });
    },
    'no-fetch-if': (c, cuerpo) => { if (!c) return; const t = condiciones(c); envuelve('fetch', (o, th, a) => t(datos(a)) ? Promise.resolve(contesta({ url: datos(a).url, type: 'basic', redirected: false }, relleno(cuerpo))) : AP(o, th, a)); },
    'no-xhr-if': (c, cuerpo) => {
      if (!c) return; conXhr(); const t = condiciones(c);
      envuelve('XMLHttpRequest.prototype.send', (o, th, a) => {
        const i = abiertas.get(th); if (!i || !t(i)) return AP(o, th, a);
        const x = relleno(cuerpo), r = th.responseType === 'json' ? (() => { try { return lee(x || '{}'); } catch { return {}; } })() : th.responseType === 'arraybuffer' ? new ArrayBuffer(0) : th.responseType === 'blob' ? new Blob([]) : x;
        const p = { readyState: 4, status: 200, statusText: 'OK', response: r, responseURL: i.url }; if (!th.responseType || th.responseType === 'text') p.responseText = x;
        setTimeout(() => { for (const k in p) Object.defineProperty(th, k, { value: p[k], configurable: true }); for (const e of ['readystatechange', 'load', 'loadend']) th.dispatchEvent(e === 'readystatechange' ? new Event(e) : new ProgressEvent(e)); }, 1);
      });
    },
    'json-prune': (r, precisa, p) => { if (!r) return; envuelve('JSON.parse', (o, t, a) => { const v = AP(o, t, a); return pila(p) ? poda(v, r, precisa) : v; }); envuelve('Response.prototype.json', (o, t, a) => AP(o, t, a).then(v => pila(p) ? poda(v, r, precisa) : v)); },
    'json-prune-fetch-response': (r, precisa, ...x) => cambiaFetch(extras(x).propsToMatch, podaTexto(r, precisa)), 'json-prune-xhr-response': (r, precisa, ...x) => cambiaXhr(extras(x).propsToMatch, podaTexto(r, precisa)),
    'trusted-replace-fetch-response': (p, r = '', c) => p && cambiaFetch(c, reemplaza(p, r)), 'trusted-replace-xhr-response': (p, r = '', c) => p && cambiaXhr(c, reemplaza(p, r)),
    'json-edit': (ruta, ...x) => { const j = rutaJson(ruta), m = extras(x).matches, q = m ? patron(m) : null; envuelve('JSON.parse', (o, t, a) => { const v = AP(o, t, a); if (v !== null && typeof v === 'object' && (!q || q.test(a[0]))) j.aplica(v); return v; }); },
    'json-edit-fetch-response': (ruta, ...x) => { const j = rutaJson(ruta); cambiaFetch(extras(x).propsToMatch, conJson(o => j.aplica(o))); }, 'json-edit-xhr-response': (ruta, ...x) => { const j = rutaJson(ruta); cambiaXhr(extras(x).propsToMatch, conJson(o => j.aplica(o))); },
    'jsonl-edit-xhr-response': (ruta, ...x) => { const j = rutaJson(ruta), f = conJson(o => j.aplica(o)); cambiaXhr(extras(x).propsToMatch, t => t.split('\n').map(f).join('\n')); }, 'jsonl-edit-fetch-response': (ruta, ...x) => { const j = rutaJson(ruta), f = conJson(o => j.aplica(o)); cambiaFetch(extras(x).propsToMatch, t => t.split('\n').map(f).join('\n')); },
    'json-edit-fetch-request': (ruta, ...x) => editaPeticion(ruta, extras(x).propsToMatch), 'trusted-json-edit-fetch-request': (ruta, c) => editaPeticion(ruta, c),
    'trusted-edit-inbound-object': (c, pos, ruta) => { const j = rutaJson(ruta); envuelve(c, (o, t, a) => { const v = a[+pos]; try { if (v !== null && typeof v === 'object' && j.hay(v)) { const n = lee(escribe(v)); if (j.aplica(n)) a[+pos] = n; } } catch { } return AP(o, t, a); }); },
    'trusted-replace-outbound-text': (c, p, r = '', ...x) => { const f = reemplaza(p, r), q = extras(x).condition, k = q ? patron(q) : /^/; envuelve(c, (o, t, a) => { const v = AP(o, t, a); return typeof v === 'string' && k.test(v) ? f(v) : v; }); },
    'set-attr': (s, n, v = '') => siempre(() => { for (const e of document.querySelectorAll(s)) { const x = /^\[.+\]$/.test(v) ? e.getAttribute(v.slice(1, -1)) : v; if (x !== null && !/^\s*javascript:/i.test(x) && !/^on/i.test(n) && e.getAttribute(n) !== x) e.setAttribute(n, x); } }),
    'm3u-prune': (p, u) => { const q = patron(p), f = t => !t.startsWith('#EXTM3U') ? t : p[0] === '/' && /[ms]/.test(p.slice(p.lastIndexOf('/'))) ? t.replace(new RegExp(p.slice(1, p.lastIndexOf('/')), 'gms'), '') : t.split('\n').filter((l, i, L) => !q.test(l) && !(l.startsWith('#EXTINF') && q.test(L[i + 1] || ''))).join('\n'); cambiaFetch(u, f); cambiaXhr(u, f); },
    'xml-prune': (s, si, u) => { const f = t => { if (!/^\s*</.test(t)) return t; try { const d = new DOMParser().parseFromString(t, 'text/xml'); if (si && !d.querySelector(si)) return t; const l = d.querySelectorAll(s); if (!l.length) return t; l.forEach(e => e.remove()); return new XMLSerializer().serializeToString(d); } catch { return t; } }; cambiaFetch(u, f); cambiaXhr(u, f); },
    'href-sanitizer': (s, de = 'text') => siempre(() => { for (const e of document.querySelectorAll(s)) { if (e.localName !== 'a') continue; let u = ''; try { u = de === 'text' ? e.textContent.trim().replace(/^[^\x21-\x7e]+/, '') : de[0] === '[' ? e.getAttribute(de.slice(1, -1)) : de[0] === '?' ? new URL(e.href).searchParams.get(de.slice(1).split(/[ &]/)[0]) : ''; if (de === 'text' && !/^https?:/.test(u)) u = 'https://' + u; if (/^https?:$/.test(new URL(u).protocol) && e.href !== u && new URL(u).hostname.includes('.')) e.setAttribute('href', u); } catch { } } }, ['href']),
    'remove-node-text': (n, t) => { const p = casa(t); nodos(n, v => p(v) ? '' : undefined); },
    'replace-node-text': (n, p, r = '', ...x) => { const f = reemplaza(p, r), o = extras(x), c = o.condition ? patron(o.condition) : /^/, no = o.excludes ? patron(o.excludes) : null; let quedan = +o.sedCount || Infinity; nodos(n, v => { if (!quedan || !c.test(v) || no?.test(v)) return; const w = f(v); if (w !== v) quedan--; return w; }); },
    'remove-cookie': p => { const q = patron(p), f = () => { for (const c of document.cookie.split(';')) { const n = c.split('=')[0].trim(); if (!n || !q.test(n)) continue; for (const d of ['', ...partes.slice(0, -1).map((_, i) => '; domain=.' + partes.slice(i).join('.'))]) document.cookie = `${n}=; path=/; max-age=-1000${d}`; } }; f(); addEventListener('beforeunload', f); alListo(f); },
    'set-cookie': (n, v) => { if (/^(true|false|yes|no|y|n|ok|on|off|accept(ed)?|reject(ed)?|allow(ed)?|den(y|ied)|necessary|required|essential|hide|hidden|dismiss(ed)?|close(d)?|\d{1,5}|)$/i.test(v)) galleta(n, v); },
    'trusted-set-cookie': (n, v, dura) => { const s = dura === '1year' ? 31536000 : dura === '1day' ? 86400 : parseInt(dura); galleta(n, encodeURIComponent(v === '$now$' ? Date.now() : v === '$currentDate$' ? new Date() : v), s ? '; max-age=' + s : ''); },
    'set-local-storage-item': (k, v) => guarda('localStorage', k, v), 'set-session-storage-item': (k, v) => guarda('sessionStorage', k, v), 'trusted-set-local-storage-item': (k, v) => guarda('localStorage', k, v, true), 'trusted-set-session-storage-item': (k, v) => guarda('sessionStorage', k, v, true),
    'nowebrtc': () => { for (const k of ['RTCPeerConnection', 'webkitRTCPeerConnection']) if (W[k]) W[k] = class { close() { } createDataChannel() { return { close: nada, send: nada }; } createOffer() { return Promise.resolve({}); } createAnswer() { return Promise.resolve({}); } setLocalDescription() { return Promise.resolve(); } setRemoteDescription() { return Promise.resolve(); } addEventListener() { } }; },
    'remove-attr': (a, s) => { const l = a.split(/\s*\|\s*/), q = s || l.map(x => `[${CSS.escape(x)}]`).join(); siempre(() => { for (const e of document.querySelectorAll(q)) for (const x of l) e.removeAttribute(x); }, l); },
    'remove-class': (a, s) => { const l = a.split(/\s*\|\s*/), q = s || l.map(x => '.' + CSS.escape(x)).join(); siempre(() => { for (const e of document.querySelectorAll(q)) e.classList.remove(...l); }, ['class']); },
    'noeval': () => { W.eval = new Proxy(W.eval, { apply: nada }); }, 'noeval-if': t => { const p = patron(t); W.eval = new Proxy(W.eval, { apply: (o, th, a) => p.test(String(a[0])) ? undefined : o(a[0]) }); },
    'nobab': () => { const k = [['blockadblock'], ['babasbm'], [/getItem\('babn'\)/], ['getElementById', 'String.fromCharCode', 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789', 'charAt', 'DOMContentLoaded', 'AdBlock', 'addEventListener', 'doScroll', 'fromCharCode', '<<2|r>>4', 'sessionStorage', 'clientWidth', 'localStorage', 'Math', 'random']], es = t => k.some(l => l.filter(x => x instanceof RegExp ? x.test(t) : t.includes(x)).length / l.length >= .8); W.eval = new Proxy(W.eval, { apply: (o, th, a) => es(String(a[0])) ? undefined : o(a[0]) }); envuelve('setTimeout', (o, t, a) => typeof a[0] === 'string' && /\.bab_elementid.$/.test(a[0]) ? 0 : AP(o, t, a)); },
    'nofab': () => { const F = class { setOption() { return this; } check() { this.f?.(); return true; } emitEvent() { return this; } clearEvent() { } on(d, f) { if (!d) f(); return this; } onDetected() { return this; } onNotDetected(f) { this.f = f; f(); return this; } }; for (const [n, i] of [['FuckAdBlock', 'fuckAdBlock'], ['BlockAdBlock', 'blockAdBlock'], ['SniffAdBlock', 'sniffAdBlock']]) { W[n] = F; W[i] = new F; } },
    'popads-dummy': () => { for (const k of ['PopAds', 'popns']) try { Object.defineProperty(W, k, { value: {} }); } catch { } }, 'alert-buster': () => { W.alert = nada; }, 'noalert': () => { W.alert = nada; },
    'close-window': r => { if (!r || patron(r).test(location.pathname + location.search)) W.close(); }, 'window.name-defuser': () => { if (W === W.top) W.name = ''; },
    'disable-newtab-links': () => document.addEventListener('click', e => { if (e.target.closest?.('a[target="_blank"]')) e.preventDefault(); }, true),
    'prevent-refresh': () => alListo(() => { if (document.querySelector('meta[http-equiv="refresh" i]')) W.stop(); }),
    'spoof-css': (s, ...p) => { const v = extras(p), q = Object.fromEntries(Object.entries(v).map(([k, x]) => [k.replace(/-([a-z])/g, (_, c) => c.toUpperCase()), x])); envuelve('getComputedStyle', (o, t, a) => { const r = AP(o, t, a); let m; try { m = a[0].matches(s); } catch { } return !m ? r : new Proxy(r, { get: (b, k) => k in q ? q[k] : k === 'getPropertyValue' ? n => v[n] ?? b.getPropertyValue(n) : typeof b[k] === 'function' ? b[k].bind(b) : b[k] }); }); },
    'call-nothrow': c => envuelve(c, (o, t, a) => { try { return AP(o, t, a); } catch { } }),
    'trusted-suppress-native-method': (c, firma, modo = 'abort', p) => { const l = firma.split(/\s*\|\s*/).map(s => { const m = s.match(/^"(.*)"$/s); if (m) { const q = patron(m[1]); return x => q.test(String(x)); } return s === '' ? () => true : x => String(x) === s; }); envuelve(c, (o, t, a) => { if (l.every((f, i) => f(a[i])) && pila(p)) { if (modo === 'abort') corta(); return undefined; } return AP(o, t, a); }); },
    'trusted-prevent-dom-bypass': (c, prop) => envuelve(c, (o, t, a) => { const r = AP(o, t, a); for (const e of a) try { if (e instanceof HTMLIFrameElement && e.contentWindow) { if (!prop) Object.defineProperty(e, 'contentWindow', { value: W }); else { let x = W, y = e.contentWindow; const l = prop.split('.'), n = l.pop(); for (const k of l) { x = x[k]; y = y[k]; } y[n] = x[n]; } } } catch { } return r; }),
    'trusted-replace-argument': (c, pos, v, ...x) => { const o1 = extras(x), q = o1.condition ? patron(o1.condition) : /^/, r = v.startsWith('repl:') ? v.slice(5).match(/^\/(.+?)(?<!\\)\/(.*)\/([a-z]*)$/s) : null, f = r ? y => String(y).replace(new RegExp(r[1], r[3]), r[2]) : (() => { const y = valor(v, true); return () => y; })(); const cambia = a => { const i = pos < 0 ? a.length + +pos : +pos; if (i >= 0 && i < a.length && q.test(typeof a[i] === 'function' ? Function.prototype.toString.call(a[i]) : String(a[i]))) a[i] = f(a[i]); return a; }; envuelve(c, { apply: (o, t, a) => AP(o, t, cambia(a)), construct: (o, a, n) => Reflect.construct(o, cambia(a), n) }); },
    'trusted-click-element': (s, _, espera) => alListo(() => { const l = s.split(/\s*,\s*/); let n = 0; setTimeout(function f() { const e = document.querySelector(l[0]); if (e) { e.click(); l.shift(); } if (l.length && n++ < 40) setTimeout(f, 250); }, parseInt(espera) || 1); }),
    'evaldata-prune': (r, precisa) => envuelve('eval', (o, t, a) => { const v = o(a[0]); return typeof v === 'object' ? poda(v, r, precisa) : v; }),
    'prevent-canvas': t => envuelve('HTMLCanvasElement.prototype.getContext', (o, th, a) => casa(t)(String(a[0])) ? null : AP(o, th, a)),
  };
  const ALIAS = { 'trusted-prevent-fetch': 'no-fetch-if', 'trusted-prevent-xhr': 'no-xhr-if', 'trusted-set-attr': 'set-attr', 'trusted-json-edit': 'json-edit', 'trusted-json-edit-fetch-response': 'json-edit-fetch-response', 'trusted-json-edit-xhr-response': 'json-edit-xhr-response', aopr: 'abort-on-property-read', aopw: 'abort-on-property-write', aost: 'abort-on-stack-trace', acs: 'abort-current-script', acis: 'abort-current-script', 'abort-current-inline-script': 'abort-current-script', set: 'set-constant', aeld: 'addEventListener-defuser', 'prevent-addEventListener': 'addEventListener-defuser',
    nostif: 'no-setTimeout-if', 'prevent-setTimeout': 'no-setTimeout-if', 'setTimeout-defuser': 'no-setTimeout-if', nosiif: 'no-setInterval-if', 'prevent-setInterval': 'no-setInterval-if', 'setInterval-defuser': 'no-setInterval-if', norafif: 'no-requestAnimationFrame-if', 'prevent-requestAnimationFrame': 'no-requestAnimationFrame-if',
    'nano-stb': 'adjust-setTimeout', 'nano-setTimeout-booster': 'adjust-setTimeout', 'nano-sib': 'adjust-setInterval', 'nano-setInterval-booster': 'adjust-setInterval', nowoif: 'window.open-defuser', 'no-window-open-if': 'window.open-defuser', 'prevent-window-open': 'window.open-defuser', 'prevent-fetch': 'no-fetch-if', 'prevent-xhr': 'no-xhr-if',
    'trusted-rpfr': 'trusted-replace-fetch-response', 'trusted-replace-response': 'trusted-replace-fetch-response', rmnt: 'remove-node-text', rpnt: 'replace-node-text', 'trusted-rpnt': 'replace-node-text', 'trusted-replace-node-text': 'replace-node-text', 'cookie-remover': 'remove-cookie', 'set-cookie-reload': 'set-cookie', 'trusted-set-constant': 'trusted-set', ra: 'remove-attr', rc: 'remove-class', silentNoeval: 'noeval', 'noeval-silent': 'noeval', 'prevent-eval-if': 'noeval-if',
    'bab-defuser': 'nobab', 'fuckadblock.js-3.2.0': 'nofab', 'popads.net': 'popads-dummy', popads: 'popads-dummy', 'refresh-defuser': 'prevent-refresh' };
  const real = n => { n = n.replace(/\.js$/, ''); return ALIAS[n] ?? n; };
  const quitadas = new Set([...fuera].map(e => { const a = e.split('\x02'); return [real(a[0]), ...a.slice(1)].join('\x02'); }));
  for (const e of mias) {
    const [n, ...a] = e.split('\x02'), k = real(n);
    if (quitadas.has([k, ...a].join('\x02')) || (k in T === false)) continue;
    try { T[k](...a); } catch { } // valor no admitido: se ignora solo esa trampa
  }
})();
