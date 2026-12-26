(() => {
  const listo = { loaded: true, push: () => 0, length: 0 };
  window.adsbygoogle = listo;
  const marca = () => document.querySelectorAll('.adsbygoogle').forEach(e => e.setAttribute('data-adsbygoogle-status', 'done'));
  document.readyState === 'loading' ? addEventListener('DOMContentLoaded', marca) : marca();
})();
