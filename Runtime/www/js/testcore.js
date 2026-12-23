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

  // values only tests can read: ended, winners, cardCount (all cards in the game), typeCount.<card id> (copies of a card)
  function testLocals(st) {
    const tc = {}; for (const id in st.cards) { const t = st.cards[id].t; tc[t] = (tc[t] || 0) + 1; }
    return { ended: !!st.over, winners: st.over ? (st.winners || []).slice() : [], cardCount: Object.keys(st.cards).length, typeCount: tc };
  }

  // explorer test players: in some games the choices go to what was tried least so far (cards played least, options
  // never chosen), so rules that random players hardly ever reach get tested too. seen = { plays: {type: n}, opts: {path: 1} }
  function exploreAnswer(def, st, seat, seen) {
    const P = st.pending, R = P && P.per[seat];
    if (!R || !R.vals.length) return null;
    if (P.kind === 'card') {
      let best = -1, bestN = Infinity;
      R.vals.forEach((v, i) => { const C = st.cards[v]; const n = C ? (seen.plays[C.t] || 0) : 99; if (n < bestN) { bestN = n; best = i; } });
      if (best >= 0) return best;
    }
    if (P.kind === 'option' || P.kind === 'action') {
      for (let i = 0; i < R.vals.length; i++) if (!seen.opts[P.path + '.options.' + R.vals[i]]) { seen.opts[P.path + '.options.' + R.vals[i]] = 1; return i; }
    }
    if (P.kind === 'cards') return null; // keep the normal players' answer for several cards
    return Math.floor(Math.random() * R.vals.length);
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
    const tests = (opts.tests || []).filter(t => t && t.id && t.expect && t.kind !== 'scenario' && testFor(t, np));
    const TR = {}; tests.forEach(t => TR[t.id] = { fails: 0, hit: 0, err: '', ex: '' });
    let st;
    const truthy = v => X && X.truthy ? X.truthy(v) : !!v;
    const evalT = (A, src, locals) => A.eval(src, null, locals);
    function checkTests(phase) {
      if (!tests.length) return;
      syncLines(def, st);
      const A = E.api(def, st);
      const locals = testLocals(st);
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
      // "setup" tests: checked when the set-up is done, before the first turn (by then the first player may have drawn)
      let setupChecked = false;
      st.onTurnStart = () => { setupChecked = true; checkTests('setup'); };
      E.step(def, st);
      if (opts.keepLog || tests.length) syncLines(def, st);
      if (!setupChecked) { st.onTurnStart = null; checkTests('setup'); }
      const total = Object.keys(st.cards).length;
      let guard = 0;
      const recent = [];
      while (!st.over && !st.err && guard++ < 30000) {
        const P = st.pending; if (!P) { st.err = 'the game stopped without asking anyone anything (no choice and not over)'; break; }
        const p = P.who.find(x => !P.ans[x]);
        const v = E.view(def, st, p);
        for (let i = 0; i < np; i++) if (i !== p) for (const z in v.players[i].zones) { const Z = E.info(def).zones[z]; if ((Z.show || 'owner') === 'owner' && v.players[i].zones[z].cards) throw new Error('hidden cards of zone ' + z + ' are visible to other players'); }
        let a = null;
        if (opts.seen && Math.random() < 0.7) a = exploreAnswer(def, st, p, opts.seen);
        if (a == null) a = B.decide(def, st, p, smart && p === g % np ? smart : level);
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
      if (opts.seen && st.stats) for (const t in st.stats) opts.seen.plays[t] = (opts.seen.plays[t] || 0) + st.stats[t];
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

  // ---------- scenario tests: one card in an exact situation ----------
  // {kind: 'scenario', players: 3, turn: 0, give: {"0": {"hand": ["baron"]}, "1": {"hand": ["priest"]}}, play: 'baron',
  //  target: 1, choose: 'option id or value', expect: '…'} — the cards are put where asked when it is `turn`'s choice,
  // then that player plays `play` at `target`; `expect` is checked when the turn is over (locals: seat, target, ended, winners…)
  function zoneKey(def, z, owner) { const Z = G.BGS.Engine.info(def).zones[z]; return Z && Z.scope === 'player' ? z + '/' + owner : z; }
  function arrange(def, st, zone, owner, types, locked) {
    const key = zoneKey(def, zone, owner), Z = st.zones[key];
    if (!Z) throw new Error("no zone '" + zone + "'");
    const claimed = new Set();
    for (const t of types) {
      const have = Z.find(id => st.cards[id].t === t && !claimed.has(id));
      if (have) { claimed.add(have); continue; }
      // a card of that type from anywhere else (not from zones already arranged)
      let from = null, idx = -1;
      for (const k in st.zones) { if (k === key || locked.has(k)) continue; const j = st.zones[k].findIndex(id => st.cards[id].t === t); if (j >= 0) { from = k; idx = j; break; } }
      if (from == null) throw new Error("no '" + t + "' card left to give");
      const id = st.zones[from][idx];
      const out = Z.find(x => !claimed.has(x));
      if (out) { // swap places, so every zone keeps its size
        const k2 = Z.indexOf(out); Z[k2] = id; st.zones[from][idx] = out;
        const C1 = st.cards[out]; const [fz, fo] = from.split('/'); C1.z = fz; C1.o = fo == null ? -1 : +fo;
      } else { st.zones[from].splice(idx, 1); Z.push(id); }
      const C = st.cards[id]; C.z = zone; C.o = Z === st.zones[zone] ? -1 : owner;
      claimed.add(id);
    }
    locked.add(key);
  }
  function runScenario(def, t, g) {
    const E = G.BGS.Engine, B = G.BGS.Bots, X = G.BGSExpr;
    let np = Math.max(def.players.min, Math.min(def.players.max, +(Array.isArray(t.players) ? t.players[0] : t.players) || def.players.min));
    // cards used only with more players (e.g. 5-8): play the scenario with enough players for every card it needs
    const need = new Set([].concat(t.play || []));
    for (const z of Object.values(t.give || {})) for (const l of Object.values(z || {})) for (const c of [].concat(l)) need.add(c);
    const copiesAt = (c, n) => { const k = c.count; if (k == null) return 1; if (typeof k === 'number') return k; const v = k[String(n)]; return v != null ? v : (k.default != null ? k.default : 1); };
    const fits = n => [...need].every(id => { const c = (def.cards || []).find(x => x.id === id); return !c || copiesAt(c, n) > 0; });
    if (!fits(np)) for (let n = np + 1; n <= def.players.max; n++) if (fits(n)) { np = n; break; }
    const seat = Math.max(0, Math.min(np - 1, +t.turn || 0));
    const st = E.create(def, Array.from({ length: np }, (_, i) => ({ name: 'P' + (i + 1) })), 4001 + g * 131 + np);
    E.step(def, st);
    let guard = 0;
    // other players play until it is `seat`'s turn and choice
    while (!st.over && !st.err && guard++ < 3000) {
      const P = st.pending; if (!P) break;
      if (st.turnPlayer === seat && P.who.includes(seat) && !P.ans[seat]) break;
      const p = P.who.find(x => !P.ans[x]); E.answer(def, st, p, B.decide(def, st, p, 'easy'));
    }
    if (st.over || st.err || !st.pending) return { err: 'could not reach the turn of P' + (seat + 1) + (st.err ? ': ' + st.err : '') };
    // put the cards where asked, then ask the same choice again (its options were made with the old cards)
    const locked = new Set();
    // the card to play goes into the player's hand too, if the test did not put it somewhere
    const give = JSON.parse(JSON.stringify(t.give || {}));
    if (t.play) {
      const mine = give[seat] = give[seat] || {};
      if (!Object.values(mine).some(l => [].concat(l).includes(t.play))) {
        const zs = (def.zones || []).filter(z => z.scope === 'player');
        const hz = (zs.find(z => z.id === 'hand') || zs.find(z => (z.show || 'owner') === 'owner') || zs[0] || {}).id;
        if (hz) mine[hz] = [t.play].concat(mine[hz] || []);
      }
    }
    for (const o in give) for (const z in give[o]) arrange(def, st, z, +o, [].concat(give[o][z]), locked);
    const fr = st.stack[st.stack.length - 1];
    if (fr) { fr.i = Math.max(0, fr.i - 1); st.pending = null; E.step(def, st); }
    syncLines(def, st);
    let played = !t.play, playedId = null, result = null;
    const A0 = E.api(def, st);
    const check = () => {
      const loc = Object.assign(testLocals(st), { seat, target: t.target == null ? null : +t.target });
      try { return X.truthy(A0.eval(t.expect, null, loc)) ? { ok: true } : { fail: t.expect + ' was false' }; }
      catch (e) { return { err: 'the test itself does not work: ' + e.message }; }
    };
    // checked the moment the played card's effect has finished (before a round can end and reset things)
    st.onFrameEnd = fr => { if (result == null && playedId && fr.card === playedId && /\.on[A-Z]\w*$/.test(fr.p)) result = check(); };
    guard = 0;
    while (!st.over && !st.err && st.pending && guard++ < 200) {
      const P = st.pending, p = P.who.find(x => !P.ans[x]), R = P.per[p];
      if (p !== seat && st.turnPlayer !== seat) break; // the turn is over
      let a = null;
      if (p === seat && R) {
        if (t.play && !played && (P.kind === 'card' || P.kind === 'cards')) {
          const i = R.vals.findIndex(v => st.cards[v] && st.cards[v].t === t.play);
          if (i < 0) return { fail: "the card '" + t.play + "' was not offered to play" , lines: st.__lines.slice(-6) };
          a = P.kind === 'cards' ? [i] : i; played = true; playedId = R.vals[i];
        } else if (t.target != null && P.kind === 'player') {
          const i = R.vals.indexOf(+t.target); if (i >= 0) a = i;
        } else if (t.choose != null && ['option', 'action', 'value', 'number', 'type'].includes(P.kind)) {
          const op = opAt(def, P.path) || {};
          const i = R.vals.findIndex(v => String(v) === String(t.choose) || (op.options && op.options[v] && op.options[v].id === t.choose));
          if (i >= 0) a = i;
        }
      }
      if (a == null) a = B.decide(def, st, p, 'easy');
      const e = E.answer(def, st, p, a); if (e) return { err: 'an answer was refused: ' + e };
      if (st.turnPlayer !== seat) break;
    }
    st.onFrameEnd = null;
    syncLines(def, st);
    if (st.err) return { fail: 'the game stopped with an error: ' + st.err, lines: st.__lines.slice(-6) };
    if (!played) return { fail: "the card '" + t.play + "' was never offered", lines: st.__lines.slice(-6) };
    const r = result || check(); // a card without an effect of its own: checked when the turn is over
    if (r.fail) r.lines = st.__lines.slice(-6);
    return r;
  }
  // runs every scenario test `times` times (different shuffles) and adds the results to report.tests
  function runScenarios(def, tests, report, times) {
    const sc = (tests || []).filter(t => t && t.kind === 'scenario' && t.id && t.expect);
    if (!sc.length) return;
    report.tests = report.tests || {};
    for (const t of sc) {
      const T = report.tests[t.id] = report.tests[t.id] || { games: 0, fails: 0, hits: 0, err: '', ex: '', counts: {} };
      for (let g = 0; g < (times || 4); g++) {
        let r; try { r = runScenario(def, t, g); } catch (e) { r = { err: 'the test itself does not work: ' + e.message }; }
        T.games++;
        if (r.err && /does not work|no zone|no '/.test(r.err)) { T.err = T.err || r.err; break; }
        if (r.err || r.fail) { T.fails++; if (!T.ex) T.ex = (r.fail || r.err) + (r.lines && r.lines.length ? '; last log lines: ' + r.lines.join(' | ') : ''); }
        else T.hits++;
      }
    }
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
  G.BGS.TestCore = { playOne, addResult, neverRan, inspect, testFor, runScenarios, runScenario, exploreAnswer };
})(typeof window !== 'undefined' ? window : self);
