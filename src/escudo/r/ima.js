// SDK de anuncios de vídeo de pega: avisa de que no hay anuncios para que el reproductor siga con el vídeo.
(() => {
  if (window.google?.ima?.VERSION) return;
  const nada = () => { };
  class Oye { #o = new Map(); addEventListener(t, f, _, c) { for (const x of [t].flat()) { if (!this.#o.has(x)) this.#o.set(x, new Set()); this.#o.get(x).add(c ? f.bind(c) : f); } } removeEventListener(t, f) { for (const x of [t].flat()) this.#o.get(x)?.delete(f); } _da(e) { for (const f of this.#o.get(e.type) || []) try { f(e); } catch (x) { console.error(x); } } }
  const flojo = b => new Proxy(b, { get: (o, k) => k in o || typeof k === 'symbol' ? o[k] : nada });
  const AdError = class { constructor(t) { this.t = t; } getErrorCode() { return 1009; } getInnerError() { return null; } getMessage() { return 'No ads'; } getType() { return this.t; } getVastErrorCode() { return 1009; } toString() { return 'AdError 1009: No ads'; } };
  Object.assign(AdError, { ErrorCode: { VAST_EMPTY_RESPONSE: 1009, UNKNOWN_ERROR: 900 }, Type: { AD_LOAD: 'adLoadError', AD_PLAY: 'adPlayError' } });
  const Fallo = class { type = 'adError'; constructor(c) { this.c = c; } getError() { return new AdError('adLoadError'); } getUserRequestContext() { return this.c ?? {}; } };
  Fallo.Type = { AD_ERROR: 'adError' };
  const AdEvent = class { constructor(t) { this.type = t; } getAd() { return flojo({}); } getAdData() { return {}; } };
  AdEvent.Type = Object.fromEntries(Object.entries({ AD_BREAK_READY: 'adBreakReady', AD_BUFFERING: 'adBuffering', AD_CAN_PLAY: 'adCanPlay', AD_METADATA: 'adMetadata', AD_PROGRESS: 'adProgress', ALL_ADS_COMPLETED: 'allAdsCompleted', CLICK: 'click', COMPLETE: 'complete', CONTENT_PAUSE_REQUESTED: 'contentPauseRequested', CONTENT_RESUME_REQUESTED: 'contentResumeRequested', DURATION_CHANGE: 'durationChange', FIRST_QUARTILE: 'firstQuartile', IMPRESSION: 'impression', INTERACTION: 'interaction', LINEAR_CHANGED: 'linearChanged', LOADED: 'loaded', LOG: 'log', MIDPOINT: 'midpoint', PAUSED: 'pause', RESUMED: 'resume', SKIPPABLE_STATE_CHANGED: 'skippableStateChanged', SKIPPED: 'skip', STARTED: 'start', THIRD_QUARTILE: 'thirdQuartile', USER_CLOSE: 'userClose', VIDEO_CLICKED: 'videoClicked', VIDEO_ICON_CLICKED: 'videoIconClicked', VIEWABLE_IMPRESSION: 'viewable_impression', VOLUME_CHANGED: 'volumeChange', VOLUME_MUTED: 'mute' }));
  class AdsLoader extends Oye {
    #s = flojo({ getAutoPlayAdBreaks: () => true, getLocale: () => 'es', getVpaidMode: () => 0, isCookiesEnabled: () => false });
    getSettings() { return this.#s; } getVersion() { return '3.700.0'; } contentComplete() { } destroy() { }
    requestAds(r, c) { setTimeout(() => this._da(new Fallo(c)), 1); }
  }
  class Datos { constructor(d) { this.url = d?.url ?? ''; } setProperty() { } trackingClicked() { } trackingMounted() { } setAdWillAutoPlay() { } setAdWillPlayMuted() { } setContinuousPlayback() { } }
  const ajustes = flojo({ AutoStart: {}, CompanionBackfillMode: { ALWAYS: 'always', ON_MASTER_AD: 'on_master_ad' }, VpaidMode: { DISABLED: 0, ENABLED: 1, INSECURE: 2 }, getLocale: () => 'es', getVpaidMode: () => 0 });
  const T = class { static Type = { ADS_MANAGER_LOADED: 'adsManagerLoaded' }; };
  const V = { DEFAULT: 'default', FULLSCREEN: 'fullscreen', NORMAL: 'normal' };
  window.google = window.google || {};
  google.ima = { VERSION: '3.700.0', AdDisplayContainer: class { initialize() { } destroy() { } }, AdError, AdErrorEvent: Fallo, AdEvent, AdsLoader, AdsManagerLoadedEvent: T, AdsRequest: Datos, AdsRenderingSettings: class { }, ImaSdkSettings: class { constructor() { return flojo({}); } }, settings: ajustes, ViewMode: V, UiElements: { AD_ATTRIBUTION: 'adAttribution', COUNTDOWN: 'countdown' }, CompanionAdSelectionSettings: class { }, AdCuePoints: class { getCuePoints() { return []; } }, OmidAccessMode: { DOMAIN: 'domain', FULL: 'full', LIMITED: 'limited' }, OmidVerificationVendor: {}, StreamAdsManager: Oye, dai: undefined };
  Object.assign(google.ima.ImaSdkSettings, { CompanionBackfillMode: ajustes.CompanionBackfillMode, VpaidMode: ajustes.VpaidMode });
})();
