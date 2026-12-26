// Analytics de pega: responde a las llamadas de la web y no envía nada.
(() => {
  const nada = () => { }, t = new Proxy({ get: nada, set: nada, send: nada }, { get: (o, k) => k in o ? o[k] : nada });
  const cola = window[window.GoogleAnalyticsObject || 'ga'], q = cola?.q || [];
  const ga = (...a) => { const f = a.at(-1); if (typeof f === 'function') try { f(t); } catch { } else if (typeof f?.hitCallback === 'function') try { f.hitCallback(); } catch { } };
  Object.assign(ga, { create: () => t, getByName: () => t, getAll: () => [t], remove: nada, loaded: true });
  window[window.GoogleAnalyticsObject || 'ga'] = ga;
  const g = window._gaq; window._gaq = { push: (...a) => { for (const x of a) typeof x === 'function' && x(); return 0; } };
  window._gat = { _getTracker: () => t, _createTracker: () => t, _getTrackerByName: () => t };
  if (Array.isArray(g)) window._gaq.push(...g);
  for (const a of q) ga(...a);
})();
