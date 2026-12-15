/* Board Game Studio — generic computer players.
   Fair: a bot never looks at cards it could not see. Before each simulated game it re-deals every card
   it cannot see (determinization) and then plays the rest of the game out quickly (Monte Carlo).
   Levels: easy (mostly heuristics + noise), normal, hard (more simulations). */
(function (G) {
  'use strict';
  const BGS = G.BGS, E = BGS.Engine, X = G.BGSExpr;
  const now = () => (typeof performance !== 'undefined' ? performance.now() : Date.now());

  function choiceOp(def, st) { const P = st.pending; const ops = E.at(def, P.path.slice(0, P.path.lastIndexOf('.'))); return ops[+P.path.slice(P.path.lastIndexOf('.') + 1)]; }

  // candidate answers for a seat (index, or array of indexes for 'cards')
  function candidates(st, seat, R, limit) {
    const P = st.pending;
    const out = [];
    if (P.kind === 'cards') {
      const n = R.vals.length;
      const sizes = []; for (let k = R.min; k <= R.max; k++) sizes.push(k);
      const seen = new Set();
      const tries = Math.min(limit || 12, 40);
      for (let t = 0; t < tries * 4 && out.length < tries; t++) {
        const k = sizes[Math.floor(Math.random() * sizes.length)];
        const idx = []; const pool = [...Array(n).keys()];
        for (let j = 0; j < k; j++) idx.push(pool.splice(Math.floor(Math.random() * pool.length), 1)[0]);
        idx.sort((a, b) => a - b); const key = idx.join(',');
        if (!seen.has(key)) { seen.add(key); out.push(idx); }
      }
    } else { for (let i = 0; i < R.vals.length; i++) out.push(i); }
    if (R.optional) out.push(-1);
    return out;
  }

  // quick heuristic score from the definition: choose.bot = "expression using it" (higher is better)
  function heuristic(def, st, seat, ans, R) {
    const op = choiceOp(def, st);
    if (!op.bot) return 0;
    if (ans === -1) return op.botPass !== undefined ? X.num(E.api(def, st).eval(op.botPass, st.pending.c)) : 0;
    const A = E.api(def, st);
    try {
      let it;
      if (Array.isArray(ans)) it = ans.map(i => R.vals[i]);
      else if (st.pending.kind === 'action' || st.pending.kind === 'option') { const o = op.options[R.vals[ans]]; it = o ? (o.id !== undefined ? o.id : R.vals[ans]) : R.vals[ans]; }
      else it = R.vals[ans];
      return X.num(A.eval(op.bot, st.pending.c, { it }));
    } catch (e) { return 0; }
  }

  function quickPick(def, st, seat, noise) {
    const R = st.pending.per[seat];
    const C = candidates(st, seat, R, 8);
    const op = choiceOp(def, st);
    if (!op.bot) return C[Math.floor(Math.random() * C.length)];
    let best = C[0], bs = -Infinity;
    for (const a of C) { const s = heuristic(def, st, seat, a, R) + Math.random() * noise; if (s > bs) { bs = s; best = a; } }
    return best;
  }

  function determinize(def, st, seat) {
    const s = E.clone(st);
    const ids = E.hiddenFrom(def, s, seat);
    const types = ids.map(id => [s.cards[id].t, s.cards[id].v]);
    for (let i = types.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); const x = types[i]; types[i] = types[j]; types[j] = x; }
    ids.forEach((id, i) => { s.cards[id].t = types[i][0]; if (types[i][1]) s.cards[id].v = types[i][1]; else delete s.cards[id].v; });
    s.seed = (Math.random() * 2 ** 31) | 0;
    return s;
  }

  function evalFor(def, st, seat) {
    const B = def.bot || {};
    if (!B.eval) return null;
    try {
      const A = E.api(def, st);
      if (!st.ctxs[0]) st.ctxs[0] = { p: null, v: {} };
      st.ctxs[0].v = { me: seat };
      return X.num(A.eval(B.eval, 0));
    } catch (e) { return null; }
  }
  function score(def, st, seat, base) {
    if (st.over) return st.winners.includes(seat) ? 1 : (st.winners.length === 0 ? 0.3 : 0);
    const v = evalFor(def, st, seat);
    if (v == null) return 0.5;
    const d = (def.bot && def.bot.delta) ? v - (base || 0) : v;
    return Math.max(0, Math.min(1, d));
  }

  function playout(def, st, seat, maxOps, base) {
    const startRound = st.round, startOps = st.ops;
    const horizon = (def.bot && def.bot.horizon) || 'game';
    let guard = 0;
    while (!st.over && !st.err && st.pending && guard++ < 4000) {
      if (st.ops - startOps > maxOps) break;
      if (horizon === 'round' && st.round !== startRound) break;
      const P = st.pending; const p = P.who.find(q => !P.ans[q]);
      E.answer(def, st, p, quickPick(def, st, p, 2));
    }
    if (st.err) return 0.5;
    return score(def, st, seat, base);
  }

  function decide(def, st, seat, level) {
    const P = st.pending; const R = P && P.per[seat];
    if (!R || P.ans[seat]) return null;
    level = level || 'normal';
    const C = candidates(st, seat, R, level === 'hard' ? 16 : 10);
    if (C.length === 1) return C[0];
    if (level === 'easy') return Math.random() < 0.35 ? C[Math.floor(Math.random() * C.length)] : quickPick(def, st, seat, 3);
    const budget = (def.bot && def.bot.think ? def.bot.think : 1) * (level === 'hard' ? 450 : 160);
    const maxOps = (def.bot && def.bot.maxOps) || 6000;
    const tot = C.map(() => 0), cnt = C.map(() => 0);
    const t0 = now(); let it = 0;
    // seed with heuristic order so a short budget still prefers good moves
    const h = C.map(a => heuristic(def, st, seat, a, R));
    const base = evalFor(def, st, seat);
    while (now() - t0 < budget && it < 4000) {
      const k = it % C.length; it++;
      const s = determinize(def, st, seat);
      const err = E.answer(def, s, seat, C[k]);
      if (err) { tot[k] -= 1; cnt[k]++; continue; }
      tot[k] += playout(def, s, seat, maxOps, base); cnt[k]++;
    }
    let best = 0, bs = -Infinity;
    for (let k = 0; k < C.length; k++) {
      const m = cnt[k] ? tot[k] / cnt[k] : 0;
      const sc = m + h[k] * 0.001 + Math.random() * 1e-6;
      if (sc > bs) { bs = sc; best = k; }
    }
    return C[best];
  }

  BGS.Bots = { decide, quickPick };
})(typeof window !== 'undefined' ? window : globalThis);
