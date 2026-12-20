/* Board Game Studio — runs computer players in a background worker (js/botworker.js). Falls back to thinking on the page
   when workers are not available (or the worker fails). */
(function (G) {
  'use strict';
  let w = null, failed = false, defSent = null, seq = 0;
  const wait = {};
  function worker(def) {
    if (failed || typeof Worker === 'undefined' || G.BGS_AUTOTEST) return null;
    try {
      if (!w) {
        w = new Worker('js/botworker.js');
        w.onmessage = e => { const m = e.data, f = wait[m.id]; delete wait[m.id]; if (f) f(m); };
        w.onerror = () => { failed = true; for (const id in wait) { const f = wait[id]; delete wait[id]; f({ err: 'worker failed' }); } };
      }
      if (defSent !== def) { w.postMessage({ t: 'def', def }); defSent = def; }
      return w;
    } catch (x) { failed = true; return null; }
  }
  G.BotPool = {
    // resolves with the computer player's answer (thinking in the background when possible)
    decide(def, st, p, level) {
      const W = worker(def);
      const local = () => G.BGS.Bots.decide(def, st, p, level);
      if (!W) return Promise.resolve(local());
      return new Promise(res => {
        const id = ++seq;
        const t = setTimeout(() => { if (wait[id]) { delete wait[id]; res(local()); } }, 20000);
        wait[id] = m => { clearTimeout(t); if (m.err) res(local()); else res(m.a); };
        try { W.postMessage({ t: 'decide', id, st, p, level }); }
        catch (x) { clearTimeout(t); delete wait[id]; res(local()); }
      });
    }
  };
})(window);
