/* Board Game Studio — plays one automatic test game. Used on the page (autotest.js) and in the test workers
   (testworker.js), which play several games at the same time on all processor cores. */
(function (G) {
  'use strict';
  // returns { ok, over, err, at, winners, turnNo, choices, stats, smartSeat }
  function playOne(def, np, g, level, smart) {
    const E = G.BGS.Engine, B = G.BGS.Bots;
    const r = { players: np, game: g, choices: 0 };
    let st;
    try {
      st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + (i + 1) })), g * 7919 + np);
      E.step(def, st);
      const total = Object.keys(st.cards).length;
      let guard = 0;
      while (!st.over && !st.err && guard++ < 30000) {
        const P = st.pending; if (!P) { st.err = 'the game stopped without asking anyone anything (no choice and not over)'; break; }
        const p = P.who.find(x => !P.ans[x]);
        const v = E.view(def, st, p);
        for (let i = 0; i < np; i++) if (i !== p) for (const z in v.players[i].zones) { const Z = E.info(def).zones[z]; if ((Z.show || 'owner') === 'owner' && v.players[i].zones[z].cards) throw new Error('hidden cards of zone ' + z + ' are visible to other players'); }
        const a = B.decide(def, st, p, smart && p === g % np ? smart : level);
        const err = E.answer(def, st, p, a);
        if (err) { st.err = 'a computer answer was refused: ' + err; break; }
        r.choices++;
        const n = Object.values(st.zones).reduce((s, z) => s + z.length, 0);
        if (n !== total) throw new Error('cards were lost or duplicated (' + n + ' in zones, ' + total + ' exist)');
      }
      if (st.err) { r.err = st.err; r.at = st.errAt || ''; }
      else if (!st.over) r.err = 'the game did not end after 30000 choices';
      else { r.over = true; r.winners = st.winners.slice(); r.turnNo = st.turnNo; r.stats = st.stats || {}; r.smartSeat = smart ? g % np : -1; }
    } catch (e) { r.err = e.message; r.at = st && st.lastPath || ''; }
    return r;
  }
  // adds one game's result to the per-player-count numbers and the error list (same report as before)
  function addResult(report, R, r, smart) {
    R.games++; report.games++; R.choices += r.choices || 0;
    if (r.err) { report.errors.push({ players: r.players, game: r.game, error: r.err, at: r.at || '' }); return; }
    if (smart) { R.smartGames++; if (r.winners.includes(r.smartSeat)) R.smartWins++; }
    R.finished++; if (!r.winners.length) R.draws++; r.winners.forEach(w => R.wins[w]++);
    R.turns += r.turnNo; R.maxTurns = Math.max(R.maxTurns, r.turnNo);
    R.plays = R.plays || {}; for (const t in r.stats) R.plays[t] = (R.plays[t] || 0) + r.stats[t];
  }
  G.BGS = G.BGS || {};
  G.BGS.TestCore = { playOne, addResult };
})(typeof window !== 'undefined' ? window : self);
