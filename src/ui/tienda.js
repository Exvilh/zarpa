// En la tienda de Chrome, el botón grande de cada ficha añade la extensión a Candil. Antes de instalar, Candil pregunta.
if (location.hostname === 'chromewebstore.google.com' && window === window.top) {
  const boton = e => { const b = e?.closest?.('button'); return b && location.pathname.startsWith('/detail/') && /\b(Chrome|Candil)\b/.test(b.innerText) ? b : null; };
  addEventListener('click', e => { if (!e.isTrusted || !boton(e.target)) return; e.preventDefault(); e.stopImmediatePropagation(); chrome.webview.postMessage({ t: 'anadir' }); }, true);
  let t = 0;
  const rotula = () => { t = 0; for (const b of document.querySelectorAll('button')) if (boton(b)) { const w = document.createTreeWalker(b, NodeFilter.SHOW_TEXT); for (let n; n = w.nextNode();) if (n.nodeValue.includes('Chrome')) n.nodeValue = n.nodeValue.replace('Chrome', 'Candil'); } };
  new MutationObserver(() => t ||= setTimeout(rotula, 100)).observe(document, { childList: true, subtree: true });
}
