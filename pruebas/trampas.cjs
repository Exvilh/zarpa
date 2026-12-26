// node pruebas/trampas.cjs : comprueba las trampas del escudo sin abrir el navegador
const fs = require('fs'), vm = require('vm'), path = require('path');
const src = fs.readFileSync(path.join(__dirname, '../src/escudo/trampas.js'), 'utf8');
let bien = 0, mal = 0;
function corre(trampas, codigo, mas = {}) {
  const c = { location: { hostname: 'x.com', pathname: '/', search: '' }, console, URL, Response, Request, Headers, performance, addEventListener() { }, setTimeout, setInterval, MutationObserver: class { observe() { } },
    document: { readyState: 'complete', currentScript: null, baseURI: 'https://x.com/', addEventListener() { }, querySelectorAll: () => [], cookie: '' }, EventTarget: class { addEventListener() { this.n = (this.n || 0) + 1; } }, CSS: { escape: x => x }, ...mas };
  c.window = c.self = c; vm.createContext(c);
  const txt = trampas.map(t => 't' + t.join('\x02')).join('\x01') + '\n';
  vm.runInContext(src.replace("/*INDICE*/''", JSON.stringify('\nx.com:0\n')).replace("/*ENTRADAS*/''", JSON.stringify(txt)), c);
  return vm.runInContext(codigo, c);
}
const J = JSON.stringify, es = async (n, a, b) => { a = await a; J(a) === J(b) ? bien++ : (mal++, console.log('MAL', n, J(a), '≠', J(b))); };
const edita = (ruta, o) => corre([['json-edit', ruta]], `JSON.parse(${J(J(o))})`);
(async () => {
  await es('tres sobre el mismo objeto', corre([['set', 'r.a', 'undefined'], ['set', 'r.b', 'undefined'], ['set', 'r.c.d', 'true']], 'r={a:1,b:2,c:{d:0,e:5},z:3};[typeof r.a,typeof r.b,r.c.d,r.c.e,r.z]'), ['undefined', 'undefined', true, 5, 3]);
  await es('objeto reasignado', corre([['set', 'r.a', 'undefined'], ['set', 'r.b', 'undefined']], 'r={a:1};r={a:1,b:2,k:7};[typeof r.a,typeof r.b,r.k]'), ['undefined', 'undefined', 7]);
  await es('variable suelta', corre([['set', 'canRunAds', 'true']], 'canRunAds=false;canRunAds'), true);
  await es('aopr', corre([['aopr', 'ads.go']], 'ads={go:1};var x=0;try{ads.go}catch(e){x=1};x'), 1);
  await es('aopw', corre([['aopw', 'mal']], 'var x=0;try{mal=1}catch(e){x=1};x'), 1);
  await es('json-prune', corre([['json-prune', 'a.[].ads b', '']], 'JSON.parse(\'{"a":[{"ads":1,"v":2},{"v":3}],"b":1,"c":4}\')'), { a: [{ v: 2 }, { v: 3 }], c: 4 });
  await es('json-prune con condición', corre([['json-prune', 'ads', 'falta']], 'JSON.parse(\'{"ads":1}\')'), { ads: 1 });
  await es('json-prune [-]', corre([['json-prune', 'l.[-].ad']], 'JSON.parse(\'{"l":[{"ad":1},{"v":1},{"ad":2}]}\')'), { l: [{ v: 1 }] });
  await es('aeld', corre([['aeld', 'click', 'pop']], 'var e=new EventTarget;e.addEventListener("click",function(){pop()});e.addEventListener("click",function(){bien()});e.n'), 1);
  await es('noeval-if', corre([['noeval-if', 'ads']], '[eval("1+1"),typeof eval("ads=1")]'), [2, 'undefined']);
  // rutas JSON
  await es('borra por filtro', edita('..node[?.tipo=="ad"]', { e: [{ node: { tipo: 'ad' } }, { node: { tipo: 'x' } }] }), { e: [{}, { node: { tipo: 'x' } }] });
  await es('borra en lista', edita('.c.*[?.k=="ad"]', { c: [{ k: 'ad' }, { k: 'b' }, { k: 'ad' }] }), { c: [{ k: 'b' }] });
  await es('filtro con comodín', edita('..node[?.*.t=="S"]', { node: { q: { t: 'S' } }, z: 1 }), { z: 1 });
  await es('hoja en profundidad', edita('..a.b.*[?.s]', { x: { a: { b: [{ s: 1 }, { n: 1 }] } } }), { x: { a: { b: [{ n: 1 }] } } });
  await es('negado no toca', edita('[?!.a].b', { a: 1, b: 2 }), { a: 1, b: 2 });
  await es('negado sí', edita('[?!.z].b', { a: 1, b: 2 }), { a: 1 });
  const E = (r, o) => corre([['trusted-edit-inbound-object', 'JSON.stringify', '0', r]], `var o=${J(o)};[JSON.parse(JSON.stringify(o)),o]`);
  const ped = { at: 1, context: { client: { userAgent: 'M; channel', clientName: 'WEB' } }, p: { ref: 'https://a/' } };
  await es('añade y no altera el original', E('[?.at][?.context.client.userAgent*="channel"].context.client[?.clientName=="WEB"]+={"clientScreen":"CHANNEL"}', ped), [{ ...ped, context: { client: { ...ped.context.client, clientScreen: 'CHANNEL' } } }, ped]);
  await es('añade en la raíz', E('[?.at]+={"params":"x"}', { at: 1 }), [{ at: 1, params: 'x' }, { at: 1 }]);
  await es('sustituye con expresión', E('[?.context.client.userAgent=/channel|oaeb/].p.ref=repl({"regex":"(?:#reloadxhr)?$","replacement":"#reloadxhr"})', ped), [{ ...ped, p: { ref: 'https://a/#reloadxhr' } }, ped]);
  await es('sin coincidencia', E('[?.at][?.context.client.userAgent*="oaeb"]+={"params":"x"}', ped), [ped, ped]);
  await es('outbound-text', corre([['trusted-replace-outbound-text', 'JSON.stringify', '"a":1', '"a":2', 'condition', 'b']], '[JSON.stringify({a:1,b:1}),JSON.stringify({a:1})]'), ['{"a":2,"b":1}', '{"a":1}']);
  // peticiones
  let leidas = 0, cuerpo = '';
  const fetch = async (u, o) => { cuerpo = o?.body ?? ''; const r = new Response('{"adSlots":[1],"ads":2,"v":3}'); const c = r.clone.bind(r); r.clone = () => { leidas++; return c(); }; return r; };
  await es('varias reglas, una lectura', (async () => [await corre([['json-prune-fetch-response', 'adSlots', '', 'propsToMatch', '/player/'], ['json-prune-fetch-response', 'ads', '', 'propsToMatch', '/player/'], ['trusted-rpfr', '"v":3', '"v":4', 'player']], 'fetch("https://x.com/player?").then(r=>r.json())', { fetch }), leidas])(), [{ v: 4 }, 1]);
  await es('otra dirección no se toca', corre([['json-prune-fetch-response', 'ads', '', 'propsToMatch', '/player/']], 'fetch("https://x.com/otra").then(r=>r.json())', { fetch }), { adSlots: [1], ads: 2, v: 3 });
  await es('cambia la petición', (async () => { await corre([['trusted-json-edit-fetch-request', '.c+={"s":"AD"}', '/get/']], 'fetch("https://x.com/get",{method:"POST",body:\'{"c":{"a":1}}\'})', { fetch }); return cuerpo; })(), '{"c":{"a":1,"s":"AD"}}');
  await es('no-fetch-if', corre([['no-fetch-if', 'ads.js']], 'fetch("https://x.com/ads.js").then(r=>r.text())', { fetch }), '');
  console.log(mal ? `${mal} fallos de ${bien + mal}` : `trampas: ${bien} comprobaciones bien`);
  process.exit(mal ? 1 : 0);
})();
