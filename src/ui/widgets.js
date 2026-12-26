// Los widgets de la página de inicio. Cada uno se dibuja con sus datos y los guarda con guarda(); ninguno trabaja mientras no se mira.
const Widgets = (() => {
  let lista = [], caja, manda, extra = {}, lleva = null;
  const e = (t, x, c, a) => { const n = document.createElement(t); if (x) n.textContent = x; if (c) n.className = c; for (const k in a) n.setAttribute(k, a[k]); return n };
  const svg = (d, c) => { const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('aria-hidden', 'true'); if (c) s.setAttribute('class', c); s.innerHTML = d; return s };
  const guarda = () => manda({ t: 'widgets', v: JSON.stringify(lista) });
  let q = 0; const luego = () => { clearTimeout(q); q = setTimeout(guarda, 500) };
  addEventListener('pagehide', () => { if (q) guarda() });

  const SOL = '<circle cx="12" cy="12" r="4.2"/><path d="M12 3v2M12 19v2M3 12h2M19 12h2M5.600 5.6 7 7M17 17l1.400 1.4M5.600 18.4 7 17M17 7l1.400-1.4"/>', LUNA = '<path d="M20 14.5A8.500 8.5 0 1 1 9.5 4a7 7 0 0 0 10.5 10.5Z"/>', NUBE = '<path d="M7 18.5a4.200 4.2 0 0 1-.4-8.4 5.5 5.5 0 0 1 10.6-.6A4.500 4.5 0 0 1 17 18.5Z"/>', ALTA = '<path d="M7 14.5a3.800 3.8 0 0 1-.4-7.6 5.3 5.3 0 0 1 10.3-.5 4 4 0 0 1 .1 8.1Z"/>';
  const cielo = (c, dia) => c === 0 ? ['Despejado', dia ? SOL : LUNA] : c < 3 ? ['Algunas nubes', NUBE] : c === 3 ? ['Nublado', NUBE] : c < 50 ? ['Niebla', '<path d="M4 9h16M6 13h12M4 17h16"/>'] : c < 70 || c > 79 && c < 83 ? ['Lluvia', ALTA + '<path d="m8.500 17.5-1 3M12.500 17.5l-1 3M16.500 17.5l-1 3"/>'] : c < 80 || c < 90 ? ['Nieve', ALTA + '<path d="M8 18.5v.01M12 20.5v.01M16 18.5v.01"/>'] : ['Tormenta', ALTA + '<path d="m13 14.5-3 4h3l-2 3.5"/>'];

  const T = {
    tiempo: { n: 'El tiempo', d: 'Pregunta a Open-Meteo solo por la ciudad que escribas.', i: SOL, pinta(c, w) {
      const D = w.d;
      if (!D.lat) {
        const f = e('form', '', 'wf'), i = e('input', '', '', { placeholder: 'Tu ciudad', 'aria-label': 'Tu ciudad', autocomplete: 'off' }), p = e('p', 'Escribe tu ciudad y pulsa Intro.'); f.append(i);
        f.onsubmit = async v => { v.preventDefault(); if (!i.value.trim()) return; p.textContent = 'Buscando…'; try { const r = (await (await fetch('https://geocoding-api.open-meteo.com/v1/search?count=1&language=es&name=' + encodeURIComponent(i.value.trim()))).json()).results; if (!r) { p.textContent = 'No encuentro esa ciudad. Prueba con otra cercana.'; return } w.d = { n: r[0].name, lat: +r[0].latitude.toFixed(2), lon: +r[0].longitude.toFixed(2) }; guarda(); T.tiempo.pinta(c, w) } catch { p.textContent = 'No hay conexión con Open-Meteo. Prueba dentro de un rato.' } };
        c.replaceChildren(f, p); return
      }
      const dibuja = () => {
        const k = D.v, [t, s] = cielo(k.c, k.dia), a = e('div', '', 'wt'), g = e('b', Math.round(k.t) + '°'), z = e('div'); z.append(e('span', D.n), e('small', t)); a.append(svg(s, 'cielo'), g, z);
        const r = e('div', '', 'wd'); k.d.forEach((x, n) => { const o = e('div'), [tt, ss] = cielo(x[0], 1), m = svg(ss); m.setAttribute('aria-label', tt); o.append(e('small', n ? new Date(x[3]).toLocaleDateString('es', { weekday: 'short' }) : 'hoy'), m, e('span', Math.round(x[1]) + '°'), e('small', Math.round(x[2]) + '°')); r.append(o) });
        const b = e('button', 'Cambiar de ciudad', 'wl'); b.onclick = () => { w.d = {}; guarda(); T.tiempo.pinta(c, w) }; c.replaceChildren(a, r, b)
      };
      if (D.v) dibuja(); else c.replaceChildren(e('p', 'Mirando el cielo de ' + D.n + '…'));
      if (!D.v || Date.now() - D.h > 18e5) fetch(`https://api.open-meteo.com/v1/forecast?latitude=${D.lat}&longitude=${D.lon}&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4`).then(r => r.json()).then(j => { const y = j.daily; D.v = { t: j.current.temperature_2m, c: j.current.weather_code, dia: j.current.is_day, d: y.time.map((f, n) => [y.weather_code[n], y.temperature_2m_max[n], y.temperature_2m_min[n], f + 'T12:00']) }; D.h = Date.now(); guarda(); dibuja() }).catch(() => { if (!D.v) c.replaceChildren(e('p', 'No hay conexión con Open-Meteo. Se intentará al abrir otra pestaña.')) });
    } },
    notas: { n: 'Nota rápida', d: 'Se guarda sola mientras escribes.', i: '<path d="M5 4h14v11l-5 5H5Z"/><path d="M14 20v-5h5M8.500 8.5h7M8.500 12h5"/>', pinta(c, w) { const a = e('textarea', '', '', { placeholder: 'Escribe lo que no quieras olvidar', 'aria-label': 'Nota', spellcheck: 'false', maxlength: 5000 }); a.value = w.d.x || ''; a.oninput = () => { w.d.x = a.value; luego() }; c.replaceChildren(a) } },
    tareas: { n: 'Tareas', d: 'Una lista para ir tachando.', i: '<path d="m4 7 1.5 1.5L8.500 5.5M4 16l1.500 1.5 3-3M12 7.5h8M12 16.5h8"/>', pinta(c, w) {
      const l = w.d.l ??= [], u = e('ul'), f = e('form', '', 'wf'), i = e('input', '', '', { placeholder: 'Añadir una tarea', 'aria-label': 'Añadir una tarea', maxlength: 200, autocomplete: 'off' });
      const una = t => { const li = e('li'), la = e('label'), k = e('input', '', 'k', { type: 'checkbox' }), b = e('button', '×', 'wq', { 'aria-label': 'Quitar ' + t.x }); k.checked = t.h; li.classList.toggle('h', !!t.h); k.onchange = () => { t.h = k.checked; li.classList.toggle('h', t.h); luego() }; b.onclick = () => { l.splice(l.indexOf(t), 1); luego(); const y = () => li.remove(), m = mueve(li, { opacity: [1, 0], transform: ['none', 'translateX(16px)'] }, { duration: 150 }); m ? m.onfinish = y : y() }; la.append(k, e('span', t.x)); li.append(la, b); return li };
      u.append(...l.map(una)); f.append(i); f.onsubmit = v => { v.preventDefault(); const x = i.value.trim(); if (!x || l.length > 99) return; const t = { x, h: false }; l.push(t); i.value = ''; const li = una(t); u.append(li); mueve(li, { opacity: [0, 1], transform: ['translateY(8px)', 'none'] }, { duration: 220, easing: 'ease-out' }); luego() }; c.replaceChildren(u, f)
    } },
    calendario: { n: 'Calendario', d: 'El mes, con el día de hoy marcado.', i: '<rect x="4" y="5.5" width="16" height="14.5" rx="3"/><path d="M4 10h16M8.500 3.5v4M15.500 3.5v4"/>', pinta(c, w, m = 0) {
      const h = new Date, p = new Date(h.getFullYear(), h.getMonth() + m, 1), n = new Date(p.getFullYear(), p.getMonth() + 1, 0).getDate(), a = e('div', '', 'wc'), g = e('div', '', 'wm'), t = p.toLocaleDateString('es', { month: 'long', year: p.getFullYear() === h.getFullYear() ? undefined : 'numeric' });
      const f = (x, d, l) => { const b = e('button', '', 'wq', { 'aria-label': l }); b.append(svg(x)); b.onclick = () => { T.calendario.pinta(c, w, m + d); mueve(c.lastChild, { opacity: [0, 1], transform: [`translateX(${d * 22}px)`, 'none'] }, { duration: 240, easing: 'cubic-bezier(.2,.9,.3,1)' }) }; return b };
      a.append(f('<path d="m15 5-7 7 7 7"/>', -1, 'Mes anterior'), e('b', t[0].toUpperCase() + t.slice(1)), f('<path d="m9 5 7 7-7 7"/>', 1, 'Mes siguiente')); for (const d of 'LMXJVSD') g.append(e('small', d)); for (let i = (p.getDay() + 6) % 7; i--;) g.append(e('span')); for (let i = 1; i <= n; i++) g.append(e('span', i, !m && i === h.getDate() ? 'hoy' : '')); c.replaceChildren(a, g)
    } },
    cuenta: { n: 'Cuenta atrás', d: 'Los días que faltan para algo que esperas.', i: '<circle cx="12" cy="13.5" r="7"/><path d="M12 9.5v4l2.500 1.5M9.500 3.5h5"/>', pinta(c, w) {
      const D = w.d; if (!D.f) { const f = e('form', '', 'wf'), x = e('input', '', '', { placeholder: 'Qué esperas', 'aria-label': 'Qué esperas', maxlength: 60 }), y = e('input', '', '', { type: 'date', 'aria-label': 'Fecha', required: '' }), b = e('button', 'Empezar', 'a'); f.append(x, y, b); f.onsubmit = v => { v.preventDefault(); w.d = { n: x.value.trim(), f: y.value }; guarda(); T.cuenta.pinta(c, w) }; c.replaceChildren(f); return }
      const h = new Date, [a, m, d] = D.f.split('-').map(Number), n = Math.round((Date.UTC(a, m - 1, d) - Date.UTC(h.getFullYear(), h.getMonth(), h.getDate())) / 864e5), k = e('div', '', 'wn'), b = e('button', 'Cambiar', 'wl'); k.append(e('b', n === 0 ? '¡Hoy!' : Math.abs(n) + ''), e('span', (n === 0 ? '' : n > 0 ? (n === 1 ? 'día para ' : 'días para ') : (n === -1 ? 'día desde ' : 'días desde ')) + (D.n || new Date(a, m - 1, d).toLocaleDateString('es', { day: 'numeric', month: 'long' })))); b.onclick = () => { w.d = {}; T.cuenta.pinta(c, w) }; c.replaceChildren(k, b)
    } },
    memoria: { n: 'Memoria', d: 'Lo que ocupa Zarpa en este momento.', i: '<path d="M4 17a8.500 8.5 0 1 1 16 0"/><path d="m12 15 4-5"/>', pinta(c) { const k = e('div', '', 'wn'), b = e('b', '…'), s = e('span', 'ocupa Zarpa ahora'); k.append(b, s); c.replaceChildren(k); extra.memoria = m => { b.textContent = m.mb < 1000 ? m.mb + ' MB' : (m.mb / 1024).toFixed(1).replace('.', ',') + ' GB'; s.textContent = 'ocupa Zarpa con ' + (m.pest === 1 ? 'una pestaña' : m.pest + ' pestañas') }; manda({ t: 'memoria' }) } },
  };

  function uno(w) {
    const t = T[w.id], c = e('section', '', 'wi'), h = e('header'), b = e('button', '×', 'wq', { 'aria-label': 'Quitar ' + t.n }), z = e('div', '', 'wz'); c.dataset.id = w.id; c.classList.add('w-' + w.id);
    b.onclick = () => { lista = lista.filter(x => x !== w); guarda(); const y = () => coloca(() => c.remove()), m = mueve(c, { opacity: [1, 0], transform: ['none', 'scale(.9)'] }, { duration: 170, fill: 'forwards' }); m ? m.onfinish = y : y() };
    h.append(svg(t.i), e('h2', t.n), b); h.draggable = true; h.ondragstart = v => { lleva = c; v.dataTransfer.setDragImage(c, 20, 20); requestAnimationFrame(() => c.classList.add('v')) }; h.ondragend = () => { c.classList.remove('v'); lleva = null; const o = [...caja.children].map(x => x.dataset.id); lista.sort((x, y) => o.indexOf(x.id) - o.indexOf(y.id)); guarda() };
    c.ondragover = v => { if (!lleva || lleva === c) return; v.preventDefault(); const l = [...caja.children], d = l.indexOf(lleva) < l.indexOf(c); coloca(() => c[d ? 'after' : 'before'](lleva)) };
    c.append(h, z); t.pinta(z, w); return c
  }
  function coloca(f) { const v = new Map([...caja.children].map(x => [x, x.getBoundingClientRect()])); f(); for (const [x, o] of v) { if (!x.isConnected) continue; const n = x.getBoundingClientRect(), a = o.x - n.x, b = o.y - n.y; if (a || b) mueve(x, { transform: [`translate(${a}px,${b}px)`, 'none'] }, { duration: 300, easing: 'cubic-bezier(.2,.9,.3,1)' }) } }

  return {
    pon(nodo, texto, envia, sinMemoria) { caja = nodo; manda = envia; if (sinMemoria) delete T.memoria; try { lista = JSON.parse(texto || '[]').filter(w => T[w.id]) } catch { lista = [] } for (const w of lista) w.d ??= {}; caja.replaceChildren(...lista.map(uno)) },
    // Desde otra pestaña: solo se rehace si aquí no se está escribiendo.
    cambia(texto) { if (texto !== JSON.stringify(lista) && !caja.contains(document.activeElement)) this.pon(caja, texto, manda) },
    dato(k, v) { extra[k]?.(v) },
    elige(nodo) { nodo.replaceChildren(...Object.entries(T).map(([id, t]) => { const l = e('label', '', 'we'), x = e('div'), k = e('input', '', 'i', { type: 'checkbox', role: 'switch' }); k.checked = lista.some(w => w.id === id); x.append(e('b', t.n), e('small', t.d)); k.onchange = () => { if (k.checked) { const w = { id, d: {} }; lista.push(w); const n = uno(w); coloca(() => caja.append(n)); mueve(n, { opacity: [0, 1], transform: ['translateY(20px) scale(.94)', 'none'] }, { duration: 320, easing: 'cubic-bezier(.2,1.2,.3,1)' }); guarda() } else caja.querySelector('.w-' + id)?.querySelector('header .wq').click() }; l.append(svg(t.i), x, k); return l })) },
  };
})();
