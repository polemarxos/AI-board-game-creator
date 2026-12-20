/* Board Game Studio — computer players think here, in the background, so the screen never freezes while they decide.
   The page sends the game rules once, then a copy of the game state for every decision. */
importScripts('expr.js', 'engine.js', 'bots.js');
let def = null;
onmessage = e => {
  const m = e.data;
  if (m.t === 'def') {
    def = m.def;
    if (def && def.script) { try { importScripts('../game/' + def.script); } catch (x) { } }
    return;
  }
  if (m.t === 'decide') {
    let a = null, err = null;
    try { a = self.BGS.Bots.decide(def, m.st, m.p, m.level); } catch (x) { err = String((x && x.message) || x); }
    postMessage({ t: 'answer', id: m.id, a, err });
  }
};
