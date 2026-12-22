/* Board Game Studio — one automatic-test worker: plays the games it is given and sends back each result. */
importScripts('expr.js', 'engine.js', 'bots.js', 'testcore.js');
let def = null, opts = null;
onmessage = e => {
  const m = e.data;
  if (m.t === 'def') {
    def = m.def; opts = m.opts || null;
    if (def && def.script) { try { importScripts('../game/' + def.script); } catch (x) { } }
    postMessage({ t: 'ready' });
    return;
  }
  if (m.t === 'play') {
    const o = opts && opts.explore && m.g % 3 === 2 ? Object.assign({}, opts, { seen: (self.__seen = self.__seen || { plays: {}, opts: {} }) }) : opts;
    const r = self.BGS.TestCore.playOne(def, m.np, m.g, m.level, m.smart, o);
    postMessage({ t: 'result', job: m.job, r });
  }
};
