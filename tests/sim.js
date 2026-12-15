// node sim.js <game.json> [games] [players] [level] [per-seat levels: easy,hard,...]
const fs = require('fs'), path = require('path');
const R = path.join(__dirname, '../Runtime/www/js/');
for (const f of ['expr.js', 'engine.js', 'bots.js']) eval(fs.readFileSync(R + f, 'utf8'));
const { Engine: E, Bots: B } = globalThis.BGS;
const def = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const games = +(process.argv[3] || 50), np = +(process.argv[4] || 3), level = process.argv[5] || 'easy';
const levels = (process.argv[6] || '').split(',').filter(Boolean);
let wins = Array(np).fill(0), errs = 0, turns = 0; const t0 = Date.now();
for (let g = 0; g < games; g++) {
  const st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + i })), g * 7919 + 1);
  E.step(def, st);
  let guard = 0;
  while (!st.over && !st.err && guard++ < 20000) {
    const P = st.pending; if (!P) { st.err = 'stuck without pending'; break; }
    const p = P.who.find(q => !P.ans[q]);
    const v = E.view(def, st, p); JSON.stringify(v);
    // hidden information must not leak: other players' owner-only zones carry no cards
    v.players.forEach((pl, i) => { if (i !== p) for (const z in pl.zones) { const Z = E.info(def).zones[z]; if ((Z.show || 'owner') === 'owner' && pl.zones[z].cards) throw new Error('LEAK'); } });
    const a = B.decide(def, st, p, levels[p] || level);
    const e = E.answer(def, st, p, a); if (e) { st.err = 'bot answer rejected: ' + e; break; }
    JSON.parse(JSON.stringify(st));
  }
  if (st.err) { errs++; if (errs < 4) console.log('ERR game', g, st.err, st.errAt || ''); continue; }
  if (!st.over) { errs++; console.log('not over', g); continue; }
  st.winners.forEach(w => wins[w]++); turns += st.turnNo;
  const n = Object.values(st.zones).reduce((s, z) => s + z.length, 0);
  if (n !== Object.keys(st.cards).length) { console.log('CARD LEAK', n); errs++; }
}
console.log(path.basename(process.argv[2]), 'games', games, 'players', np, 'wins', wins.join('/'), 'errors', errs, 'avg turns', (turns / games).toFixed(1), 'ms', Date.now() - t0);
