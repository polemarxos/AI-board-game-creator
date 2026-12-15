// node tests/simall.js [folder or files...] [--games N] [--normal N] [--quiet]
// Plays every game file with computer players for every player count; reports errors, games that never end and odd results.
const fs = require('fs'), path = require('path');
const R = path.join(__dirname, '../Runtime/www/js/');
for (const f of ['expr.js', 'engine.js', 'bots.js']) eval(fs.readFileSync(R + f, 'utf8'));
const { Engine: E, Bots: B } = globalThis.BGS;

const args = process.argv.slice(2);
const opt = (k, d) => { const i = args.indexOf(k); if (i < 0) return d; const v = args[i + 1]; args.splice(i, 2); return v; };
const games = +opt('--games', 10), normal = +opt('--normal', 0), quiet = args.includes('--quiet');
const files = [];
for (const a of args.filter(a => !a.startsWith('--'))) {
  if (fs.statSync(a).isDirectory()) for (const f of fs.readdirSync(a).sort()) { if (f.endsWith('.json')) files.push(path.join(a, f)); }
  else files.push(a);
}

function play(def, np, seed, levels) {
  const st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + i })), seed);
  E.step(def, st);
  let guard = 0, decisions = 0;
  while (!st.over && !st.err && guard++ < 30000) {
    const P = st.pending; if (!P) { st.err = 'stuck without pending'; break; }
    const p = P.who.find(q => !P.ans[q]);
    const v = E.view(def, st, p); JSON.stringify(v);
    v.players.forEach((pl, i) => { if (i !== p) for (const z in pl.zones) { const Z = E.info(def).zones[z]; if ((Z.show || 'owner') === 'owner' && pl.zones[z].cards) throw new Error('LEAK'); } });
    const a = B.decide(def, st, p, levels[p]);
    const e = E.answer(def, st, p, a); if (e) { st.err = 'bot answer rejected: ' + e; break; }
    decisions++;
  }
  if (!st.over && !st.err) st.err = 'did not end after ' + guard + ' decisions';
  return { st, decisions };
}

let totalErr = 0, totalGames = 0;
const summary = {};
for (const f of files) {
  const def = JSON.parse(fs.readFileSync(f, 'utf8'));
  const kind = path.basename(f).replace(/(-\d+)?\.json$/, '');
  const S = summary[kind] = summary[kind] || { files: 0, games: 0, errors: 0, turns: 0, maxTurns: 0 };
  S.files++;
  const t0 = Date.now();
  let fileErr = 0;
  for (let np = def.players.min; np <= def.players.max; np++) {
    const runs = [['easy', games]];
    if (normal > 0 && np === Math.min(def.players.max, Math.max(def.players.min, 3))) runs.push(['normal', normal]);
    for (const [lvl, n] of runs) {
      const wins = Array(np).fill(0); let turns = 0, errs = 0, noWin = 0;
      for (let g = 0; g < n; g++) {
        let r;
        try { r = play(def, np, g * 7919 + np * 31 + 1, Array(np).fill(lvl)); }
        catch (e) { r = { st: { err: 'exception: ' + e.message } }; }
        const st = r.st;
        totalGames++; S.games++;
        if (st.err) { errs++; if (errs < 3) console.log('  ERR', path.basename(f), 'np', np, lvl, 'game', g, String(st.err).slice(0, 300), st.errAt || st.lastPath || ''); continue; }
        if (!st.winners.length) noWin++;
        st.winners.forEach(w => wins[w]++); turns += st.turnNo; S.turns += st.turnNo; S.maxTurns = Math.max(S.maxTurns, st.turnNo);
      }
      fileErr += errs; S.errors += errs; totalErr += errs;
      const ok = n - errs;
      const top = Math.max(...wins);
      const together = wins.every(w => w === top); // co-operative games: everybody wins or loses together
      const flag = ok >= 8 && np > 1 && top === ok && !together ? ' ONE-SEAT-WINS-ALL' : '';
      if (!quiet || errs || flag) console.log(path.basename(f), 'np', np, lvl, 'games', n, 'errors', errs, 'wins', wins.join('/'), 'no-winner', noWin, 'avg turns', ok ? (turns / ok).toFixed(1) : '-', flag);
    }
  }
  if (!quiet) console.log('   ', path.basename(f), 'done in', Date.now() - t0, 'ms', fileErr ? 'ERRORS ' + fileErr : '');
}
console.log('SUMMARY');
for (const k in summary) { const S = summary[k]; console.log(k.padEnd(10), 'files', S.files, 'games', S.games, 'errors', S.errors, 'avg turns', (S.turns / Math.max(1, S.games - S.errors)).toFixed(1), 'max turns', S.maxTurns); }
console.log('TOTAL games', totalGames, 'errors', totalErr);
process.exitCode = totalErr ? 1 : 0;
