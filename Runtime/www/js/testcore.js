/* Board Game Studio — plays one automatic test game. Used on the page (autotest.js) and in the test workers
   (testworker.js), which play several games at the same time on all processor cores.
   Besides "did it end", a game can also: check rule tests written from the rulebook (opts.tests), count which parts
   of the rules ever ran (opts.cov), keep its log as text (opts.keepLog), and on a failure it reports the last log
   lines and the choice that was open — what the AI needs to see to fix the rules. */
(function (G) {
  'use strict';
  const TAIL = 18;

  // an op of the rules by its path ("turn.2.then.0"), or null
  function opAt(def, path) {
    if (!path) return null;
    const segs = String(path).split('.'); const last = segs.pop();
    const list = G.BGS.Engine.at(def, segs.join('.'));
    return Array.isArray(list) ? list[+last] || null : null;
  }

  // the open choice in words: who, what kind, how many options, the prompt, where in the rules
  function pendingText(def, st) {
    const P = st.pending; if (!P) return 'no open choice';
    const E = G.BGS.Engine;
    const op = opAt(def, P.path) || {};
    let prompt = '';
    try { if (op.prompt) prompt = E.logText(def, st, { x: op.prompt, a: fillArgs(def, st, op.prompt, P.c) }); } catch (e) { prompt = ''; }
    const who = P.who.map(p => st.players[p].name + ' (' + ((P.per[p] && P.per[p].vals.length) || 0) + ' option(s))').join(', ');
    return (P.multi ? 'everyone at once: ' : '') + 'choose ' + (P.kind || op.kind || '?') + ' as "' + P.as + '" by ' + who + (prompt ? ' — "' + prompt + '"' : '') + ' @ ' + P.path;
  }
  function fillArgs(def, st, text, c) {
    try { const A = G.BGS.Engine.api(def, st); const sample = typeof text === 'string' ? text : (text.en || ''); const a = {};
      sample.replace(/\{([^{}]+)\}/g, (m, inner) => { const mm = /^(pc|p|c|s|n):(.*)$/.exec(inner); try { a[inner] = { k: mm ? mm[1] : 'v', v: A.eval(mm ? mm[2] : inner, c) }; } catch (e) { } return m; });
      return a; } catch (e) { return {}; }
  }

  // keeps st.__lines (the whole log as text) up to date
  function syncLines(def, st) {
    const E = G.BGS.Engine;
    if (!st.__lines) { st.__lines = []; st.__seq = 0; }
    for (const e of st.log) if (e.s > st.__seq) { st.__lines.push('[turn ' + (e.t != null ? e.t : st.turnNo) + '] ' + E.logText(def, st, e)); st.__seq = e.s; }
    if (st.__lines.length > 6000) st.__lines.splice(0, st.__lines.length - 6000);
  }

  // which player counts a test is for: "players": 5, [5, 6], "5-8" or missing (all)
  function testFor(t, np) {
    const p = t.players;
    if (p == null || p === '' || p === 'all') return true;
    if (typeof p === 'number') return p === np;
    if (Array.isArray(p)) return p.map(Number).includes(np);
    const m = /^(\d+)\s*[-–]\s*(\d+)$/.exec(String(p)); if (m) return np >= +m[1] && np <= +m[2];
    const m2 = /^(\d+)\+$/.exec(String(p)); if (m2) return np >= +m2[1];
    return String(p).split(/[ ,]+/).map(Number).includes(np);
  }

  // returns { ok, over, err, at, winners, turnNo, choices, stats, smartSeat, tail, pending, tests, cov, lines }
  function playOne(def, np, g, level, smart, opts) {
    opts = opts || {};
    const E = G.BGS.Engine, B = G.BGS.Bots, X = G.BGSExpr;
    const r = { players: np, game: g, choices: 0 };
    const tests = (opts.tests || []).filter(t => t && t.id && t.expect && testFor(t, np));
    const TR = {}; tests.forEach(t => TR[t.id] = { fails: 0, hit: 0, err: '', ex: '' });
    let st;
    const truthy = v => X && X.truthy ? X.truthy(v) : !!v;
    const evalT = (A, src, locals) => A.eval(src, null, locals);
    function checkTests(phase) {
      if (!tests.length) return;
      syncLines(def, st);
      const A = E.api(def, st);
      const locals = { ended: !!st.over, winners: st.over ? (st.winners || []).slice() : [] };
      for (const t of tests) {
        const R = TR[t.id]; if (R.err || R.done) continue;
        const k = t.kind || 'always';
        if (k === 'setup' && phase !== 'setup') continue;
        if (k === 'end' && phase !== 'end') continue;
        try {
          if (t.when && !truthy(evalT(A, t.when, locals))) continue;
          const v = truthy(evalT(A, t.expect, locals));
          if (k === 'sometimes') { if (v) R.hit = 1; continue; }
          if (k === 'never' ? v : !v) {
            R.fails++;
            if (!R.ex) R.ex = 'turn ' + st.turnNo + (phase === 'end' ? ' (end of game)' : '') + '; last log lines: ' + st.__lines.slice(-6).join(' | ');
            if (k === 'always' || k === 'never') R.done = 1; // reported once per game
          }
        } catch (e) { R.err = 'the test itself does not work: ' + e.message; }
      }
    }
    try {
      st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + (i + 1) })), g * 7919 + np);
      if (opts.cov) st.cov = {};
      E.step(def, st);
      if (opts.keepLog || tests.length) syncLines(def, st);
      checkTests('setup');
      const total = Object.keys(st.cards).length;
      let guard = 0;
      const recent = [];
      while (!st.over && !st.err && guard++ < 30000) {
        const P = st.pending; if (!P) { st.err = 'the game stopped without asking anyone anything (no choice and not over)'; break; }
        const p = P.who.find(x => !P.ans[x]);
        const v = E.view(def, st, p);
        for (let i = 0; i < np; i++) if (i !== p) for (const z in v.players[i].zones) { const Z = E.info(def).zones[z]; if ((Z.show || 'owner') === 'owner' && v.players[i].zones[z].cards) throw new Error('hidden cards of zone ' + z + ' are visible to other players'); }
        const a = B.decide(def, st, p, smart && p === g % np ? smart : level);
        if (guard > 29800) recent.push(P.path);
        const err = E.answer(def, st, p, a);
        if (err) { st.err = 'a computer answer was refused: ' + err; break; }
        r.choices++;
        const n = Object.values(st.zones).reduce((s, z) => s + z.length, 0);
        if (n !== total) throw new Error('cards were lost or duplicated (' + n + ' in zones, ' + total + ' exist)');
        if (opts.keepLog) syncLines(def, st);
        if (!st.over) checkTests('play');
      }
      if (st.over) checkTests('end');
      if (st.err) { r.err = st.err; r.at = st.errAt || ''; }
      else if (!st.over) {
        r.err = 'the game did not end after 30000 choices';
        // the choice that keeps coming back
        const cnt = {}; recent.forEach(x => cnt[x] = (cnt[x] || 0) + 1);
        const top = Object.entries(cnt).sort((x, y) => y[1] - x[1])[0];
        if (top) r.loop = 'the same choice keeps coming back: ' + top[0] + ' (' + top[1] + ' of the last ' + recent.length + ' choices), turn ' + st.turnNo + ', round ' + st.round;
      }
      else { r.over = true; r.winners = st.winners.slice(); r.turnNo = st.turnNo; r.stats = st.stats || {}; r.smartSeat = smart ? g % np : -1; }
    } catch (e) { r.err = e.message; r.at = st && st.lastPath || ''; }
    if (st) {
      if (r.err) {
        try { syncLines(def, st); r.tail = st.__lines.slice(-TAIL); } catch (e) { }
        try { r.pending = pendingText(def, st); } catch (e) { }
        r.turnNo = st.turnNo;
      }
      if (opts.cov && st.cov) r.cov = Object.keys(st.cov);
      if (opts.keepLog && st.__lines) r.lines = st.__lines.slice(-400);
      if (tests.length || Object.keys(TR).length) r.tests = TR;
      if (!r.stats) r.stats = st.stats || {};
    }
    return r;
  }

  // adds one game's result to the per-player-count numbers and the error list (same report as before)
  function addResult(report, R, r, smart) {
    R.games++; report.games++; R.choices += r.choices || 0;
    if (r.tests) {
      report.tests = report.tests || {};
      for (const id in r.tests) {
        const x = r.tests[id], T = report.tests[id] = report.tests[id] || { games: 0, fails: 0, hits: 0, err: '', ex: '', counts: {} };
        T.games++; if (x.fails) { T.fails++; T.counts[r.players] = (T.counts[r.players] || 0) + 1; if (!T.ex) T.ex = r.players + ' players, game ' + (r.game + 1) + ', ' + x.ex; }
        if (x.hit) T.hits++; if (x.err && !T.err) T.err = x.err;
      }
    }
    if (r.cov) { report.cov = report.cov || {}; for (const p of r.cov) report.cov[p] = 1; }
    if (r.lines) { report.logs = report.logs || []; if (report.logs.length < 24) report.logs.push({ players: r.players, game: r.game, lines: r.lines }); }
    if (r.stats) { R.plays = R.plays || {}; }
    if (r.err) {
      report.errors.push({ players: r.players, game: r.game, error: r.err, at: r.at || '' });
      if (!report.failure && (r.tail || r.pending || r.loop)) report.failure = { players: r.players, game: r.game + 1, error: r.err, at: r.at || '', turn: r.turnNo, loop: r.loop || '', pending: r.pending || '', tail: r.tail || [] };
      return;
    }
    if (smart) { R.smartGames++; if (r.winners.includes(r.smartSeat)) R.smartWins++; }
    R.finished++; if (!r.winners.length) R.draws++; r.winners.forEach(w => R.wins[w]++);
    R.turns += r.turnNo; R.maxTurns = Math.max(R.maxTurns, r.turnNo);
    for (const t in r.stats) R.plays[t] = (R.plays[t] || 0) + r.stats[t];
  }

  // parts of the rules that never ran in any game: only the first level that never ran is listed
  // (not everything under it), and only card effects, options, if/else branches and procs
  function neverRan(def, cov) {
    if (!cov) return [];
    const ran = new Set(Object.keys(cov));
    const ranPrefix = p => { for (const x of ran) if (x === p || x.startsWith(p + '.')) return true; return false; };
    const out = [];
    const walk = (list, path, label) => {
      if (!Array.isArray(list)) return;
      list.forEach((op, i) => {
        if (!op || typeof op !== 'object') return;
        const p = path + '.' + i;
        for (const b of ['then', 'else', 'do', 'default']) if (Array.isArray(op[b]) && op[b].length) {
          const bp = p + '.' + b;
          if (ranPrefix(p) && !ranPrefix(bp)) out.push(label + ' › ' + (op.op || '') + (op.cond ? ' (' + op.cond + ')' : '') + ' ' + b + ' — never happened');
          else walk(op[b], bp, label);
        }
        if (op.cases) for (const k in op.cases) { const bp = p + '.cases.' + k; if (ranPrefix(p) && !ranPrefix(bp)) out.push(label + ' › switch case ' + k + ' — never happened'); else walk(op.cases[k], bp, label); }
        if (Array.isArray(op.options)) op.options.forEach((o, k) => { if (!o || !Array.isArray(o.do) || !o.do.length) return; const bp = p + '.options.' + k + '.do';
          if (ranPrefix(p) && !ranPrefix(bp)) out.push(label + ' › option "' + (o.id || k) + '" — never chosen'); else walk(o.do, bp, label); });
      });
    };
    (def.cards || []).forEach((c, i) => {
      for (const ev in c) if (/^on[A-Z]/.test(ev) && Array.isArray(c[ev]) && c[ev].length) {
        const p = 'cards.' + i + '.' + ev, lbl = 'card ' + (c.name && (c.name.en || c.name) || c.id) + ' ' + ev;
        if (!ranPrefix(p)) out.push(lbl + ' — never happened'); else walk(c[ev], p, lbl);
      }
    });
    for (const k of ['setup', 'turn']) walk(def[k], k, k);
    if (def.round) { walk(def.round.setup, 'round.setup', 'round setup'); walk(def.round.after, 'round.after', 'round end'); }
    for (const k in def.procs || {}) { const p = 'procs.' + k; if (!ranPrefix(p)) out.push('proc ' + k + ' — never called'); else walk(def.procs[k], p, 'proc ' + k); }
    return Array.from(new Set(out)).slice(0, 25);
  }

  // plays one game up to a turn and describes the state (the AI's "show me the game at turn N" tool)
  function inspect(def, job) {
    const E = G.BGS.Engine, B = G.BGS.Bots;
    const np = Math.max(def.players.min, Math.min(def.players.max, +job.players || def.players.min));
    const g = Math.max(0, (+job.game || 1) - 1), turn = +job.turn || 1;
    const st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + (i + 1) })), g * 7919 + np);
    const out = { players: np, game: g + 1 };
    try {
      E.step(def, st);
      let guard = 0;
      while (!st.over && !st.err && st.turnNo < turn && guard++ < 30000) {
        const P = st.pending; if (!P) break;
        const p = P.who.find(x => !P.ans[x]);
        const err = E.answer(def, st, p, B.decide(def, st, p, job.level || 'easy'));
        if (err) { st.err = err; break; }
      }
    } catch (e) { st.err = e.message; }
    syncLines(def, st);
    const I = E.info(def), A = E.api(def, st);
    const cname = id => { const C = st.cards[id]; const D = C && I.cards[C.t]; return D ? E.txt(D.name, 'en') : id; };
    out.turn = st.turnNo; out.round = st.round; out.over = !!st.over; out.error = st.err || '';
    out.turnPlayer = st.players[st.turnPlayer] && st.players[st.turnPlayer].name;
    out.vars = st.vars;
    out.playerVars = st.players.map(P => Object.assign({ name: P.name, out: !!P.out }, P.vars));
    out.zones = {};
    for (const k in st.zones) { const z = st.zones[k]; if (!z.length) continue; out.zones[k] = z.length <= 12 ? z.map(cname) : z.length + ' cards, top: ' + cname(z[z.length - 1]); }
    out.pending = pendingText(def, st);
    out.values = (job.exprs || []).map(x => { try { const v = A.eval(x, null); return x + ' = ' + JSON.stringify(v); } catch (e) { return x + ' → error: ' + e.message; } });
    out.tail = st.__lines.slice(-14);
    return out;
  }

  G.BGS = G.BGS || {};
  G.BGS.TestCore = { playOne, addResult, neverRan, inspect, testFor };
})(typeof window !== 'undefined' ? window : self);
