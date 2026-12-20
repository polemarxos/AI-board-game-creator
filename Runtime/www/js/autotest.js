/* Board Game Studio — automatic playtest. Open index.html?autotest=200 to let computer players play N games
   for every player count, check that cards are never lost or duplicated and that hidden cards never leak,
   then post a report to the Studio (/api/report). */
(function (G) {
  'use strict';
  const q = new URLSearchParams(location.search);
  const N = +q.get('autotest');
  if (!N) return;
  G.BGS_AUTOTEST = true;
  window.addEventListener('load', async () => {
    document.body.innerHTML = '<pre id="at" style="padding:12px;white-space:pre-wrap;font:14px monospace;color:#eee"></pre>';
    const out = document.getElementById('at');
    const say = s => { out.textContent += s + '\n'; };
    let def;
    try { def = await (await fetch('game/game.json', { cache: 'no-store' })).json(); }
    catch (e) { say('game.json could not be read: ' + e.message); post({ ok: false, error: 'game.json: ' + e.message }); return; }
    if (def.script) await new Promise(r => { const s = document.createElement('script'); s.src = 'game/' + def.script; s.onload = r; s.onerror = r; document.head.appendChild(s); });
    const E = G.BGS.Engine, B = G.BGS.Bots;
    const level = q.get('level') || 'easy';
    // smart=normal|hard: in every game one seat (a different one each game) is a thinking player, the others play easy —
    // shows whether skill matters (a game of pure luck gives the thinking player no edge)
    const smart = q.get('smart') || '';
    const report = { ok: true, game: def.id, games: 0, errors: [], perCount: {}, level, smart };
    say('Automatic test of ' + (def.title && (def.title.en || def.title)) + ' — ' + N + ' games per player count, bots: ' + level);
    for (let np = def.players.min; np <= def.players.max; np++) {
      const R = report.perCount[np] = { games: 0, finished: 0, wins: Array(np).fill(0), draws: 0, turns: 0, choices: 0, maxTurns: 0, ms: 0, smartGames: 0, smartWins: 0 };
      const t0 = performance.now();
      for (let g = 0; g < N; g++) {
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
            R.choices++;
            const n = Object.values(st.zones).reduce((s, z) => s + z.length, 0);
            if (n !== total) throw new Error('cards were lost or duplicated (' + n + ' in zones, ' + total + ' exist)');
          }
          R.games++; report.games++;
          if (st.err) { report.errors.push({ players: np, game: g, error: st.err, at: st.errAt || '' }); }
          else if (!st.over) report.errors.push({ players: np, game: g, error: 'the game did not end after 30000 choices' });
          else { if (smart) { R.smartGames++; if (st.winners.includes(g % np)) R.smartWins++; } R.finished++; if (!st.winners.length) R.draws++; st.winners.forEach(w => R.wins[w]++); R.turns += st.turnNo; R.maxTurns = Math.max(R.maxTurns, st.turnNo); R.plays = R.plays || {}; for (const t in (st.stats || {})) R.plays[t] = (R.plays[t] || 0) + st.stats[t]; }
        } catch (e) { R.games++; report.games++; report.errors.push({ players: np, game: g, error: e.message, at: st && st.lastPath || '' }); }
        if (report.errors.length > 30) break;
        if (g % 10 === 9) await new Promise(r => setTimeout(r, 0));
      }
      R.ms = Math.round(performance.now() - t0);
      R.avgTurns = R.finished ? +(R.turns / R.finished).toFixed(1) : 0;
      say(np + ' players: ' + R.finished + '/' + R.games + ' finished, average ' + R.avgTurns + ' turns, wins by seat ' + R.wins.join('/') + (R.draws ? ', no winner ' + R.draws : '') + ' (' + R.ms + ' ms)');
      if (report.errors.length > 30) break;
    }
    const uniq = {}; report.errors.forEach(e => { const k = e.error + ' @ ' + e.at; uniq[k] = (uniq[k] || 0) + 1; });
    report.errorSummary = Object.entries(uniq).map(([k, n]) => n + '× ' + k);
    report.ok = report.errors.length === 0;
    say(report.ok ? '\nNo problems found.' : '\nProblems:\n' + report.errorSummary.join('\n'));
    post(report);
    function post(r) { fetch('/api/report', { method: 'POST', body: JSON.stringify(r) }).catch(() => { }); }
  });
})(window);
