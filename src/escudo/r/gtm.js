(() => {
  const llama = o => { for (const k of ['eventCallback', 'event_callback']) if (typeof o?.[k] === 'function') setTimeout(o[k], 1); };
  const d = window.dataLayer = window.dataLayer || [];
  for (const o of d) llama(o?.[2] ?? o);
  d.push = (...a) => { for (const o of a) llama(o?.[2] ?? o); return Array.prototype.push.apply(d, a); };
  d.hide?.end?.();
  window.ga ??= (...a) => { const f = a.at(-1); typeof f === 'function' ? f() : f?.hitCallback?.(); };
})();
