/* Board Game Studio — generic rules engine.
   Runs a game definition (game.json, format "bgs-1"). Host-authoritative; the whole state is plain JSON
   so it can be saved, sent and cloned. See docs/RULES-FORMAT.md for the definition format. */
(function (G) {
  'use strict';
  const X = G.BGSExpr;
  const BGS = G.BGS = G.BGS || {};
  BGS.fn = BGS.fn || {};   // custom expression functions:  BGS.fn.name = (api, ...args) => value
  BGS.op = BGS.op || {};   // custom ops:                    BGS.op.name = (api, op, ctx) => undefined | 'pause'
  const MAX_OPS = 200000;

  /* ---------- helpers ---------- */
  function rng(st) { // mulberry32 kept in state
    let t = (st.seed = (st.seed + 0x6D2B79F5) | 0);
    t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }
  function shuffleArr(st, a) { for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(rng(st) * (i + 1)); const x = a[i]; a[i] = a[j]; a[j] = x; } return a; }
  const isCard = v => typeof v === 'string' && v.charCodeAt(0) === 64 && /^@\d+$/.test(v);
  const isSpace = v => typeof v === 'string' && v.charCodeAt(0) === 35; // "#x,y" or "#name"
  const isPiece = v => typeof v === 'string' && v.charCodeAt(0) === 38 && /^&\d+$/.test(v); // "&12"
  const toList = v => v == null ? [] : Array.isArray(v) ? v : [v];

  /* ---------- boards: grid, hex (odd rows shifted right) or graph (named spaces with links) ---------- */
  function buildBoard(def) {
    const D = def.board; if (!D) return null;
    const B = { type: D.type || 'grid', diagonal: !!D.diagonal, spaces: {}, list: [], w: D.width | 0, h: D.height | 0 };
    if (B.type === 'graph') {
      for (const s of D.spaces || []) { const id = '#' + s.id; B.spaces[id] = { id, x: +s.x || 0, y: +s.y || 0, name: s.name, tags: Object.assign({}, s.tags || {}), links: [] }; B.list.push(id); }
      for (const s of D.spaces || []) for (const l of s.links || []) {
        const a = '#' + s.id, b = '#' + l;
        if (!B.spaces[b]) throw new Error("board: space '" + s.id + "' links to unknown space '" + l + "'");
        if (!B.spaces[a].links.includes(b)) B.spaces[a].links.push(b);
        if (!B.spaces[b].links.includes(a)) B.spaces[b].links.push(a);
      }
    } else {
      const legend = Object.assign({ '#': { wall: true, blocked: true }, '.': {}, ' ': { blocked: true, void: true } }, D.legend || {});
      const rows = D.cells;
      if (rows) { B.h = rows.length; B.w = Math.max(B.w, ...rows.map(r => r.length)); }
      if (!B.w || !B.h) throw new Error('board: give width and height, or cells');
      for (let y = 0; y < B.h; y++) for (let x = 0; x < B.w; x++) {
        const ch = rows ? (rows[y][x] || ' ') : '.';
        const id = '#' + x + ',' + y;
        B.spaces[id] = { id, x, y, ch, tags: Object.assign({}, legend[ch] || {}) };
        B.list.push(id);
      }
    }
    for (const k in D.extra || {}) { const id = '#' + k; if (B.spaces[id]) Object.assign(B.spaces[id].tags, D.extra[k]); }
    return B;
  }
  function neighborsOf(B, id) {
    const S = B.spaces[id]; if (!S) return [];
    if (B.type === 'graph') return S.links.slice();
    let d;
    if (B.type === 'hex') d = (S.y % 2 === 0) ? [[-1, -1], [0, -1], [-1, 0], [1, 0], [-1, 1], [0, 1]] : [[0, -1], [1, -1], [-1, 0], [1, 0], [0, 1], [1, 1]];
    else d = B.diagonal ? [[0, -1], [1, 0], [0, 1], [-1, 0], [1, -1], [1, 1], [-1, 1], [-1, -1]] : [[0, -1], [1, 0], [0, 1], [-1, 0]];
    const out = [];
    for (const [dx, dy] of d) { const n = '#' + (S.x + dx) + ',' + (S.y + dy); if (B.spaces[n] && !B.spaces[n].tags.void) out.push(n); }
    return out;
  }
  function cube(S) { const q = S.x - (S.y - (S.y & 1)) / 2; return [q, S.y, -q - S.y]; }
  function distanceOf(B, a, b) {
    const A = B.spaces[a], C = B.spaces[b]; if (!A || !C) return null;
    if (B.type === 'grid') { const dx = Math.abs(A.x - C.x), dy = Math.abs(A.y - C.y); return B.diagonal ? Math.max(dx, dy) : dx + dy; }
    if (B.type === 'hex') { const p = cube(A), q = cube(C); return Math.max(Math.abs(p[0] - q[0]), Math.abs(p[1] - q[1]), Math.abs(p[2] - q[2])); }
    const seen = { [a]: 0 }, qu = [a];
    while (qu.length) { const s = qu.shift(); if (s === b) return seen[s]; for (const n of B.spaces[s].links) if (!(n in seen)) { seen[n] = seen[s] + 1; qu.push(n); } }
    return null;
  }
  const txt = (t, lang) => t == null ? '' : typeof t === 'string' ? t : (t[lang] || t.en || Object.values(t)[0] || '');

  /* ---------- compiled definition info ---------- */
  const infoCache = new WeakMap();
  function info(def) {
    let I = infoCache.get(def);
    if (I) return I;
    I = { cards: {}, zones: {}, paths: new Map(), pvars: {}, gvars: {} };
    (def.cards || []).forEach((c, i) => { I.cards[c.id] = c; c.__i = i; });
    (def.zones || []).forEach(z => { I.zones[z.id] = z; });
    const norm = (src, dst) => Object.keys(src || {}).forEach(k => { const v = src[k]; dst[k] = (v && typeof v === 'object' && !Array.isArray(v) && ('start' in v || 'label' in v || 'show' in v || 'hidden' in v)) ? v : { start: v }; });
    norm(def.playerVars, I.pvars); norm(def.vars, I.gvars);
    I.board = buildBoard(def);
    I.pieces = {};
    (def.pieces || []).forEach((p, i) => { I.pieces[p.id] = p; p.__i = i; });
    infoCache.set(def, I);
    return I;
  }
  function at(def, path) {
    const I = info(def);
    let a = I.paths.get(path);
    if (a !== undefined) return a;
    a = def;
    for (const seg of path.split('.')) { if (a == null) break; a = a[/^\d+$/.test(seg) ? +seg : seg]; }
    if (a !== undefined && a !== null && !Array.isArray(a)) a = [a]; // single op allowed where a list is expected
    I.paths.set(path, a || []);
    return a || [];
  }
  function zkey(def, z, owner) {
    const Z = info(def).zones[z];
    if (!Z) throw new Error("Unknown zone '" + z + "'");
    if (Z.scope === 'player') { if (owner == null || owner < 0) throw new Error("Zone '" + z + "' belongs to a player but no player was given"); return z + '/' + owner; }
    return z;
  }

  /* ---------- create ---------- */
  function create(def, players, seed) {
    const I = info(def);
    const st = {
      v: 1, seed: (seed == null ? (Math.random() * 2 ** 31) | 0 : seed | 0),
      players: players.map((p, i) => ({ name: p.name || ('Player ' + (i + 1)), out: false, vars: {} })),
      vars: {}, cards: {}, zones: {}, flow: 'start', turnPlayer: 0, round: 0, turnNo: 0, next: null,
      stack: [], ctxs: {}, ctxN: 0, pending: null, log: [], ev: [], seq: 0, over: false, winners: [], ops: 0, err: null
    };
    for (const k in I.gvars) st.vars[k] = clone(I.gvars[k].start === undefined ? 0 : I.gvars[k].start);
    st.players.forEach(p => { for (const k in I.pvars) p.vars[k] = clone(I.pvars[k].start === undefined ? 0 : I.pvars[k].start); });
    for (const z of def.zones || []) {
      if (z.scope === 'player') st.players.forEach((_, i) => { st.zones[z.id + '/' + i] = []; });
      else st.zones[z.id] = [];
    }
    // card instances: shuffled before ids are given, so an id says nothing about the card
    const list = [];
    for (const c of def.cards || []) {
      let n = c.count == null ? 1 : (typeof c.count === 'object' ? (c.count[players.length] ?? c.count.default ?? 1) : c.count);
      if (c.perPlayer) n *= players.length;
      for (let k = 0; k < n; k++) list.push(c.id);
    }
    shuffleArr(st, list);
    const startZone = def.startZone || ((def.zones || []).find(z => z.scope !== 'player') || {}).id;
    list.forEach((t, i) => {
      const id = '@' + (i + 1), c = I.cards[t];
      const z = c.zone || startZone;
      if (!z) throw new Error('No shared zone to put the cards in');
      const Z = I.zones[z];
      if (Z && Z.scope === 'player') throw new Error("Card '" + t + "' starts in player zone '" + z + "' — use setup to deal it");
      st.cards[id] = { t, z, o: -1 };
      st.zones[z].push(id);
    });
    if (def.firstPlayer != null) st.turnPlayer = X.num(def.firstPlayer) % players.length;
    // pieces (tokens, figures, monsters) — public, not shuffled
    st.pieces = {}; st.sv = {};
    let pn = 0;
    for (const P of def.pieces || []) {
      let n = P.count == null ? 1 : (typeof P.count === 'object' ? (P.count[players.length] ?? P.count.default ?? 1) : P.count);
      const per = !!P.perPlayer;
      const total = per ? n * players.length : n;
      for (let k = 0; k < total; k++) {
        const id = '&' + (++pn);
        let atS = null;
        if (P.at != null) { atS = '#' + (Array.isArray(P.at) ? P.at[k % P.at.length] : P.at); if (I.board && !I.board.spaces[atS]) throw new Error("piece '" + P.id + "' starts on unknown space " + atS); }
        st.pieces[id] = { t: P.id, at: atS, o: per ? Math.floor(k / n) : (P.owner != null ? +P.owner : -1) };
      }
    }
    return st;
  }
  function clone(v) { return v == null ? v : JSON.parse(JSON.stringify(v)); }

  /* ---------- environment for expressions ---------- */
  function api(def, st) {
    const I = info(def);
    const A = {
      def, st, I, rng: () => rng(st),
      ctxVar(cid, name) { let c = st.ctxs[cid]; while (c) { if (Object.prototype.hasOwnProperty.call(c.v, name)) return { c, ok: true }; c = c.p != null ? st.ctxs[c.p] : null; } return { ok: false }; },
      me(cid) { const r = A.ctxVar(cid, 'me'); return r.ok ? r.c.v.me : st.turnPlayer; },
      active() { return st.players.map((_, i) => i).filter(i => !st.players[i].out); },
      nextOf(p, dir) {
        const n = st.players.length;
        for (let k = 1; k <= n; k++) { const q = ((p + dir * k) % n + n) % n; if (!st.players[q].out) return q; }
        return null;
      },
      zoneList(z, owner) { return st.zones[zkey(def, z, owner)]; },
      piecesAt(s) { const r = []; if (s == null) return r; for (const id in st.pieces) if (st.pieces[id].at === s) r.push(id); return r; },
      board() { if (!I.board) throw new Error('This game has no board (add "board" to the rules)'); return I.board; },
      spaceVal(s, k) { const sv = st.sv[s]; if (sv && k in sv) return sv[k]; const S = I.board && I.board.spaces[s]; return S ? S.tags[k] : undefined; },
      blocked(s) { return !!(A.spaceVal(s, 'blocked') || A.spaceVal(s, 'wall')); },
      hiddenSpace(s) { return !!A.spaceVal(s, 'hidden'); },
      env(cid) {
        return {
          get(name) {
            const r = A.ctxVar(cid, name); if (r.ok) return r.c.v[name];
            switch (name) {
              case 'me': return st.turnPlayer;
              case 'turnPlayer': return st.turnPlayer;
              case 'round': return st.round;
              case 'turnNo': return st.turnNo;
              case 'playerCount': return st.players.length;
            }
            if (Object.prototype.hasOwnProperty.call(st.vars, name)) return st.vars[name];
            if (I.zones[name]) return name; // bare zone names are strings
            throw new Error("Unknown name '" + name + "'");
          },
          member(o, n) {
            if (o == null) return null;
            if (typeof o === 'number') { // player
              const P = st.players[o]; if (!P) return null;
              if (n === 'name') return P.name; if (n === 'out') return P.out; if (n === 'seat') return o;
              const v = P.vars[n]; return v === undefined ? null : v;
            }
            if (isCard(o)) {
              const C = st.cards[o]; if (!C) return null;
              if (n === 'type' || n === 'id') return C.t; if (n === 'zone') return C.z; if (n === 'owner') return C.o; if (n === 'uid') return o;
              if (C.v && n in C.v) return C.v[n];
              const D = I.cards[C.t];
              if (n === 'name') return txt(D.name, 'en');
              if (D.props && n in D.props) return D.props[n];
              if (n in D && n !== 'onPlay') return D[n];
              return null;
            }
            if (isSpace(o)) {
              const B = I.board, S = B && B.spaces[o]; if (!S) return null;
              if (n === 'id') return o; if (n === 'x') return S.x; if (n === 'y') return S.y;
              if (n === 'name') return S.name != null ? txt(S.name, 'en') : (S.tags.label != null ? S.tags.label : o.slice(1));
              if (n === 'pieces') return A.piecesAt(o); if (n === 'piece') return A.piecesAt(o)[0] || null;
              const sv = st.sv[o]; if (sv && n in sv) return sv[n];
              const tv = S.tags[n]; return tv === undefined ? null : tv;
            }
            if (isPiece(o)) {
              const P = st.pieces[o]; if (!P) return null;
              if (n === 'type' || n === 'id') return P.t; if (n === 'at' || n === 'space') return P.at; if (n === 'owner') return P.o; if (n === 'uid') return o;
              if ((n === 'x' || n === 'y') && P.at && I.board && I.board.spaces[P.at]) return I.board.spaces[P.at][n];
              if (P.v && n in P.v) return P.v[n];
              const D = I.pieces[P.t];
              if (n === 'name') return txt(D.name, 'en');
              if (D.props && n in D.props) return D.props[n];
              if (n in D) return D[n];
              return null;
            }
            if (Array.isArray(o)) { if (n === 'length') return o.length; return null; }
            if (typeof o === 'object') { const v = o[n]; return v === undefined ? null : v; }
            if (typeof o === 'string' && n === 'length') return o.length;
            return null;
          },
          call(f, a) { return callFn(A, cid, f, a); }
        };
      },
      eval(src, cid, locals) {
        if (src === undefined) return undefined;
        return X.ev(X.compile(src), A.env(cid), locals || null);
      },
      newCtx(parent, vars) { const id = ++st.ctxN; st.ctxs[id] = { p: parent == null ? null : parent, v: vars || {} }; return id; },
      setLocal(cid, name, val) { const r = A.ctxVar(cid, name); (r.ok ? r.c : st.ctxs[cid]).v[name] = val; },
      event(e) { e.s = ++st.seq; st.ev.push(e); if (st.ev.length > 60) st.ev.splice(0, st.ev.length - 60); },
      log(text, args, to) { st.log.push({ s: ++st.seq, t: st.turnNo, x: text, a: args || {}, to: to == null ? null : toList(to) }); if (st.log.length > 300) st.log.splice(0, st.log.length - 300); }
    };
    return A;
  }

  function fcall(f, ...a) { if (f && f.__fn) return f.call(...a); throw new Error('Expected a function like x => ...'); }
  function callFn(A, cid, f, a) {
    const { st, def, I } = A;
    const list = v => toList(v);
    const fnOrId = (fn, x) => fn == null ? x : fcall(fn, x);
    switch (f) {
      case 'zone': case 'cards': if (a[1] === -1 && I.zones[a[0]] && I.zones[a[0]].scope === 'player') return [];
        return A.zoneList(a[0], a[1] == null ? (I.zones[a[0]] && I.zones[a[0]].scope === 'player' ? A.me(cid) : null) : a[1]).slice();
      case 'count': if (Array.isArray(a[0])) return a[1] ? a[0].filter(x => X.truthy(fcall(a[1], x))).length : a[0].length;
        if (a[0] == null) return 0;
        if (a[1] === -1 && I.zones[a[0]] && I.zones[a[0]].scope === 'player') return 0;
        return A.zoneList(a[0], a[1] == null ? (I.zones[a[0]] && I.zones[a[0]].scope === 'player' ? A.me(cid) : null) : a[1]).length;
      case 'top': { const z = Array.isArray(a[0]) ? a[0] : A.zoneList(a[0], a[1] == null ? (I.zones[a[0]] && I.zones[a[0]].scope === 'player' ? A.me(cid) : null) : a[1]); return z.length ? z[z.length - 1] : null; }
      case 'bottom': { const z = Array.isArray(a[0]) ? a[0] : A.zoneList(a[0], a[1] == null ? (I.zones[a[0]] && I.zones[a[0]].scope === 'player' ? A.me(cid) : null) : a[1]); return z.length ? z[0] : null; }
      case 'logged': { // tests: how many log lines of this game so far contain the text (case ignored)
        const t = String(a[0] == null ? '' : a[0]).toLowerCase();
        const L = st.__lines || st.log.map(e => logText(def, st, e));
        return L.filter(l => l.toLowerCase().includes(t)).length;
      }
      case 'plays': return st.stats && a[0] != null ? (st.stats[a[0]] || 0) : 0; // tests: how often cards of a type were played
      case 'players': return st.players.map((_, i) => i);
      case 'active': return A.active();
      case 'others': case 'opponents': { const p = a[0] == null ? A.me(cid) : a[0]; return A.active().filter(i => i !== p); }
      case 'next': return A.nextOf(a[0] == null ? A.me(cid) : a[0], dirOf(def, st)); // in the direction of play
      case 'prev': return A.nextOf(a[0] == null ? A.me(cid) : a[0], -dirOf(def, st));
      case 'left': case 'right': { const n = st.players.length, p = a[0] == null ? A.me(cid) : a[0], k = a[1] == null ? 1 : a[1]; return ((p + (f === 'left' ? k : -k)) % n + n) % n; }
      case 'filter': return list(a[0]).filter(x => X.truthy(fcall(a[1], x)));
      case 'takeWhile': { const r = []; for (const x of list(a[0])) { if (!X.truthy(fcall(a[1], x))) break; r.push(x); } return r; } // the first elements while f is true (pieces in a row)
      case 'map': return list(a[0]).map(x => fcall(a[1], x));
      case 'any': return a[1] == null ? list(a[0]).some(X.truthy) : list(a[0]).some(x => X.truthy(fcall(a[1], x)));
      case 'all': return a[1] == null ? list(a[0]).every(X.truthy) : list(a[0]).every(x => X.truthy(fcall(a[1], x)));
      case 'none': return !list(a[0]).some(x => X.truthy(a[1] == null ? x : fcall(a[1], x)));
      case 'find': { const r = list(a[0]).find(x => X.truthy(fcall(a[1], x))); return r === undefined ? null : r; }
      case 'sum': return list(a[0]).reduce((s, x) => s + X.num(fnOrId(a[1], x)), 0);
      case 'max': case 'min': {
        if (Array.isArray(a[0]) || (a.length === 2 && a[1] && a[1].__fn)) {
          const vals = list(a[0]).map(x => X.num(fnOrId(a[1], x)));
          if (!vals.length) return null; return f === 'max' ? Math.max(...vals) : Math.min(...vals);
        }
        const nums = a.map(X.num); return f === 'max' ? Math.max(...nums) : Math.min(...nums);
      }
      case 'best': case 'worst': {
        const L = list(a[0]); if (!L.length) return [];
        const vals = L.map(x => X.num(fnOrId(a[1], x)));
        const m = f === 'best' ? Math.max(...vals) : Math.min(...vals);
        return L.filter((_, i) => vals[i] === m);
      }
      case 'sort': { const L = list(a[0]).slice(); const k = L.map(x => X.num(fnOrId(a[1], x))); return L.map((x, i) => [x, k[i]]).sort((p, q) => p[1] - q[1]).map(p => p[0]); }
      case 'reverse': return list(a[0]).slice().reverse();
      case 'first': { const L = list(a[0]); return L.length ? L[0] : null; }
      case 'last': { const L = list(a[0]); return L.length ? L[L.length - 1] : null; }
      case 'len': return a[0] == null ? 0 : (Array.isArray(a[0]) || typeof a[0] === 'string') ? a[0].length : 1;
      case 'contains': case 'includes': return list(a[0]).some(x => X.eq(x, a[1]));
      case 'indexOf': return list(a[0]).findIndex(x => X.eq(x, a[1]));
      case 'range': { const r = []; for (let i = X.num(a[0]); i <= X.num(a[1]); i++) r.push(i); return r; }
      case 'concat': return [].concat(...a.map(list));
      case 'unique': { const out = []; for (const x of list(a[0])) if (!out.some(y => X.eq(x, y))) out.push(x); return out; }
      case 'slice': return list(a[0]).slice(a[1] == null ? 0 : a[1], a[2] == null ? undefined : a[2]);
      case 'without': { const rem = list(a[1]); return list(a[0]).filter(x => !rem.some(y => X.eq(x, y))); }
      case 'ofType': { const ts = list(a[1]); return list(a[0]).filter(c => isCard(c) && st.cards[c] && ts.includes(st.cards[c].t)); }
      case 'typeOf': return isCard(a[0]) && st.cards[a[0]] ? st.cards[a[0]].t : null;
      case 'owner': return isCard(a[0]) && st.cards[a[0]] ? st.cards[a[0]].o : null;
      case 'zoneOf': return isCard(a[0]) && st.cards[a[0]] ? st.cards[a[0]].z : null;
      case 'isCard': return isCard(a[0]);
      case 'isSpace': return isSpace(a[0]) && !!(I.board && I.board.spaces[a[0]]);
      case 'isPiece': return isPiece(a[0]);
      case 'spaces': { const B = A.board(); const L = B.list.filter(s => !B.spaces[s].tags.void); return a[0] ? L.filter(s => X.truthy(fcall(a[0], s))) : L; }
      case 'space': { const B = A.board(); const id = a.length >= 2 ? '#' + X.num(a[0]) + ',' + X.num(a[1]) : (isSpace(a[0]) ? a[0] : '#' + a[0]); return B.spaces[id] ? id : null; }
      case 'neighbors': case 'adjacent': if (f === 'adjacent' && a.length === 2) return neighborsOf(A.board(), a[0]).includes(a[1]); return neighborsOf(A.board(), a[0]);
      case 'distance': return distanceOf(A.board(), a[0], a[1]);
      case 'blocked': return A.blocked(a[0]);
      case 'piecesAt': return A.piecesAt(a[0]);
      case 'pieceAt': return A.piecesAt(a[0])[0] || null;
      case 'spaceOf': return isPiece(a[0]) && st.pieces[a[0]] ? st.pieces[a[0]].at : null;
      case 'pieces': { const L = Object.keys(st.pieces); return a[0] ? L.filter(p => X.truthy(fcall(a[0], p))) : L; }
      case 'onBoard': { const L = Object.keys(st.pieces).filter(p => st.pieces[p].at != null); return a[0] ? L.filter(p => X.truthy(fcall(a[0], p))) : L; }
      case 'piecesOf': { const pl = a[0] == null ? A.me(cid) : a[0]; return Object.keys(st.pieces).filter(p => st.pieces[p].o === pl && (a[1] == null || st.pieces[p].t === a[1])); }
      case 'reach': { // spaces reachable from a in up to n steps; pass(space) decides which spaces can be entered
        const B = A.board(), from = a[0], n = X.num(a[1]), pass = a[2];
        const ok = s => pass ? X.truthy(fcall(pass, s)) : !A.blocked(s) && !A.hiddenSpace(s) && A.piecesAt(s).length === 0;
        const seen = { [from]: 0 }, qu = [from], out = [];
        while (qu.length) { const s = qu.shift(); if (seen[s] >= n) continue; for (const t of neighborsOf(B, s)) { if (t in seen || !ok(t)) continue; seen[t] = seen[s] + 1; out.push(t); qu.push(t); } }
        return out;
      }
      case 'ray': { // spaces in a straight line from a (not a itself) going dx,dy — until the board edge, or n spaces
        const B = A.board(), S = B.spaces[a[0]]; if (!S || B.type === 'graph') return [];
        const dx = X.num(a[1]), dy = X.num(a[2]), n = a[3] == null ? 99 : X.num(a[3]), out = [];
        if (!dx && !dy) return out;
        for (let k = 1; k <= n; k++) { const id = '#' + (S.x + dx * k) + ',' + (S.y + dy * k); if (!B.spaces[id]) break; out.push(id); }
        return out;
      }
      case 'dirs': // the directions on a grid: 4 (orthogonal) or 8 with dirs(true)
        return a[0] ? [[1, 0], [-1, 0], [0, 1], [0, -1], [1, 1], [1, -1], [-1, 1], [-1, -1]] : [[1, 0], [-1, 0], [0, 1], [0, -1]];
      case 'path': { // shortest list of spaces from a to b (both included) through spaces where pass(s) is true; null if none
        const B = A.board(), from = a[0], to = a[1], pass = a[2];
        if (!B.spaces[from] || !B.spaces[to]) return null;
        if (from === to) return [from];
        const ok = s => s === to || (pass ? X.truthy(fcall(pass, s)) : !A.blocked(s));
        const prev = { [from]: null }, qu = [from];
        while (qu.length) {
          const s = qu.shift();
          for (const t of neighborsOf(B, s)) {
            if (t in prev || !ok(t)) continue;
            prev[t] = s;
            if (t === to) { const out = [t]; let x = s; while (x != null) { out.unshift(x); x = prev[x]; } return out; }
            qu.push(t);
          }
        }
        return null;
      }
      case 'connected': { // is there a way from a to b through spaces where pass(s) is true (e.g. your claimed routes)
        const B = A.board(), from = a[0], to = a[1], pass = a[2];
        if (!B.spaces[from] || !B.spaces[to]) return false;
        const ok = s => s === to || (pass ? X.truthy(fcall(pass, s)) : !A.blocked(s));
        const seen = { [from]: 1 }, qu = [from];
        while (qu.length) { const s = qu.shift(); if (s === to) return true; for (const t of neighborsOf(B, s)) if (!seen[t] && ok(t)) { seen[t] = 1; qu.push(t); } }
        return false;
      }
      case 'towards': { // the next space on the shortest way from a to b (for monsters chasing heroes); null if no way
        const B = A.board(), from = a[0], to = a[1], pass = a[2];
        if (!B.spaces[from] || !B.spaces[to] || from === to) return null;
        const ok = s => s === to || (pass ? X.truthy(fcall(pass, s)) : !A.blocked(s) && A.piecesAt(s).length === 0);
        const prev = { [from]: null }, qu = [from];
        while (qu.length) {
          const s = qu.shift();
          for (const t of neighborsOf(B, s)) {
            if (t in prev || !ok(t)) continue;
            prev[t] = s;
            if (t === to) { let x = t; while (prev[x] !== from) x = prev[x]; return x === to ? null : x; }
            qu.push(t);
          }
        }
        return null;
      }
      case 'los': case 'lineOfSight': { // straight line between two spaces not blocked by walls or pieces in between
        const B = A.board(), s1 = B.spaces[a[0]], s2 = B.spaces[a[1]]; if (!s1 || !s2) return false;
        const block = s => a[2] ? X.truthy(fcall(a[2], s)) : (A.blocked(s) || A.piecesAt(s).length > 0);
        if (B.type === 'graph') return distanceOf(B, a[0], a[1]) <= 1;
        const pos = S => B.type === 'hex' ? [S.x + (S.y & 1) * 0.5, S.y * 0.866] : [S.x, S.y];
        const p = pos(s1), q = pos(s2), steps = Math.max(1, Math.ceil(Math.hypot(q[0] - p[0], q[1] - p[1]) * 4));
        for (let k = 1; k < steps; k++) {
          const t = k / steps, X0 = p[0] + (q[0] - p[0]) * t, Y0 = p[1] + (q[1] - p[1]) * t;
          let id;
          if (B.type === 'hex') { const yy = Math.round(Y0 / 0.866); id = '#' + Math.round(X0 - (yy & 1) * 0.5) + ',' + yy; }
          else id = '#' + Math.round(X0) + ',' + Math.round(Y0);
          // exact corner touches count as clear
          if (B.type === 'grid' && (Math.abs(X0 - Math.round(X0)) === 0.5 || Math.abs(Y0 - Math.round(Y0)) === 0.5)) continue;
          if (id === a[0] || id === a[1] || !B.spaces[id]) continue;
          if (block(id)) return false;
        }
        return true;
      }
      case 'name': return isCard(a[0]) && st.cards[a[0]] ? txt(I.cards[st.cards[a[0]].t].name, 'en') : typeof a[0] === 'number' && st.players[a[0]] ? st.players[a[0]].name : String(a[0]);
      case 'pv': { const P = st.players[a[0]]; if (!P) return null; const v = P.vars[a[1]]; return v === undefined ? null : v; }
      case 'gv': { const v = st.vars[a[0]]; return v === undefined ? null : v; }
      case 'prop': return A.env(cid).member(a[0], a[1]);
      case 'rand': return Math.floor(rng(st) * Math.max(1, X.num(a[0])));
      case 'abs': return Math.abs(X.num(a[0]));
      case 'floor': return Math.floor(X.num(a[0]));
      case 'ceil': return Math.ceil(X.num(a[0]));
      case 'round': return Math.round(X.num(a[0]));
      case 'str': return a[0] == null ? '' : String(a[0]);
      case 'num': return X.num(a[0]);
      case 'not': return !X.truthy(a[0]);
      case 'if': return X.truthy(a[0]) ? a[1] : a[2];
      case 'countOf': return list(a[0]).filter(x => X.eq(x, a[1])).length;   // countOf(roll, 6)
      case 'groups': { const m = {}; for (const x of list(a[0])) { const k = String(fnOrId(a[1], x)); m[k] = (m[k] || 0) + 1; } return Object.values(m).sort((p, q) => q - p); } // sizes of equal groups
      case 'keys': return a[0] && typeof a[0] === 'object' ? Object.keys(a[0]) : [];
      case 'values': return a[0] && typeof a[0] === 'object' ? Object.values(a[0]) : [];
      case 'get': return a[0] && typeof a[0] === 'object' ? (a[0][a[1]] === undefined ? null : a[0][a[1]]) : null;
    }
    if (BGS.fn[f]) return BGS.fn[f](A, ...a);
    throw new Error("Unknown function '" + f + "'");
  }

  /* ---------- running ---------- */
  function step(def, st) {
    if (st.over || st.err) return st;
    const A = api(def, st);
    try {
      let guard = 0;
      while (!st.pending && !st.over) {
        if (++guard > MAX_OPS) throw new Error('The rules ran ' + MAX_OPS + ' steps without stopping — probably an endless loop');
        if (!st.stack.length) { advance(def, st, A); continue; }
        const fr = st.stack[st.stack.length - 1];
        const ops = at(def, fr.p);
        if (fr.i >= ops.length) { finishFrame(def, st, A, fr); continue; }
        const op = ops[fr.i], path = fr.p + '.' + fr.i;
        fr.i++;
        st.ops++;
        exec(def, st, A, op, path, fr);
      }
    } catch (e) {
      st.err = (e && e.message) || String(e);
      st.errAt = st.lastPath || '';
    }
    return st;
  }

  function push(st, p, c, extra) { const f = Object.assign({ p, i: 0, c }, extra || {}); st.stack.push(f); return f; }
  function finishFrame(def, st, A, fr) {
    if (st.onFrameEnd && fr.card) { try { st.onFrameEnd(fr); } catch (e) { } } // tests: a card's effect has finished
    // "forceTarget" lasts until the next card's effect has finished
    if (fr.fx && fr.own && !fr.react && fr.card && fr.card !== st.forceBy && st.vars.forceTarget != null && !fr.each && !fr.loop) { st.vars.forceTarget = null; st.forceBy = null; }
    if (fr.each) {
      fr.each.k++;
      if (fr.each.k < fr.each.list.length) { st.ctxs[fr.c].v[fr.each.as] = fr.each.list[fr.each.k]; fr.i = 0; return; }
    }
    if (fr.loop) {
      fr.loop.n++;
      if (fr.loop.n > 10000) throw new Error('repeat ran more than 10000 times');
      const go = fr.loop.times != null ? fr.loop.n < fr.loop.times : X.truthy(A.eval(fr.loop.cond, fr.c));
      if (go) { if (fr.loop.as) st.ctxs[fr.c].v[fr.loop.as] = fr.loop.n; fr.i = 0; return; }
    }
    st.stack.pop();
    if (fr.own) delete st.ctxs[fr.c];
  }

  function advance(def, st, A) {
    const R = def.round;
    switch (st.flow) {
      case 'start':
        st.flow = 'roundStart';
        if (def.setup) push(st, 'setup', A.newCtx(null, { me: st.turnPlayer }), { own: 1 });
        return;
      case 'roundStart':
        st.flow = 'turnStart';
        if (st.vars.forceTarget != null) { st.vars.forceTarget = null; st.forceBy = null; }
        if (R) {
          st.round++;
          A.event({ k: 'round', n: st.round });
          if (R.setup) push(st, 'round.setup', A.newCtx(null, { me: st.next != null ? st.next : st.turnPlayer }), { own: 1 });
        }
        return;
      case 'turnStart': {
        if (st.onTurnStart) { const f = st.onTurnStart; st.onTurnStart = null; try { f(); } catch (e) { } } // tests: the set-up is done, the first turn starts now
        let p = st.next != null ? st.next : st.turnPlayer;
        st.next = null;
        if (p == null || p < 0 || p >= st.players.length) p = 0;
        if (st.players[p].out) p = A.nextOf(p, 1);
        if (p == null) throw new Error('No active players left — add an end condition for this case');
        st.turnPlayer = p; st.turnNo++;
        A.event({ k: 'turn', p });
        st.flow = 'turnEnd';
        push(st, 'turn', A.newCtx(null, { me: p }), { own: 1, turn: 1 });
        return;
      }
      case 'turnEnd':
        if (checkEnd(def, st, A)) return;
        if (R && R.end && X.truthy(A.eval(R.end, tmpCtx(st, A)))) { st.flow = 'roundEnd'; return; }
        if (st.next == null) st.next = A.nextOf(st.turnPlayer, dirOf(def, st));
        st.flow = 'turnStart';
        return;
      case 'roundEnd':
        st.flow = 'roundCheck';
        if (R && R.after) push(st, 'round.after', A.newCtx(null, { me: st.turnPlayer }), { own: 1 });
        return;
      case 'roundCheck':
        if (checkEnd(def, st, A)) return;
        st.flow = 'roundStart';
        return;
    }
    throw new Error('Bad flow state ' + st.flow);
  }
  // play direction: a game variable "direction" (1 or -1, can change, e.g. Uno's Reverse) or the fixed "direction" of the game
  function dirOf(def, st) { const v = st.vars && st.vars.direction; if (v === -1 || v === 1) return v; return def.direction === -1 ? -1 : 1; }
  function tmpCtx(st, A) { // a throwaway context where me = turn player
    if (!st.ctxs[0]) st.ctxs[0] = { p: null, v: {} };
    st.ctxs[0].v = { me: st.turnPlayer };
    return 0;
  }
  function checkEnd(def, st, A) {
    const E = def.end;
    if (E && E.when && X.truthy(A.eval(E.when, tmpCtx(st, A)))) {
      const w = E.winners ? A.eval(E.winners, tmpCtx(st, A)) : [];
      gameOver(st, A, w);
      return true;
    }
    if (!A.active().length) { gameOver(st, A, []); return true; }
    return false;
  }
  function gameOver(st, A, w) {
    st.over = true; st.winners = toList(w).filter(x => typeof x === 'number');
    st.stack = []; st.pending = null;
    A.event({ k: 'over', w: st.winners });
  }

  function exec(def, st, A, op, path, fr) {
    st.lastPath = path;
    if (st.cov) st.cov[path] = (st.cov[path] || 0) + 1; // tests: which parts of the rules ever ran
    const c = fr.c;
    const E = src => A.eval(src, c);
    const owner = (v, dflt) => v === undefined ? dflt : E(v);
    switch (op.op) {
      case 'shuffle': { const z = A.zoneList(op.zone, owner(op.of, A.me(c))); shuffleArr(st, z); A.event({ k: 'shuffle', z: op.zone }); return; }
      case 'move': return doMove(def, st, A, op, c);
      case 'deal': {
        const who = op.players === undefined ? A.active() : toList(E(op.players));
        const n = X.num(op.count === undefined ? 1 : E(op.count));
        for (let k = 0; k < n; k++) for (const p of who) doMove(def, st, A, { from: op.from, to: op.to, toOf: p, count: 1, fromOf: op.fromOf, quiet: true }, c, p);
        A.event({ k: 'deal', from: op.from, to: op.to, n });
        return;
      }
      case 'set': case 'add': {
        let val = E(op.value === undefined ? (op.op === 'add' ? 1 : null) : op.value);
        const apply = (obj, key) => {
          let v = op.op === 'add' ? X.num(obj[key]) + X.num(val) : clone(val);
          if (op.min !== undefined) v = Math.max(X.num(E(op.min)), v);
          if (op.max !== undefined) v = Math.min(X.num(E(op.max)), v);
          obj[key] = v;
        };
        if (op.pvar) { for (const p of toList(op.of === undefined ? A.me(c) : E(op.of))) { const P = st.players[p]; if (!P) throw new Error('set pvar: not a player: ' + p); apply(P.vars, op.pvar); } }
        else if (op.var) {
          // "forceTarget": the next card played must choose this player when it chooses players (the Sycophant)
          if (op.var === 'forceTarget') { let f = null; for (let k = st.stack.length - 1; k >= 0; k--) if (st.stack[k].fx && st.stack[k].card) { f = st.stack[k].card; break; } st.forceBy = f; }
          if (op.key !== undefined) { const o = st.vars[op.var] && typeof st.vars[op.var] === 'object' ? st.vars[op.var] : (st.vars[op.var] = {}); apply(o, String(E(op.key))); } else apply(st.vars, op.var); }
        else if (op.local || op.name) { const n = op.local || op.name; const r = A.ctxVar(c, n); const holder = r.ok ? r.c.v : st.ctxs[c].v; apply(holder, n); }
        else if (op.card) { for (const id of toList(E(op.card))) { const C = st.cards[id]; if (!C) throw new Error('set card: not a card'); C.v = C.v || {}; apply(C.v, op.prop); } }
        else if (op.space) { for (const id of toList(E(op.space))) { if (!isSpace(id) || !A.board().spaces[id]) throw new Error('set space: not a space: ' + id); st.sv[id] = st.sv[id] || {}; apply(st.sv[id], op.prop); } A.event({ k: 'board' }); }
        else if (op.piece) {
          for (const id of toList(E(op.piece))) {
            const P = st.pieces[id]; if (!P) throw new Error('set piece: not a piece: ' + id);
            P.v = P.v || {};
            const D = A.I.pieces[P.t];
            if (!(op.prop in P.v) && D && D.props && op.prop in D.props) P.v[op.prop] = clone(D.props[op.prop]); // start from the printed value
            apply(P.v, op.prop);
          }
        }
        else throw new Error(op.op + ' needs var, pvar, local or card');
        return;
      }
      case 'let': st.ctxs[c].v[op.name] = E(op.value); return;
      case 'if': {
        const branch = X.truthy(E(op.cond)) ? 'then' : 'else';
        if (op[branch]) push(st, path + '.' + branch, c);
        return;
      }
      case 'switch': {
        const v = String(E(op.on));
        if (op.cases && op.cases[v]) push(st, path + '.cases.' + v, c);
        else if (op.default) push(st, path + '.default', c);
        return;
      }
      case 'forEach': {
        const list = toList(E(op.list !== undefined ? op.list : op.players));
        if (!list.length) return;
        const nc = A.newCtx(c, {}); const as = op.as || 'it';
        st.ctxs[nc].v[as] = list[0];
        push(st, path + '.do', nc, { own: 1, each: { list, k: 0, as } });
        return;
      }
      case 'repeat': {
        const times = op.times !== undefined ? X.num(E(op.times)) : null;
        if (times != null ? times <= 0 : !X.truthy(E(op.while))) return;
        const nc = A.newCtx(c, {}); if (op.as) st.ctxs[nc].v[op.as] = 0;
        push(st, path + '.do', nc, { own: 1, loop: { n: 0, times, cond: op.while, as: op.as } });
        return;
      }
      case 'call': {
        if (!def.procs || !def.procs[op.proc]) throw new Error("Unknown proc '" + op.proc + "'");
        const vars = { me: op.me !== undefined ? E(op.me) : A.me(c) };
        if (op.args) for (const k in op.args) vars[k] = E(op.args[k]);
        push(st, 'procs.' + op.proc, A.newCtx(null, vars), { own: 1 });
        return;
      }
      case 'trigger': {
        const ev = op.event || 'onPlay';
        for (const id of toList(E(op.card)).reverse()) {
          const C = st.cards[id]; if (!C) continue;
          const D = A.I.cards[C.t];
          if (ev === 'onPlay') { st.stats = st.stats || {}; st.stats[C.t] = (st.stats[C.t] || 0) + 1; } // play-test report: how often each card is played
          if (!D[ev]) continue;
          const vars = { me: op.by !== undefined ? E(op.by) : A.me(c), card: id };
          if (op.args) for (const k in op.args) vars[k] = E(op.args[k]);
          push(st, 'cards.' + D.__i + '.' + ev, A.newCtx(null, vars), { own: 1, fx: 1, card: id });
        }
        return;
      }
      case 'choose': return doChoose(def, st, A, op, path, c);
      case 'place': case 'movePiece': {
        let pc = E(op.piece);
        const to = op.op === 'place' ? E(op.at !== undefined ? op.at : op.to) : E(op.to);
        if (to != null && (!isSpace(to) || !A.board().spaces[to])) throw new Error(op.op + ': not a space: ' + to);
        if (!isPiece(pc)) { // a piece type: take a free one of that type
          const owner = op.owner !== undefined ? E(op.owner) : undefined;
          pc = Object.keys(st.pieces).find(id => st.pieces[id].t === pc && st.pieces[id].at == null && (owner === undefined || st.pieces[id].o === owner));
          if (!pc) throw new Error(op.op + ': no free piece of type ' + E(op.piece));
        }
        const P = st.pieces[pc]; if (!P) throw new Error(op.op + ': not a piece');
        const from = P.at; P.at = to;
        if (op.owner !== undefined) P.o = X.num(E(op.owner));
        if (op.as) A.setLocal(c, op.as, pc);
        A.event({ k: 'piece', id: pc, from, to });
        return;
      }
      case 'removePiece': for (const pc of toList(E(op.piece))) { const P = st.pieces[pc]; if (!P) continue; A.event({ k: 'piece', id: pc, from: P.at, to: null }); P.at = null; } return;
      case 'roll': {
        const n = X.num(op.dice === undefined ? 1 : E(op.dice));
        const faces = op.faces ? E(op.faces) : null, sides = X.num(op.sides === undefined ? 6 : E(op.sides));
        const r = []; for (let k = 0; k < n; k++) r.push(faces ? faces[Math.floor(rng(st) * faces.length)] : 1 + Math.floor(rng(st) * sides));
        st.ctxs[c].v[op.as || 'roll'] = r;
        if (op.var) st.vars[op.var] = r;
        A.event({ k: 'roll', p: A.me(c), r });
        return;
      }
      case 'reveal': {
        const cards = toList(E(op.cards)).filter(id => isCard(id) && st.cards[id]);
        const to = op.to === undefined ? null : toList(E(op.to));
        A.event({ k: 'reveal', p: A.me(c), cards: cards.map(id => ({ id, t: st.cards[id].t })), to, text: op.text ? fillText(A, op.text, c) : null });
        return;
      }
      case 'log': { const f = fillText(A, op.text, c); A.log(f.x, f.a, op.to === undefined ? null : E(op.to)); return; }
      case 'eliminate': {
        for (const p of toList(E(op.player === undefined ? 'me' : op.player))) {
          if (!st.players[p] || st.players[p].out) continue;
          st.players[p].out = true; A.event({ k: 'out', p });
          // "onOut": cards in front of the player who is knocked out react (e.g. the Constable gives a token)
          const ids = [];
          for (const Z of def.zones || []) {
            if (Z.scope !== 'player') continue;
            for (const id of st.zones[Z.id + '/' + p] || []) { const C = st.cards[id]; if (C && A.I.cards[C.t] && A.I.cards[C.t].onOut) ids.push(id); }
          }
          for (const id of ids.reverse()) {
            const D = A.I.cards[st.cards[id].t];
            push(st, 'cards.' + D.__i + '.onOut', A.newCtx(null, { me: p, card: id }), { own: 1, fx: 1, react: 1, card: id });
          }
        }
        return;
      }
      case 'revive': for (const p of toList(E(op.player === undefined ? 'players()' : op.player))) if (st.players[p]) st.players[p].out = false; return;
      case 'win': { const w = E(op.players === undefined ? 'me' : op.players); if (op.text) { const f = fillText(A, op.text, c); A.log(f.x, f.a); } gameOver(st, A, w); return; }
      case 'cancel': { // stops the card effect that is running (from a reaction: the effect that chose this player)
        let inReact = false;
        while (st.stack.length) {
          const f = st.stack.pop(); if (f.own) delete st.ctxs[f.c];
          if (f.react && !inReact) { inReact = true; continue; }
          if (f.fx && !f.react) break;
          if (f.turn) { st.stack.push(f); break; } // never leave the turn
        }
        return;
      }
      case 'endTurn': { while (st.stack.length) { const f = st.stack.pop(); if (f.own) delete st.ctxs[f.c]; if (f.turn) break; } return; }
      case 'endRound': {
        if (op.winners !== undefined) A.event({ k: 'roundWin', w: toList(E(op.winners)) });
        while (st.stack.length) { const f = st.stack.pop(); if (f.own) delete st.ctxs[f.c]; }
        st.flow = 'roundEnd'; return;
      }
      case 'nextPlayer': { const p = E(op.player); st.next = p == null ? null : X.num(p); return; }
      case 'extraTurn': st.next = A.me(c); return;
      case 'setTurnPlayer': st.turnPlayer = X.num(E(op.player)); return;
      case 'sound': A.event({ k: 'sfx', n: op.name }); return;
      case 'pause': A.event({ k: 'pause', ms: op.ms || 800 }); return;
      case 'error': throw new Error(txt(op.text, 'en'));
    }
    if (BGS.op[op.op]) { const r = BGS.op[op.op](A, op, c, path); if (r === 'pause') return; return; }
    throw new Error("Unknown op '" + op.op + "'");
  }

  // one log line as plain English text (for tests, failure reports and the AI)
  function logText(def, st, e) {
    const I = info(def);
    const name = (o, id) => { const D = o[id]; return D ? txt(D.name, 'en') || id : id; };
    const show = (k, v) => {
      const l = Array.isArray(v) ? v : [v];
      if (k === 'p') return l.map(i => st.players[i] ? st.players[i].name : String(i)).join(', ');
      if (k === 'c') return l.map(t => name(I.cards, t)).join(', ');
      if (k === 'pc') return l.map(t => name(I.pieces, t)).join(', ');
      if (k === 's') return l.map(x => { const S = I.board && I.board.spaces[x]; return S && S.name != null ? txt(S.name, 'en') : String(x).replace(/^#/, ''); }).join(', ');
      if (v == null) return '–';
      return typeof v === 'object' ? JSON.stringify(v) : String(v);
    };
    const t = typeof e.x === 'string' ? e.x : (e.x && (e.x.en || Object.values(e.x)[0])) || '';
    return t.replace(/\{([^{}]+)\}/g, (m, inner) => { const a = e.a && e.a[inner]; return a ? show(a.k, a.v) : m; });
  }
  function fillText(A, text, cid) {
    // text: "string" or {en:..., el:...}; placeholders {expr}, {p:expr} player, {c:expr} card(s)
    const sample = typeof text === 'string' ? text : (text.en || Object.values(text)[0] || '');
    const args = {};
    sample.replace(/\{([^{}]+)\}/g, (m, inner) => {
      if (inner in args) return m;
      let kind = '', src = inner;
      const mm = /^(pc|p|c|s|n):(.*)$/.exec(inner); if (mm) { kind = mm[1]; src = mm[2]; }
      let v = A.eval(src, cid);
      if (!kind) kind = isCard(v) || (Array.isArray(v) && v.length && isCard(v[0])) ? 'c' : isPiece(v) || (Array.isArray(v) && v.length && isPiece(v[0])) ? 'pc' : isSpace(v) ? 's' : (src.trim() === 'me' || src.trim() === 'turnPlayer') ? 'p' : 'v';
      if (kind === 'c') v = toList(v).filter(id => isCard(id) && A.st.cards[id]).map(id => A.st.cards[id].t);
      if (kind === 'pc') v = toList(v).filter(isPiece).map(id => A.st.pieces[id].t);
      if (kind === 'p') v = toList(v);
      args[inner] = { k: kind, v };
      return m;
    });
    return { x: text, a: args };
  }

  function doMove(def, st, A, op, c, defaultOwner) {
    const E = src => A.eval(src, c);
    const I = A.I;
    const meP = A.me(c);
    let moved = [];
    const toOwner = op.toOf !== undefined ? (typeof op.toOf === 'number' ? op.toOf : E(op.toOf)) : (I.zones[op.to] && I.zones[op.to].scope === 'player' ? (defaultOwner != null ? defaultOwner : meP) : -1);
    const dest = st.zones[zkey(def, op.to, toOwner)];
    if (op.cards !== undefined) {
      moved = toList(E(op.cards)).filter(isCard);
      for (const id of moved) { const C = st.cards[id]; const src = st.zones[C.o >= 0 && I.zones[C.z].scope === 'player' ? C.z + '/' + C.o : C.z]; const k = src.indexOf(id); if (k >= 0) src.splice(k, 1); }
    } else {
      const fromOwner = op.fromOf !== undefined ? (typeof op.fromOf === 'number' ? op.fromOf : E(op.fromOf)) : (I.zones[op.from] && I.zones[op.from].scope === 'player' ? meP : -1);
      const src = st.zones[zkey(def, op.from, fromOwner)];
      const pick = op.pick || 'top';
      let n = pick === 'all' ? Infinity : X.num(op.count === undefined ? 1 : E(op.count));
      while (n > 0) {
        if (!src.length) {
          const Z = I.zones[op.from];
          if (Z && Z.refillFrom && I.zones[Z.refillFrom] && I.zones[Z.refillFrom].scope !== 'player') {
            const r = st.zones[Z.refillFrom]; const keep = Z.refillKeepTop ? r.splice(r.length - 1, 1) : [];
            while (r.length) { const id = r.pop(); st.cards[id].z = op.from; src.push(id); }
            r.push(...keep); shuffleArr(st, src); A.event({ k: 'shuffle', z: op.from });
          }
          if (!src.length) break;
        }
        let k = pick === 'bottom' ? 0 : pick === 'random' ? Math.floor(rng(st) * src.length) : src.length - 1;
        moved.push(src.splice(k, 1)[0]); n--;
      }
    }
    for (const id of moved) {
      const C = st.cards[id]; C.z = op.to; C.o = I.zones[op.to].scope === 'player' ? toOwner : -1;
      if (op.at === 'bottom') dest.unshift(id); else dest.push(id);
      if (op.reset !== false && C.v && I.zones[op.to].reset) delete C.v;
    }
    if (op.as) A.setLocal(c, op.as, moved.length === 1 && op.cards === undefined && (op.count === undefined || X.num(E(op.count)) === 1) ? moved[0] : moved);
    if (!op.quiet && moved.length) A.event({ k: 'move', from: op.from, to: op.to, o: toOwner, n: moved.length, cards: moved.map(id => ({ id, t: st.cards[id].t })) });
    return moved;
  }

  /* ---------- choices ---------- */
  function buildChoice(def, st, A, op, c, chooser) {
    const E = (src, it) => A.eval(src, c, it === undefined ? null : { it });
    const kind = op.kind || (op.options ? 'option' : op.from || op.cards ? 'card' : 'player');
    let vals = [], disp = [];
    if (kind === 'card' || kind === 'cards') {
      let L;
      if (op.list !== undefined || op.cards !== undefined) L = toList(E(op.list !== undefined ? op.list : op.cards));
      else { const Z = A.I.zones[op.from]; const o = op.of !== undefined ? E(op.of) : (Z && Z.scope === 'player' ? chooser : -1); L = A.zoneList(op.from, o).slice(); }
      if (op.filter) L = L.filter(id => X.truthy(E(op.filter, id)));
      // a "card" choice over plain values (e.g. numbers to name) is a value choice; stray non-cards are dropped
      // "cards" over plain values = pick several values (e.g. which dice to keep)
      if (L.length && !L.some(isCard)) {
        vals = L; disp = L.map(v => ({ label: op.labels && op.labels[v] != null ? op.labels[v] : String(v), v }));
        return { kind: kind === 'card' ? 'value' : 'cards', vals, disp };
      }
      L = L.filter(id => isCard(id) && st.cards[id]);
      vals = L;
      disp = L.map(id => op.blind ? { blind: 1 } : { id, t: st.cards[id].t });
    } else if (kind === 'players') { // several players (e.g. a team for a mission): answered like "cards", gives a list
      let L = op.list !== undefined ? toList(E(op.list)) : A.active();
      if (op.filter) L = L.filter(p => X.truthy(E(op.filter, p)));
      const T = targetRules(st, A, L, chooser, op, true);
      return { kind: 'cards', vals: T.L, disp: T.L.map(p => ({ p })), must: T.must };
    } else if (kind === 'player') {
      let L = op.list !== undefined ? toList(E(op.list)) : A.active().filter(p => p !== chooser);
      if (op.filter) L = L.filter(p => X.truthy(E(op.filter, p)));
      L = targetRules(st, A, L, chooser, op, false).L;
      vals = L; disp = L.map(p => ({ p }));
    } else if (kind === 'option' || kind === 'action') {
      (op.options || []).forEach((o, k) => {
        if (o.if !== undefined && !X.truthy(A.eval(o.if, c))) return;
        vals.push(k); disp.push({ label: o.label || o.id, oid: o.id, img: o.image });
      });
    } else if (kind === 'space') {
      let L = op.list !== undefined ? toList(E(op.list)) : A.board().list.filter(s => !A.board().spaces[s].tags.void);
      if (op.filter) L = L.filter(s => X.truthy(E(op.filter, s)));
      vals = L; disp = L.map(s => ({ s }));
    } else if (kind === 'piece') {
      let L = op.list !== undefined ? toList(E(op.list)) : Object.keys(st.pieces).filter(p => st.pieces[p].o === chooser && st.pieces[p].at != null);
      if (op.filter) L = L.filter(p => X.truthy(E(op.filter, p)));
      vals = L; disp = L.map(p => ({ pc: p, t: null }));
    } else if (kind === 'type') {
      let L = toList(E(op.list !== undefined ? op.list : 'null'));
      if (op.list === undefined) L = (def.cards || []).map(c => c.id);
      if (op.filter) L = L.filter(t => X.truthy(E(op.filter, t)));
      vals = L; disp = L.map(t => ({ t }));
    } else if (kind === 'value') {
      const L = toList(E(op.list)); const filt = op.filter ? L.filter(v => X.truthy(E(op.filter, v))) : L;
      vals = filt; disp = filt.map(v => ({ label: op.labels && op.labels[v] != null ? op.labels[v] : String(v), v }));
    } else if (kind === 'number') {
      const lo = X.num(E(op.min === undefined ? 0 : op.min)), hi = X.num(E(op.max === undefined ? 10 : op.max));
      for (let v = lo; v <= hi; v++) vals.push(v);
      disp = vals.map(v => ({ n: v }));
    } else throw new Error("Unknown choice kind '" + kind + "'");
    return { kind, vals, disp };
  }

  /* Players chosen by a card's effect: never players who are out of the round; never players protected by another
     card ("protected" player value, e.g. the Handmaid), except the chooser; and when a card set "forceTarget" (e.g. the
     Sycophant), the next card that chooses players must choose that player. "anyone": true turns this off. */
  function targetRules(st, A, L, chooser, op, several) {
    if (op.anyone) return { L, must: null };
    let fx = null;
    for (let k = st.stack.length - 1; k >= 0; k--) if (st.stack[k].fx && st.stack[k].card) { fx = st.stack[k]; break; }
    if (!fx) return { L, must: null };
    L = L.filter(p => typeof p !== 'number' || !st.players[p] || !st.players[p].out);
    if (A.I.pvars.protected) L = L.filter(p => typeof p !== 'number' || p === chooser || !st.players[p] || !X.truthy(st.players[p].vars.protected));
    const f = st.vars.forceTarget;
    if (f != null && fx.card !== st.forceBy && L.includes(f)) {
      if (!several) return { L: [f], must: null };
      return { L, must: f };
    }
    return { L, must: null };
  }

  function doChoose(def, st, A, op, path, c) {
    const E = src => A.eval(src, c);
    const who = op.players !== undefined ? toList(E(op.players)) : [op.player === undefined ? A.me(c) : E(op.player)];
    const as = op.as || 'choice';
    const multi = op.players !== undefined;
    st.pn = (st.pn || 0) + 1;
    const P = { path, c, as, multi, kind: null, who: [], per: {}, ans: {}, n: st.pn };
    for (const p of who) {
      if (st.players[p] == null) throw new Error('choose: not a player: ' + p);
      const ch = buildChoice(def, st, A, op, c, p);
      P.kind = ch.kind;
      const min = ch.kind === 'cards' ? X.num(E(op.min === undefined ? 1 : op.min)) : 1;
      const max = ch.kind === 'cards' ? Math.min(ch.vals.length, X.num(E(op.max === undefined ? 1 : op.max))) : 1;
      const optional = !!(op.optional && X.truthy(E(op.optional)));
      if (!ch.vals.length || (ch.kind === 'cards' && ch.vals.length < min)) {
        // nothing to choose
        if (!optional && op.ifNone === undefined && op.required) throw new Error('choose: no options for ' + st.players[p].name + ' at ' + path);
        P.ans[p] = { v: ch.kind === 'cards' ? [] : null };
        continue;
      }
      if (op.auto !== false && !optional && ch.vals.length === 1 && ch.kind !== 'cards') { P.ans[p] = { v: ch.vals[0], auto: 1 }; continue; }
      if (op.auto !== false && !optional && ch.kind === 'cards' && ch.vals.length === min && min === max) { P.ans[p] = { v: ch.vals.slice(), auto: 1 }; continue; }
      P.who.push(p);
      P.per[p] = { vals: ch.vals, disp: ch.disp, min, max, optional, must: ch.must == null ? null : ch.must };
    }
    st.pending = P;
    if (!P.who.length) resolvePending(def, st, A);
  }

  function resolvePending(def, st, A) {
    const P = st.pending; st.pending = null;
    const ops = at(def, P.path.slice(0, P.path.lastIndexOf('.')));
    const op = ops[+P.path.slice(P.path.lastIndexOf('.') + 1)];
    const val = p => (P.ans[p] ? P.ans[p].v : null);
    const ctx = st.ctxs[P.c];
    if (P.multi) {
      // everybody chose at once: a map player -> answer; option/action answers become their ids, like a single choice
      const m = {};
      for (const p in P.ans) { let x = P.ans[p].v; if ((P.kind === 'option' || P.kind === 'action') && x != null && op.options && op.options[x] && op.options[x].id !== undefined) x = op.options[x].id; m[p] = x; }
      ctx.v[P.as] = m;
    }
    else { const p = Object.keys(P.ans)[0]; ctx.v[P.as] = p == null ? null : val(p); }
    if (P.multi) return; // action menus only for a single chooser
    const v = ctx.v[P.as];
    if (v == null && op.ifNone) { push(st, P.path + '.ifNone', P.c); return; }
    // reactions: cards the chosen player holds that answer being chosen ("onChosen"), e.g. an Assassin against a Guard.
    // They run before the rest of the choosing effect; their "cancel" op stops that effect.
    if (P.kind === 'player' && v != null && op.react !== false && typeof v === 'number' && st.players[v]) {
      const chooser = Number(Object.keys(P.ans)[0]);
      const ids = [];
      for (const Z of def.zones || []) {
        if (Z.scope !== 'player') continue;
        const show = Z.show || 'owner';
        if (show !== 'owner' && !(Z.react)) continue; // secret zones (the hand) react; others only with "react": true
        for (const id of st.zones[Z.id + '/' + v] || []) { const C = st.cards[id]; if (C && A.I.cards[C.t] && A.I.cards[C.t].onChosen) ids.push(id); }
      }
      const by = (function () { for (let k = st.stack.length - 1; k >= 0; k--) if (st.stack[k].card) return st.stack[k].card; return null; })();
      for (const id of ids.reverse()) {
        const D = A.I.cards[st.cards[id].t];
        push(st, 'cards.' + D.__i + '.onChosen', A.newCtx(null, { me: v, card: id, chooser, by }), { own: 1, react: 1, fx: 1, card: id });
      }
    }
    if (P.kind === 'action' && v != null) {
      const o = op.options[v];
      if (o && o.id) ctx.v[P.as] = o.id;
      if (o && o.do) push(st, P.path + '.options.' + v + '.do', P.c);
    } else if (P.kind === 'option' && v != null) {
      const o = op.options[v]; ctx.v[P.as] = o ? (o.id !== undefined ? o.id : v) : v;
      if (o && o.do) push(st, P.path + '.options.' + v + '.do', P.c);
    }
  }

  /* answer: index (single), array of indexes ('cards'), or -1 / null for "pass" when optional */
  function answer(def, st, seat, a) {
    const P = st.pending;
    if (!P || st.over) return 'nothing to answer';
    if (!P.who.includes(seat) || P.ans[seat]) return 'not your choice';
    const R = P.per[seat];
    let v;
    if (a == null || a === -1) { if (!R.optional) return 'a choice is required'; v = P.kind === 'cards' ? [] : null; }
    else if (P.kind === 'cards') {
      if (!Array.isArray(a)) return 'expected a list';
      const s = new Set(a);
      if (s.size !== a.length || a.some(i => !Number.isInteger(i) || i < 0 || i >= R.vals.length)) return 'bad selection';
      if (a.length < R.min || a.length > R.max) return 'choose ' + (R.min === R.max ? R.min : R.min + '–' + R.max);
      v = a.map(i => R.vals[i]);
      if (R.must != null && !v.includes(R.must)) v = v.length ? v.slice(0, -1).concat([R.must]) : [R.must]; // the forced player is always among them
    } else {
      if (!Number.isInteger(a) || a < 0 || a >= R.vals.length) return 'bad choice';
      v = R.vals[a];
    }
    P.ans[seat] = { v };
    if (P.who.every(p => P.ans[p])) { const A = api(def, st); try { resolvePending(def, st, A); } catch (e) { st.err = e.message; } step(def, st); }
    return null;
  }

  /* ---------- views (what one seat may see) ---------- */
  function canSee(def, st, seat, zoneId, owner) {
    const Z = info(def).zones[zoneId];
    const show = Z.show || (Z.scope === 'player' ? 'owner' : 'count');
    if (show === 'all') return 'all';
    if (show === 'owner') return owner === seat ? 'all' : 'none';
    if (show === 'top') return 'top';
    return 'none';
  }
  function view(def, st, seat) {
    const I = info(def);
    const zv = (z, owner) => {
      const ids = st.zones[owner == null ? z : z + '/' + owner];
      const s = canSee(def, st, seat, z, owner);
      if (s === 'all') return { n: ids.length, cards: ids.map(id => cardView(st, id)) };
      if (s === 'top') return { n: ids.length, top: ids.length ? cardView(st, ids[ids.length - 1]) : null };
      return { n: ids.length };
    };
    const pv = (p) => { const o = {}; for (const k in st.players[p].vars) { const D = I.pvars[k]; if (D && D.hidden && p !== seat) continue; o[k] = st.players[p].vars[k]; } return o; };
    const v = {
      seat, turnPlayer: st.turnPlayer, round: st.round, turnNo: st.turnNo, over: st.over, winners: st.winners, err: st.err,
      vars: {}, shared: {},
      players: st.players.map((P, i) => {
        const zones = {};
        for (const Z of def.zones || []) if (Z.scope === 'player') zones[Z.id] = zv(Z.id, i);
        return { name: P.name, out: P.out, vars: pv(i), zones };
      }),
      log: st.log.filter(l => !l.to || l.to.includes(seat)).slice(-80),
      ev: st.ev.filter(e => !e.to || e.to.includes(seat)).map(e => {
        if (e.k === 'move' && e.cards) { const s = canSee(def, st, seat, e.to, e.o < 0 ? null : e.o); if (s !== 'all') return Object.assign({}, e, { cards: null }); }
        return e;
      }),
      seq: st.seq, pn: st.pn || 0
    };
    for (const k in st.vars) { const D = I.gvars[k]; if (D && D.hidden) continue; v.vars[k] = st.vars[k]; }
    if (st.pieces) {
      const A = api(def, st);
      const pcs = [];
      for (const id in st.pieces) {
        const P = st.pieces[id];
        if (P.at == null || (I.board && A.hiddenSpace(P.at))) continue; // pieces in unexplored areas stay secret
        const o = { id, t: P.t, at: P.at, o: P.o }; if (P.v) o.v = P.v; pcs.push(o);
      }
      v.board = { pieces: pcs, sv: st.sv };
    }
    for (const Z of def.zones || []) if (Z.scope !== 'player') v.shared[Z.id] = zv(Z.id, null);
    const P = st.pending;
    if (P) {
      v.waiting = P.who.filter(p => !P.ans[p]);
      if (P.per[seat] && !P.ans[seat]) {
        const op = (() => { const ops = at(def, P.path.slice(0, P.path.lastIndexOf('.'))); return ops[+P.path.slice(P.path.lastIndexOf('.') + 1)]; })();
        const R = P.per[seat];
        v.choice = { kind: P.kind, prompt: op.prompt ? fillTextView(def, st, op.prompt, P.c) : null, opts: R.disp, min: R.min, max: R.max, optional: R.optional, zone: op.from || null, of: op.of !== undefined ? safeEval(def, st, op.of, P.c) : null, passLabel: op.passLabel || null };
      }
    }
    return v;
  }
  function safeEval(def, st, src, c) { try { return api(def, st).eval(src, c); } catch (e) { return null; } }
  function fillTextView(def, st, text, c) { try { return fillText(api(def, st), text, c); } catch (e) { return { x: text, a: {} }; } }
  function cardView(st, id) { const C = st.cards[id]; const o = { id, t: C.t }; if (C.v) o.v = C.v; return o; }

  /* hidden card ids for determinization (bots must not cheat) */
  function hiddenFrom(def, st, seat) {
    const out = [];
    for (const key in st.zones) {
      const [z, o] = key.split('/'); const owner = o == null ? null : +o;
      const s = canSee(def, st, seat, z, owner);
      const ids = st.zones[key];
      if (s === 'all') continue;
      if (s === 'top') out.push(...ids.slice(0, -1)); else out.push(...ids);
    }
    return out;
  }

  BGS.Engine = { create, step, answer, view, info, txt, logText, isCard, isSpace, isPiece, hiddenFrom, api, clone, rng, shuffleArr, at, neighborsOf, distanceOf };
})(typeof window !== 'undefined' ? window : globalThis);
