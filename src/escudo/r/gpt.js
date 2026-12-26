// Google Publisher Tag de pega: acepta huecos de anuncio y nunca los llena.
(() => {
  const nada = () => { }, vacia = () => [], nulo = () => null, este = function () { return this; };
  const cadena = (o, l) => { for (const m of l) o[m] = este; return o; };
  const servicio = n => Object.assign(cadena({}, ['clearCategoryExclusions', 'clearTagForChildDirectedTreatment', 'clearTargeting', 'setCategoryExclusion', 'setCookieOptions', 'setForceSafeFrame', 'setLocation', 'setPrivacySettings', 'setPublisherProvidedId', 'setRequestNonPersonalizedAds', 'setSafeFrameConfig', 'setTagForChildDirectedTreatment', 'setTargeting', 'setVideoContent', 'set', 'addEventListener', 'setConfig']),
    { getName: () => n, getSlots: vacia, get: nulo, getAttributeKeys: vacia, getTargeting: vacia, getTargetingKeys: vacia, getSlotIdMap: () => ({}), isInitialLoadDisabled: () => false, collapseEmptyDivs: nada, disableInitialLoad: nada, display: nada, enableAsyncRendering: nada, enableLazyLoad: nada, enableSingleRequest: nada, enableVideoAds: nada, refresh: nada, updateCorrelator: nada, clear: nada, clearSlot: nada, removeEventListener: nada, setCentering: nada, notifyUnfilledSlots: nada, setRefreshUnfilledSlots: nada });
  const pub = servicio('publisher_ads'), acomp = servicio('companion_ads'), cont = servicio('content');
  const hueco = (ruta, tam, id) => Object.assign(cadena({}, ['addService', 'clearCategoryExclusions', 'clearTargeting', 'defineSizeMapping', 'set', 'setCategoryExclusion', 'setClickUrl', 'setCollapseEmptyDiv', 'setConfig', 'setForceSafeFrame', 'setSafeFrameConfig', 'setTargeting', 'updateTargetingFromMap']),
    { get: nulo, getAdUnitPath: () => ruta, getAttributeKeys: vacia, getCategoryExclusions: vacia, getDomId: () => id || '', getSlotElementId: () => id || '', getTargeting: vacia, getTargetingKeys: vacia, getResponseInformation: nulo, getHtml: () => '', getSizes: vacia, getSlotId: () => ({ getId: () => ruta, getDomId: () => id || '', getName: () => ruta, getAdUnitPath: () => ruta }) });
  const g = window.googletag || {}, cola = g.cmd || [];
  Object.assign(g, { apiReady: true, pubadsReady: true, cmd: [], pubads: () => pub, companionAds: () => acomp, content: () => cont, defineSlot: hueco, defineUnit: hueco, defineOutOfPageSlot: (r, i) => hueco(r, [], i), destroySlots: () => true, disablePublisherConsole: nada, display: nada, enableServices: nada, getVersion: () => '', setAdIframeTitle: nada, setConfig: nada, openConsole: nada, secureSignalProviders: { push: nada },
    sizeMapping: () => ({ addSize() { return this; }, build: nulo }), enums: { OutOfPageFormat: {}, RewardedPayload: {}, TrafficSource: {} } });
  g.cmd.push = (...l) => { for (const f of l) try { f(); } catch { } return 1; };
  window.googletag = g;
  g.cmd.push(...cola);
})();
