/* Board Game Studio — sessions. The host owns the game state; everybody else gets a per-seat view.
   Same code for solo games (no transport), Internet and Wi-Fi lobbies. */
(function (G) {
  'use strict';
  const E = () => G.BGS.Engine, B = () => G.BGS.Bots;
  const LOST_MS = 9000, BOT_TAKEOVER_MS = 25000;
  const rid = n => Math.random().toString(36).slice(2, 2 + (n || 10));
  const store = {
    get(k) { try { return JSON.parse(localStorage.getItem(k) || 'null'); } catch (e) { return null; } },
    set(k, v) { try { if (v == null) localStorage.removeItem(k); else localStorage.setItem(k, JSON.stringify(v)); } catch (e) { } }
  };

  class Host {
    constructor(def, o) {
      this.def = def; this.o = o; this.isHost = true;
      this.key = 'bgs_' + def.id + (o.mode === 'solo' ? '_solo' : '_host');
      this.room = o.room || rid(8); this.mode = o.mode; this.name = o.lobbyName || o.me.name; this.pass = o.pass || '';
      this.me = o.me; this.members = {}; this.seats = []; this.st = null; this.thinking = {}; this.gid = 0;
      this.members[this.me.cid] = { name: this.me.name, token: rid(), online: true, last: Date.now(), local: true };
      if (o.resume) Object.assign(this, o.resume, { members: o.resume.members });
      if (!this.seats.length) this.seats.push({ cid: this.me.cid, name: this.me.name });
      this.members[this.me.cid].online = true; this.members[this.me.cid].local = true;
      if (o.mode === 'internet') this.tr = G.Net.hostInternet(this.room, this.info(), (cid, m, addr) => this.handle(cid, m, addr));
      else if (o.mode === 'wifi') this.tr = G.Net.hostLan(this.room, this.info(), (cid, m, addr) => this.handle(cid, m, addr));
      this.timer = setInterval(() => this.tick(), 500);
      setTimeout(() => this.changed(true), 0);
    }
    info() {
      const n = this.seats.length;
      return { room: this.room, name: this.name, host: this.me.name, pass: !!this.pass, n, max: this.def.players.max, status: this.st && !this.st.over ? 'playing' : 'open', game: this.def.id };
    }
    seatOf(cid) { return this.seats.findIndex(s => s.cid === cid); }
    send(cid, m) {
      if (cid === this.me.cid) { this.o.onMsg && this.o.onMsg(m); return; }
      const M = this.members[cid]; if (!M || !this.tr) return;
      this.tr.send(M.addr, cid, m);
    }
    handle(cid, m, addr) {
      let M = this.members[cid];
      if (m.t === 'hello') {
        if (M && M.token === m.token) { M.addr = addr; M.online = true; M.last = Date.now(); M.name = m.name || M.name; this.send(cid, { t: 'welcome', token: M.token, room: this.room }); this.hand(cid); this.changed(); return; }
        if (M && M.kicked) { this.tr.send(addr, cid, { t: 'deny', why: 'kicked' }); return; }
        if (this.pass && m.pass !== this.pass) { this.tr.send(addr, cid, { t: 'deny', why: 'wrong_password' }); return; }
        const started = this.st && !this.st.over;
        let seat = -1;
        if (!started) {
          if (this.seats.length < this.def.players.max) { this.seats.push({ cid, name: m.name }); seat = this.seats.length - 1; }
          else { seat = this.seats.findIndex(s => s.bot); if (seat >= 0) this.seats[seat] = { cid, name: m.name }; }
          if (seat < 0) { this.tr.send(addr, cid, { t: 'deny', why: 'lobby_full' }); return; }
        } else { this.tr.send(addr, cid, { t: 'deny', why: 'game_started' }); return; }
        M = this.members[cid] = { name: m.name || 'Player', token: rid(), addr, online: true, last: Date.now() };
        this.send(cid, { t: 'welcome', token: M.token, room: this.room });
        G.Audio2 && G.Audio2.play('join');
        this.changed(); return;
      }
      if (!M || M.token !== m.token) { if (m.t !== 'leave' && this.tr) this.tr.send(addr, cid, { t: 'who' }); return; }
      M.addr = addr; M.last = Date.now();
      if (!M.online) { M.online = true; this.hand(cid); this.changed(); }
      switch (m.t) {
        case 'ping': this.send(cid, { t: 'pong' }); break;
        case 'ans': this.answer(this.seatOf(cid), m.a, m.k); break;
        case 'v': this.relayVoice(cid, m); break;
        case 'emote': this.broadcast({ t: 'emote', s: this.seatOf(cid), e: String(m.e).slice(0, 8) }); break;
        case 'leave': {
          const s = this.seatOf(cid);
          if (!this.st || this.st.over) { if (s >= 0) this.seats.splice(s, 1); delete this.members[cid]; }
          else { M.online = false; M.left = true; if (s >= 0) this.seats[s].auto = true; }
          this.changed(); break;
        }
      }
    }
    hand(cid) { const s = this.seatOf(cid); if (s >= 0 && this.seats[s].auto) { this.seats[s].auto = false; } }
    answer(seat, a, k) {
      if (!this.st || seat < 0) return;
      if (k != null && k !== (this.st.pn || 0)) return; // stale answer
      const err = E().answer(this.def, this.st, seat, a);
      if (err) { const s = this.seats[seat]; if (s && s.cid) this.send(s.cid, { t: 'err', why: err }); return; }
      this.changed();
    }
    localAnswer(a, k) { this.answer(this.seatOf(this.me.cid), a, k); }
    relayVoice(cid, m) {
      const from = this.seatOf(cid); const out = { t: 'v', s: from, n: (this.members[cid] || {}).name, d: m.d };
      for (const c in this.members) if (c !== cid && this.members[c].online) this.send(c, out);
    }
    voice(d) { this.relayVoice(this.me.cid, { d }); }
    emote(e) { this.broadcast({ t: 'emote', s: this.seatOf(this.me.cid), e }); }
    addBot(level) {
      if (this.st && !this.st.over) return; if (this.seats.length >= this.def.players.max) return;
      const names = (G.BOT_NAMES || ['Ada', 'Bruno', 'Cleo', 'Dimitris', 'Eleni', 'Felix', 'Giota', 'Hugo', 'Iris', 'Jonas', 'Kiki', 'Leon']);
      const used = new Set(this.seats.map(s => s.name));
      const nm = names.find(n => !used.has(n)) || ('Bot ' + (this.seats.length + 1));
      this.seats.push({ cid: null, bot: level || 'normal', name: nm }); this.changed();
    }
    setBotLevel(i, level) { if (this.seats[i] && this.seats[i].bot) { this.seats[i].bot = level; this.changed(); } }
    removeSeat(i) {
      if (this.st && !this.st.over) return; const s = this.seats[i]; if (!s || s.cid === this.me.cid) return;
      if (s.cid) { this.send(s.cid, { t: 'bye', why: 'kicked' }); this.members[s.cid].kicked = true; }
      this.seats.splice(i, 1); this.changed();
    }
    moveSeat(i, d) { const j = i + d; if (this.st && !this.st.over) return; if (j < 0 || j >= this.seats.length) return; const t = this.seats[i]; this.seats[i] = this.seats[j]; this.seats[j] = t; this.changed(); }
    start() {
      const n = this.seats.length;
      if (n < this.def.players.min || n > this.def.players.max) return T('need_players', { n: this.def.players.min });
      this.gid++;
      this.st = E().create(this.def, this.seats.map(s => ({ name: s.name })), null);
      E().step(this.def, this.st);
      this.changed(); return null;
    }
    tick() {
      const now = Date.now();
      let dirty = false;
      for (const cid in this.members) {
        const M = this.members[cid]; if (M.local) continue;
        if (M.online && now - M.last > LOST_MS) { M.online = false; M.offAt = now; dirty = true; }
        const s = this.seatOf(cid);
        if (!M.online && s >= 0 && this.st && !this.st.over && !this.seats[s].auto && now - (M.offAt || now) > BOT_TAKEOVER_MS) { this.seats[s].auto = true; dirty = true; }
      }
      if (dirty) this.changed();
      this.runBots();
    }
    runBots() {
      const st = this.st; if (!st || st.over || !st.pending || st.err) return;
      for (const p of st.pending.who) {
        if (st.pending.ans[p]) continue;
        const s = this.seats[p]; if (!s || !(s.bot || s.auto)) continue;
        const key = this.gid + ':' + (st.pn || 0) + ':' + p;
        if (this.thinking[key]) continue;
        this.thinking[key] = 1;
        const speed = (G.BGS_SET && G.BGS_SET.botSpeed) || 1;
        setTimeout(() => {
          if (!this.st || this.st !== st || st.over || !st.pending || st.pending.ans[p]) return;
          if (!(this.seats[p].bot || this.seats[p].auto)) return;
          // thinking happens in the background (js/botworker.js), so the screen stays smooth
          const lvl = s.bot || 'normal', pn = st.pn || 0;
          const done = a => {
            if (!this.st || this.st !== st || st.over || !st.pending || st.pending.ans[p] || (st.pn || 0) !== pn) return; // the game moved on meanwhile
            if (a !== null && a !== undefined) this.answer(p, a, pn);
          };
          if (G.BotPool && !G.BGS_NO_WORKER) G.BotPool.decide(this.def, st, p, lvl).then(done); else done(B().decide(this.def, st, p, lvl));
        }, (500 + Math.random() * 600) / speed);
      }
    }
    lobbyMsg(forCid) {
      return {
        t: 'lobby', room: this.room, name: this.name, mode: this.mode, gid: this.gid, started: !!(this.st && !this.st.over), over: !!(this.st && this.st.over),
        seats: this.seats.map(s => ({ name: s.name, bot: s.bot || null, you: s.cid === forCid, host: s.cid === this.me.cid, online: s.bot ? true : !!(this.members[s.cid] && this.members[s.cid].online), auto: !!s.auto }))
      };
    }
    broadcast(m) { for (const cid in this.members) if (this.members[cid].online && !this.members[cid].kicked) this.send(cid, m); }
    changed(first) {
      for (const cid in this.members) {
        const M = this.members[cid]; if (!M.online || M.kicked) continue;
        this.send(cid, this.lobbyMsg(cid));
        if (this.st) this.send(cid, { t: 'view', gid: this.gid, v: E().view(this.def, this.st, this.seatOf(cid)) });
      }
      if (this.tr) this.tr.setInfo(this.info());
      this.save();
    }
    save() {
      if (this.st && this.st.over && this.mode === 'solo') { store.set(this.key, null); return; }
      store.set(this.key, { rv: G.BGS_RV, room: this.room, name: this.name, pass: this.pass, mode: this.mode, gid: this.gid, seats: this.seats, st: this.st,
        members: Object.fromEntries(Object.entries(this.members).map(([k, v]) => [k, { name: v.name, token: v.token, online: false, last: 0, kicked: v.kicked }])) });
    }
    rematch() { if (!this.st || !this.st.over) return; this.st = null; this.start(); }
    leave(endForAll) {
      clearInterval(this.timer);
      if (endForAll) { this.broadcast({ t: 'bye', why: 'host_left' }); store.set(this.key, null); }
      else this.save();
      if (this.tr) setTimeout(() => this.tr.close(), 200);
      this.closed = true;
    }
  }
  Host.saved = (def, solo) => store.get('bgs_' + def.id + (solo ? '_solo' : '_host'));
  Host.clear = (def, solo) => store.set('bgs_' + def.id + (solo ? '_solo' : '_host'), null);

  class Client {
    constructor(def, o) {
      this.def = def; this.o = o; this.isHost = false; this.key = 'bgs_' + def.id + '_client';
      this.cid = o.cid; this.token = o.token || null; this.lobby = o.lobby; this.welcome = false;
      const onMsg = m => this.recv(m), onState = up => { this.up = up; if (up) this.hello(); this.o.onNet && this.o.onNet(up); };
      this.tr = o.lobby.mode === 'wifi' ? G.Net.joinLan(o.lobby, this.cid, onMsg, onState) : G.Net.joinInternet(o.lobby, this.cid, onMsg, onState);
      this.timer = setInterval(() => {
        if (!this.welcome) this.hello(); else this.tr.send({ t: 'ping', token: this.token });
        if (this.welcome && Date.now() - (this.lastMsg || Date.now()) > 12000) { this.welcome = false; this.o.onNet && this.o.onNet(false); }
      }, 2500);
    }
    hello() { this.tr.send({ t: 'hello', name: this.o.name, token: this.token, pass: this.o.pass || '' }); }
    recv(m) {
      this.lastMsg = Date.now();
      switch (m.t) {
        case 'welcome': this.token = m.token; if (!this.welcome) { this.welcome = true; this.o.onNet && this.o.onNet(true); } store.set(this.key, { lobby: this.lobby, cid: this.cid, token: this.token, name: this.o.name }); break;
        case 'who': this.welcome = false; this.hello(); break;
        case 'deny': this.o.onMsg({ t: 'deny', why: m.why }); this.close(); if (m.why === 'kicked') store.set(this.key, null); return;
        case 'bye': store.set(this.key, null); this.o.onMsg(m); this.close(); return;
        case 'lobby': case 'view': if (!this.welcome) { this.welcome = true; } break;
      }
      this.o.onMsg(m);
    }
    localAnswer(a, k) { this.tr.send({ t: 'ans', a, k, token: this.token }); }
    voice(d) { if (this.welcome) this.tr.send({ t: 'v', d, token: this.token }); }
    emote(e) { this.tr.send({ t: 'emote', e, token: this.token }); }
    leave(forget) { if (forget !== false) { this.tr.send({ t: 'leave', token: this.token }); store.set(this.key, null); } setTimeout(() => this.close(), 300); }
    close() { clearInterval(this.timer); if (this.tr) this.tr.close(); this.closed = true; }
  }
  Client.saved = def => store.get('bgs_' + def.id + '_client');

  G.Session = { Host, Client, store, rid };
})(window);
