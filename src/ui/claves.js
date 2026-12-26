// Contraseñas: reconoce los formularios de acceso y avisa al programa. El mismo guion vale en Windows y en Mac.
// La web nunca recibe la lista de cuentas: el desplegable lo dibuja el programa, y aquí solo llega la contraseña que la persona ha pulsado.
// Con una orden, hace una sola cosa y termina: rellenar, o mirar si queda a la vista un campo de contraseña.
((orden, envia) => {
  if (window.top !== window || !isSecureContext || !/^https?:$/.test(location.protocol) || location.hostname === 'zarpa.internal') return false;
  const vistas = new WeakSet(); // las que han sido de contraseña: con «mostrar» pasan a ser de texto
  const esClave = e => e.type === 'password' || vistas.has(e);
  const deTexto = e => /^(text|email|tel|)$/.test(e.type) && !vistas.has(e);
  const visible = e => !e.disabled && e.offsetWidth > 10 && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
  const senas = e => `${e.name} ${e.id} ${e.placeholder} ${e.getAttribute('aria-label') || ''}`;
  const auto = e => (e.getAttribute('autocomplete') || '').toLowerCase();
  const otroCodigo = e => /one-time|cc-/.test(auto(e)) || /\b(otp|cvv|cvc|csc|captcha)\b|one.?time|card.?(number|code)/i.test(senas(e)); // códigos de un solo uso y tarjetas
  const ambito = e => [...(e.form ? e.form.elements : e.getRootNode().querySelectorAll('input'))].filter(x => x.tagName === 'INPUT' && x.type !== 'hidden');
  const claves = l => l.filter(e => esClave(e) && !otroCodigo(e));
  const pareceUsuario = e => deTexto(e) && !otroCodigo(e) && (/username|webauthn|email/.test(auto(e)) || e.type === 'email' || /user|usuari|login|e-?mail|correo|identif|account|\bdni\b|\bnif\b/i.test(senas(e))) && !/search|buscar|coupon|cup[oó]n/i.test(senas(e));

  /// El campo del nombre que acompaña a una contraseña: el que lo dice, o el de texto que va justo antes.
  const usuarioDe = (l, clave) => {
    const antes = l.slice(0, l.indexOf(clave)).filter(e => deTexto(e) && !otroCodigo(e));
    return antes.findLast(e => /username/.test(auto(e)) && (visible(e) || e.value)) || antes.findLast(visible) || antes.findLast(e => e.value && pareceUsuario(e)) || null;
  };
  /// usuario, clave (una que ya se tiene), nueva (una por inventar) o nada.
  const tipo = e => {
    if (e.tagName !== 'INPUT' || e.readOnly) return '';
    const l = ambito(e);
    if (esClave(e)) {
      if (otroCodigo(e)) return '';
      if (/new-password/.test(auto(e))) return 'nueva';
      if (/current-password/.test(auto(e))) return 'clave';
      const c = claves(l).filter(visible), n = c.indexOf(e);
      if (c.length > 2) return n ? 'nueva' : 'clave';
      if (c.length === 2) return !n && /actual|current|old|antigua/i.test(senas(e)) ? 'clave' : 'nueva';
      return /sign.?up|regist|crear|create|alta\b/i.test(`${e.form?.id} ${e.form?.name} ${e.form?.getAttribute('action')} ${location.pathname}`) ? 'nueva' : 'clave';
    }
    if (!deTexto(e)) return '';
    const c = claves(l).find(visible);
    return c && usuarioDe(l, c) === e || pareceUsuario(e) ? 'usuario' : '';
  };
  const conFoco = () => { let a = document.activeElement; while (a?.shadowRoot?.activeElement) a = a.shadowRoot.activeElement; return a?.tagName === 'INPUT' ? a : null; };

  if (orden) {
    const todos = [...document.querySelectorAll('input')], foco = conFoco();
    if (orden.op === 'mira') return claves(todos).some(visible);
    if (location.origin !== orden.origen) return false; // la página ha cambiado entre medias
    const pon = (e, v) => {
      if (!e || e.readOnly || e.disabled) return false;
      e.focus({ preventScroll: true });
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(e, v); // así también se enteran React y similares
      e.dispatchEvent(new InputEvent('input', { bubbles: true, composed: true, inputType: 'insertReplacementText', data: v }));
      e.dispatchEvent(new Event('change', { bubbles: true }));
      return true;
    };
    const e = foco && tipo(foco) ? foco : claves(todos).find(visible) || todos.find(x => visible(x) && pareceUsuario(x));
    if (!e) return false;
    const l = ambito(e), c = claves(l).filter(visible);
    if (orden.nueva) return c.filter(x => x === e || tipo(x) === 'nueva').map(x => pon(x, orden.clave)).some(Boolean);
    const k = esClave(e) ? e : c[0], u = esClave(e) ? usuarioDe(l, e) : e;
    let hecho = false;
    if (u && visible(u) && orden.usuario) hecho = pon(u, orden.usuario);
    if (k && tipo(k) !== 'nueva' || k === e) hecho = pon(k, orden.clave) || hecho;
    return hecho;
  }

  // ── Dónde está la persona ──
  let abierto = false, ultimo = '';
  const dice = (op, m) => envia({ t: 'clave', op, ...m });
  const cierra = () => { if (abierto) { abierto = false; dice('fuera'); } };
  const mio = ev => { const e = ev.composedPath()[0]; return e?.tagName === 'INPUT' ? e : null; };
  const abre = e => {
    if (e.type === 'password') vistas.add(e);
    const t = visible(e) && tipo(e); if (!t) return;
    const r = e.getBoundingClientRect(); abierto = true;
    dice('foco', { tipo: t, x: r.left, y: r.top, w: r.width, h: r.height, max: e.maxLength > 0 ? e.maxLength : 0 });
  };
  const oye = (n, f) => addEventListener(n, f, { capture: true, passive: true });
  oye('focusin', ev => { const e = mio(ev); if (e && !e.value && (navigator.userActivation?.hasBeenActive ?? true)) abre(e); }); // si el foco lo pone la web al cargar, se espera al primer clic
  oye('pointerdown', ev => { const e = mio(ev); if (e && ev.isTrusted) abre(e); });
  oye('focusout', cierra); oye('scroll', cierra); oye('resize', cierra); oye('blur', ev => { if (ev.target === window) cierra(); });
  oye('input', ev => { const e = mio(ev); if (e && ev.isTrusted) { if (e.value) cierra(); else abre(e); } });

  // ── Qué se envía ──
  let reloj = 0;
  const recoge = e => {
    const f = e instanceof HTMLFormElement ? e : e.form || e.closest?.('form'), l = [...(f ? f.elements : e.getRootNode().querySelectorAll('input'))].filter(x => x.tagName === 'INPUT' && x.type !== 'hidden');
    const c = claves(l).filter(x => x.value);
    if (!c.length) { const u = l.find(x => visible(x) && x.value && pareceUsuario(x)); if (u) dice('usuario', { usuario: u.value.trim() }); return; }
    // Con dos o más: la última es la nueva, y si se repite es que la confirman.
    const k = c.length > 1 ? c.at(-1) : c[0], u = usuarioDe(l, c[0]), m = { usuario: u ? u.value.trim() : '', valor: k.value };
    const s = JSON.stringify(m); if (s === ultimo) return; ultimo = s; setTimeout(() => ultimo = '', 1000);
    dice('envio', m);
    // Muchas webs entran sin cambiar de página: se sabe porque el formulario desaparece.
    let n = 0; clearInterval(reloj);
    reloj = setInterval(() => { if (!claves(l).some(x => x.isConnected && visible(x)) && !claves([...document.querySelectorAll('input')]).some(visible)) { clearInterval(reloj); dice('dentro'); } else if (++n > 40) clearInterval(reloj); }, 500);
  };
  oye('submit', ev => recoge(ev.target));
  oye('click', ev => { const b = ev.isTrusted && ev.composedPath().find(x => x.matches?.('button,[role=button],input[type=submit],input[type=button],input[type=image],a')); if (b) recoge(b); });
  oye('keydown', ev => { const e = mio(ev); if (ev.key === 'Escape') cierra(); else if (e && ev.key === 'Enter' && ev.isTrusted) recoge(e); });
})(/*ORDEN*/null, /*ENVIA*/null)
