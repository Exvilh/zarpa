(() => {
  const id = [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, '0')).join('');
  const F = class { get(o, f) { setTimeout(() => (f || o)(id, []), 1); } };
  Object.assign(F, { get: (o, f) => setTimeout(() => (f || o)([]), 1), getPromise: () => Promise.resolve([]), x64hash128: () => id,
    load: () => Promise.resolve({ get: () => Promise.resolve({ visitorId: id, components: {}, confidence: { score: .5 } }) }) });
  window.Fingerprint2 = window.FingerprintJS = F;
})();
