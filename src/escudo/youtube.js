// YouTube hace esperar unos 5 segundos a quien bloquea anuncios: la respuesta que viene escrita en la página trae
// anuncios, y su servidor retiene el vídeo lo que durarían. Si es así, se pide el vídeo otra vez en cuanto hay
// reproductor, y esa segunda respuesta empieza al momento. No se cambia nada de lo que se envía.
(() => {
  if (window !== window.top || location.pathname !== '/watch') return;
  const desde = performance.now(), direccion = location.href;
  const conAnuncios = () => [...document.scripts].some(s => { const t = s.src ? '' : s.textContent; return t.includes('ytInitialPlayerResponse = {') && /"(adSlots|adPlacements)":\[/.test(t); });

  (function espera() {
    const p = document.getElementById('movie_player'), r = p?.loadVideoById && p.getPlayerResponse?.();
    if (!r?.videoDetails) { if (performance.now() - desde < 15000) setTimeout(espera, 15); return; }
    // En una pestaña de fondo no se toca: recargar haría sonar un vídeo que nadie está viendo.
    if (document.hidden || location.href !== direccion || r.playabilityStatus?.status !== 'OK' || !conAnuncios()) return;
    const { videoId, isLive } = r.videoDetails, startSeconds = r.playerConfig?.playbackStartConfig?.startSeconds || 0;
    if (!isLive && p.getCurrentTime() > startSeconds + .1) return; // ya se está viendo
    p.loadVideoById(isLive ? { videoId } : { videoId, startSeconds });

    // Al recargar, el reproductor olvida la lista de reproducción: se le devuelve.
    if (/[?&]list=/.test(location.search)) (function lista(n) {
      const g = document.querySelector('yt-playlist-manager'), d = g?.getPlaylistData?.();
      if (d && p.getPlayerResponse?.() !== r) { if (!p.getPlaylistId?.()) { g.setPlaylistData?.(d); g.setPlayerPlaybackControlData?.({ playlistPanelRenderer: d }); } }
      else if (n < 60) setTimeout(lista, 150, n + 1);
    })(0);
  })();
})();
