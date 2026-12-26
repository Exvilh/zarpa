// Reglas que miran a dónde apunta un enlace. En una hoja de estilos el motor las comprobaría todas en cada enlace
// y en cada cambio; aquí cada enlace se mira una vez, y solo si sale de la web.
(() => {
  const reglas = /*LENTOS*/[].join(','), casa = location.hostname;
  if (!reglas) return;
  let hoja = null, nuevos = [], espera = 0;
  function mira(enlaces) {
    let malos = null;
    for (const e of enlaces) if (e.hostname && e.hostname !== casa && e.matches(reglas)) (malos ??= []).push(e);
    if (!malos) return;
    if (!hoja) { hoja = new CSSStyleSheet(); hoja.replaceSync('[zarpa-enlace]{display:none!important}'); }
    if (!document.adoptedStyleSheets.includes(hoja)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hoja];
    for (const e of malos) e.setAttribute('zarpa-enlace', '');
  }
  function repasa() {
    espera = 0;
    const l = nuevos; nuevos = [];
    if (l.length > 400) return mira(document.links);
    for (const n of l) if (n.isConnected) { if (n.localName === 'a') mira([n]); if (n.firstElementChild) mira(n.getElementsByTagName('a')); }
  }
  const empieza = () => {
    mira(document.links);
    new MutationObserver(ms => { for (const m of ms) for (const n of m.addedNodes) if (n.nodeType === 1) nuevos.push(n); if (nuevos.length) espera ||= requestIdleCallback(repasa, { timeout: 150 }); }).observe(document, { childList: true, subtree: true });
  };
  document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', empieza, { once: true }) : empieza();
})();
