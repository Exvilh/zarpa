(() => {
  const nada = () => { }, cola = window.apstag?._Q || [];
  const a = window.apstag = { init: (c, f) => typeof f === 'function' && setTimeout(f, 1), fetchBids: (c, f) => typeof f === 'function' && setTimeout(f, 1, []), setDisplayBids: nada, targetingKeys: () => [], renderImp: nada, dpa: nada, rpa: nada, upa: nada,
    _Q: { push: ([c, p]) => c === 'i' ? a.init(...p) : c === 'f' ? a.fetchBids(...p) : 0 } };
  for (const q of cola) a._Q.push(q);
})();
