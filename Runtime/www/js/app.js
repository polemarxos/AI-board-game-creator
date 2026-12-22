/* Board Game Studio — generic phone UI. Draws any game from game/game.json. */
(function (G) {
  'use strict';
  const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
  const h = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
  const esc = s => String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const COLORS = ['#f2a65a', '#6fc2e8', '#9ad36a', '#e87a9b', '#c7a0f0', '#f3d35b', '#7fe0c8', '#ff8c6b', '#a4b8ff', '#e6e6e6', '#d7b98e', '#8fd18f'];
  let def, I, set, sess = null, lobby = null, view = null, lastSeq = 0, lastGid = -1, mode = 'internet', browse = null, selected = [], overlayQ = [], pendingKey = '';

  /* ---------- boot ---------- */
  async function boot() {
    if (G.BGS_AUTOTEST) return;
    try { def = await (await fetch('game/game.json', { cache: 'no-store' })).json(); }
    catch (e) { document.body.innerHTML = '<p style="padding:20px">game/game.json could not be loaded: ' + esc(e.message) + '</p>'; return; }
    try { const pv = def && def.playerVars || {}; if (Object.keys(pv).some(k => pv[k] && pv[k].sheet)) $('#bSheet').classList.remove('hide'); } catch (e) { }
    if (def.script) await new Promise(r => { const s = document.createElement('script'); s.src = 'game/' + def.script; s.onload = r; s.onerror = r; document.head.appendChild(s); });
    I = G.BGS.Engine.info(def);
    I18N.init(def); if (def.strings) for (const l in def.strings) I18N.add(l, def.strings[l]);
    G.Net.setGame(def.id);
    G.BGS_RV = rulesVersion(def);
    set = Session.store.get('bgs_set') || {};
    if (!set.cid) set.cid = Session.rid(12);
    if (!set.name) set.name = (I18N.lang === 'el' ? 'Παίκτης ' : 'Player ') + Math.floor(Math.random() * 90 + 10);
    if (!set.botSpeed) set.botSpeed = 1;
    saveSet(); G.BGS_SET = set;
    const th = def.theme || {};
    const r = document.documentElement.style;
    if (th.bg) r.setProperty('--bg', th.bg); if (th.accent) r.setProperty('--accent', th.accent); if (th.fg) r.setProperty('--fg', th.fg);
    if (th.cardRatio) r.setProperty('--ratio', th.cardRatio); if (th.font) r.setProperty('--font', th.font);
    if (th.cover) { $('#cover').style.backgroundImage = 'url("game/' + th.cover + '")'; $('#cover').classList.add('has'); }
    document.title = tx(def.title);
    if (th.background) document.body.style.background = 'center/cover url("game/' + th.background + '")';
    applyTable();
    wire();
    home();
    checkAppUpdate(false);
    document.addEventListener('pointerdown', () => { Audio2.resume(); if (!Audio2.timer) Audio2.music(th.music || 'calm'); }, { once: true });
    Voice.onSpeak = (seat, on) => { const el = seat < 0 ? null : $('#chip' + seat); if (el) el.classList.toggle('talk', on); if (seat >= 0) Audio2.setDuck(on); };
    G.onBack = onBack;
  }
  function saveSet() { Session.store.set('bgs_set', set); }
  // the table under the cards: the game's own colours, felt, wood, dark or blue (the player's choice wins over the game's)
  function applyTable() {
    const t = set.table || (def.theme && def.theme.table) || 'game';
    document.body.className = document.body.className.replace(/\btbl-\w+/g, '').trim();
    if (t !== 'game') document.body.classList.add('tbl-' + t);
  }
  // a short fingerprint of the rules: a game saved with other rules (before an update) cannot continue
  function rulesVersion(d) { const s = JSON.stringify(d); let x = 2166136261; for (let i = 0; i < s.length; i++) { x ^= s.charCodeAt(i); x = Math.imul(x, 16777619); } return (x >>> 0).toString(36); }
  function savedOk(sv, solo) { if (!sv || !sv.st || sv.st.over) return false; if (sv.rv && sv.rv !== G.BGS_RV) { Session.Host.clear(def, solo); toast(T('old_save'), 3500); return false; } return true; }

  /* ---------- app updates: the game maker's GitHub releases or own server (set in the Studio) ---------- */
  const httpWait = {};
  G.BGS_HTTP = (id, status, body) => { const f = httpWait[id]; delete httpWait[id]; if (f) f(status, body); };
  function httpGet(url) { return new Promise(res => { const id = 'h' + Date.now() + Math.random(); httpWait[id] = (st, b) => res({ st, b }); G.AndroidBridge.httpGet(url, id); setTimeout(() => { if (httpWait[id]) { delete httpWait[id]; res({ st: 0, b: '' }); } }, 30000); }); }
  async function checkAppUpdate(byHand) {
    const AB = G.AndroidBridge; if (!AB || !AB.cfgValue || !AB.httpGet) return;
    const src = AB.cfgValue('update'); if (!src) { if (byHand) toast(T('upd_off')); return; }
    if (!byHand && set.updChecked && Date.now() - set.updChecked < 4 * 3600e3) return;
    const mine = AB.appVersion(); let found = null;
    try {
      if (src.startsWith('github:')) {
        const r = await httpGet('https://api.github.com/repos/' + src.slice(7) + '/releases?per_page=50');
        if (r.st !== 200) throw new Error('http ' + r.st);
        const pre = def.id + '-v';
        for (const rel of JSON.parse(r.b)) {
          if (!rel.tag_name || !rel.tag_name.startsWith(pre) || rel.draft) continue;
          const code = parseInt(rel.tag_name.slice(pre.length), 10); const a = (rel.assets || []).find(x => /\.apk$/i.test(x.name));
          if (a && code && (!found || code > found.code)) found = { code, name: (rel.name || '').replace(/^.*?\s(?=[\d.]+$)/, ''), url: a.browser_download_url };
        }
      } else {
        const r = await httpGet(src + (src.includes('?') ? '&' : '?') + 't=' + Date.now());
        if (r.st !== 200) throw new Error('http ' + r.st);
        const j = JSON.parse(r.b); if (j.versionCode && j.apk) found = { code: +j.versionCode, name: j.versionName || '', url: j.apk };
      }
    } catch (e) { if (byHand) toast(T('upd_fail')); return; }
    set.updChecked = Date.now(); set.updAvail = found && found.code > mine ? found : null; saveSet();
    if (set.updAvail) { if ($('#home').classList.contains('on')) home(); toast(T('upd_new', { v: found.name || found.code }), 4000); }
    else if (byHand) toast(T('upd_none'));
  }

  /* ---------- statistics (kept on this phone) ---------- */
  const statKey = () => 'bgs_stats_' + def.id;
  function stats() { return Session.store.get(statKey()) || { played: 0, won: 0, lost: 0, streak: 0, best: 0, solo: 0, online: 0, cards: {}, last: 0 }; }
  function recordCard(t) { if (!t) return; const s = stats(); s.cards[t] = (s.cards[t] || 0) + 1; Session.store.set(statKey(), s); }
  function recordGame(v) {
    if (!v || v.seat == null || v.seat < 0) return;
    const s = stats(); const won = (v.winners || []).includes(v.seat);
    s.played++; if (won) { s.won++; s.streak++; s.best = Math.max(s.best, s.streak); } else { s.lost++; s.streak = 0; }
    if (sess && sess.mode === 'solo') s.solo++; else s.online++;
    s.last = Date.now(); Session.store.set(statKey(), s);
  }
  function showStats() {
    const s = stats(), o = $('#overlay');
    queueOverlay(() => {
      let html = '<h2>📊 ' + esc(T('stats')) + '</h2>';
      if (!s.played) html += '<div class="dim">' + esc(T('st_none')) + '</div>';
      else {
        const pct = Math.round(100 * s.won / s.played);
        html += '<div style="font-size:1.1em;line-height:1.7">' + esc(T('st_played')) + ': <b>' + s.played + '</b> (' + s.solo + ' ' + esc(T('st_vs')) + ', ' + s.online + ' ' + esc(T('st_online')) + ')<br>' +
          esc(T('st_won')) + ': <b>' + s.won + '</b> (' + pct + '%) · ' + esc(T('st_lost')) + ': <b>' + s.lost + '</b><br>' +
          esc(T('st_streak')) + ': <b>' + s.best + '</b><br>' + esc(T('st_last')) + ': ' + esc(new Date(s.last).toLocaleDateString()) + '</div>';
      }
      const fav = Object.entries(s.cards).sort((a, b) => b[1] - a[1]).slice(0, 5);
      if (fav.length) {
        html += '<h3 style="margin-top:12px">' + esc(T('st_fav')) + '</h3>';
        o.innerHTML = html; const row = h('div', 'cards'); row.style.cssText = 'display:flex;gap:8px;justify-content:center;flex-wrap:wrap';
        fav.forEach(([t, n]) => { if (!I.cards[t]) return; const col = h('div'); col.style.cssText = 'display:flex;flex-direction:column;align-items:center;font-size:.8em'; col.appendChild(cardEl({ t }, 'h')); col.appendChild(h('span', '', '×' + n)); row.appendChild(col); });
        o.appendChild(row); sizeVars(o);
      } else o.innerHTML = html;
      const k = h('div', 'row keep');
      const r = h('button', 'btn', esc(T('st_reset'))); r.onclick = ev => { ev.stopPropagation(); Session.store.set(statKey(), null); nextOverlay(); };
      const ok = h('button', 'btn main', esc(T('ok'))); ok.onclick = ev => { ev.stopPropagation(); nextOverlay(); };
      if (s.played) k.appendChild(r); k.appendChild(ok); o.appendChild(k);
      return 0;
    });
  }
  function show(id) { $$('.screen').forEach(s => s.classList.toggle('on', s.id === id)); closeSheet(); }
  function toast(msg, ms) { const t = $('#toast'); t.textContent = msg; t.classList.add('on'); clearTimeout(t.tm); t.tm = setTimeout(() => t.classList.remove('on'), ms || 1800); }
  function translateStatic() { $$('[data-t]').forEach(e => { e.textContent = T(e.dataset.t); }); $('#gtitle').textContent = tx(def.title); }
  function seg(el, items, cur, on) { el.innerHTML = ''; items.forEach(([v, label]) => { const b = h('button', v === cur ? 'on' : '', esc(label)); b.onclick = () => { Audio2.play('click'); on(v); seg(el, items, v, on); }; el.appendChild(b); }); }

  /* ---------- home ---------- */
  function home() {
    translateStatic();
    stopBrowse();
    const m = $('#homeMenu'); m.innerHTML = '';
    const add = (k, f, main) => { const b = h('button', 'btn' + (main ? ' main' : ''), esc(T(k))); b.onclick = () => { Audio2.play('click'); f(); }; m.appendChild(b); };
    const cs = Session.Client.saved(def), hs = Session.Host.saved(def, false), ss = Session.Host.saved(def, true);
    const upd = set.updAvail; const AB = G.AndroidBridge;
    if (upd && AB && AB.appVersion && upd.code > AB.appVersion()) { const b = h('button', 'btn main upd', '⬆ ' + esc(T('upd_new', { v: upd.name || upd.code }))); b.onclick = () => { Audio2.play('click'); AB.openUrl(upd.url); toast(T('upd_hint'), 6000); }; m.appendChild(b); }
    if (cs) add('rejoin', () => joinLobby(cs.lobby, null, cs.token), true);
    if (savedOk(hs, false)) add('resume_host', () => startHost({ resume: hs, mode: hs.mode }), !cs);
    if (savedOk(ss, true)) add('continue_solo', () => startHost({ resume: ss, mode: 'solo' }), !cs && !(hs && hs.st && !hs.st.over));
    add('play_solo', soloSetup, !cs && !hs);
    add('host', hostSetup);
    add('find', findGames);
    add('rules', rules);
    add('stats', showStats);
    add('settings', settings);
    const L = $('#langs'); L.innerHTML = '';
    I18N.langs.forEach(l => { const b = h('button', l === I18N.lang ? 'on' : '', l.toUpperCase()); b.onclick = () => { I18N.set(l); home(); }; L.appendChild(b); });
    show('home');
  }
  function onBack() {
    if (!$('#zoom').classList.contains('hide')) { closeZoom(); return true; }
    if (!$('#overlay').classList.contains('hide')) { nextOverlay(); return true; }
    if (!$('#sheet').classList.contains('hide') && !(view && view.choice)) { closeSheet(); return true; }
    const on = $('.screen.on'); if (!on) return false;
    if (on.id === 'home') return false;
    if (on.id === 'game' || on.id === 'lobby') { leaveMenu(); return true; }
    if (on.id === 'find') stopBrowse();
    home(); return true;
  }

  function soloSetup() {
    let n = Math.min(Math.max(def.players.min, 3), def.players.max), lv = set.soloLevel || 'normal';
    const ns = []; for (let k = def.players.min; k <= def.players.max; k++) ns.push([k, String(k)]);
    seg($('#soloN'), ns, n, v => n = v);
    seg($('#soloL'), [['easy', T('easy')], ['normal', T('normal')], ['hard', T('hard')]], lv, v => lv = v);
    $('#soloGo').onclick = () => { set.soloLevel = lv; saveSet(); const s = startHost({ mode: 'solo' }); for (let k = 1; k < n; k++) s.addBot(lv); s.start(); };
    translateStatic(); show('solo');
  }
  function hostSetup() {
    $('#hName').value = set.lobbyName || set.name; $('#hPass').value = '';
    let md = Net.hasLan() ? (set.hostMode || 'internet') : 'internet';
    seg($('#hMode'), [['internet', T('internet')]].concat(Net.hasLan() ? [['wifi', T('wifi')]] : []), md, v => md = v);
    $('#hGo').onclick = () => { set.lobbyName = $('#hName').value.trim() || set.name; set.hostMode = md; saveSet(); startHost({ mode: md, lobbyName: set.lobbyName, pass: $('#hPass').value.trim() }); };
    translateStatic(); show('hostSetup');
  }
  function startHost(o) {
    if (sess) try { sess.leave(false); } catch (e) { }
    lobby = null; view = null; lastSeq = 0; lastGid = -1;
    sess = new Session.Host(def, Object.assign({ me: { cid: set.cid, name: set.name }, onMsg }, o));
    sess.lobbyName = o.lobbyName;
    Voice.send = d => sess && sess.voice(d);
    if (o.mode !== 'solo') show('lobby');
    return sess;
  }

  /* ---------- finding & joining ---------- */
  function stopBrowse() { if (browse) { browse.stop(); browse = null; } }
  function findGames() {
    translateStatic(); show('find');
    const items = [['internet', T('internet')]].concat(Net.hasLan() ? [['wifi', T('wifi')]] : []);
    if (!Net.hasLan()) mode = 'internet';
    seg($('#fMode'), items, mode, v => { mode = v; startBrowse(); });
    $('#fBack').onclick = () => { stopBrowse(); home(); };
    startBrowse();
  }
  function startBrowse() {
    stopBrowse();
    const L = $('#fList'); L.innerHTML = '<div class="dim">' + esc(T('searching')) + '</div>';
    const cs = Session.Client.saved(def);
    const draw = list => {
      L.innerHTML = '';
      if (!list.length) { L.innerHTML = '<div class="dim">' + esc(T('searching')) + '<br><br>' + esc(T('no_games')) + '</div>'; return; }
      list.sort((a, b) => (a.info.name || '').localeCompare(b.info.name || ''));
      for (const g of list) {
        const inf = g.info; const mine = cs && cs.lobby && cs.lobby.room === g.room;
        const st = inf.status === 'playing' ? T('playing') : inf.n >= inf.max ? T('full') : T('open');
        const it = h('div', 'item', '<div class="grow"><b>' + (inf.pass ? '🔒 ' : '') + esc(inf.name) + '</b><div class="sub">' + (g.mode === 'wifi' ? '📶' : '🌐') + ' ' + esc(inf.host) + ' · ' + inf.n + '/' + inf.max + ' · ' + esc(st) + '</div></div>');
        const b = h('button', 'btn small main', esc(mine ? T('rejoin') : T('join')));
        b.disabled = !mine && (inf.status === 'playing' || inf.n >= inf.max);
        b.onclick = () => {
          if (mine) { joinLobby(g, null, cs.token); return; }
          if (inf.pass) { const p = prompt(T('enter_password')); if (p == null) return; joinLobby(g, p, null); } else joinLobby(g, '', null);
        };
        it.appendChild(b); L.appendChild(it);
      }
    };
    browse = mode === 'wifi' ? Net.browseLan(draw) : Net.browseInternet(draw);
  }
  function joinLobby(lob, pass, token) {
    stopBrowse();
    if (sess) try { sess.leave(false); } catch (e) { }
    lobby = null; view = null; lastSeq = 0; lastGid = -1;
    const saved = Session.Client.saved(def);
    sess = new Session.Client(def, { lobby: lob, cid: saved && saved.lobby && saved.lobby.room === lob.room ? saved.cid : set.cid, token, pass, name: set.name, onMsg, onNet: up => { if (!up) toast(T('disconnected'), 2500); } });
    Voice.send = d => sess && sess.voice(d);
    $('#lTitle').textContent = lob.info ? lob.info.name : ''; $('#lSeats').innerHTML = '<div class="dim">' + esc(T('connecting')) + '</div>';
    $('#lHost').innerHTML = ''; $('#lStart').classList.add('hide');
    $('#lLeave').onclick = () => { sess.leave(); sess = null; home(); };
    translateStatic(); show('lobby');
  }

  /* ---------- messages from the session ---------- */
  function onMsg(m) {
    switch (m.t) {
      case 'lobby': lobby = m; if (!m.started && !m.over && !view) drawLobby(); else if (!view || m.gid !== lastGid) drawLobby(); else drawGame(); break;
      case 'view': if (m.gid !== lastGid) { lastGid = m.gid; lastSeq = m.v.seq; overlayQ = []; $('#overlay').classList.add('hide'); selected = []; }
        view = m.v; if ($('.screen.on') && $('.screen.on').id !== 'game') { show('game'); Audio2.music(); } drawGame(); events(); break;
      case 'deny': alert(T(m.why) || m.why); home(); sess = null; break;
      case 'bye': toast(T(m.why) || m.why, 3000); sess = null; view = null; home(); break;
      case 'err': toast(m.why); break;
      case 'v': Voice.receive(m.s, m.d); break;
      case 'emote': { const el = $('#chip' + m.s); if (el) { el.dataset.emote = m.e; } toast((lobby && lobby.seats[m.s] ? lobby.seats[m.s].name : '') + ' ' + m.e, 1500); break; }
    }
  }

  /* ---------- lobby ---------- */
  function drawLobby() {
    if (!lobby) return;
    if (lobby.started && view) { show('game'); drawGame(); return; }
    show('lobby');
    $('#lTitle').textContent = lobby.name;
    $('#lInfo').textContent = (lobby.mode === 'wifi' ? '📶 ' + T('wifi') : '🌐 ' + T('internet')) + ' · ' + lobby.seats.length + '/' + def.players.max;
    const S = $('#lSeats'); S.innerHTML = '';
    lobby.seats.forEach((s, i) => {
      const it = h('div', 'item', '<span class="av" style="background:' + COLORS[i % COLORS.length] + '">' + esc((s.name || '?')[0]) + '</span><div class="grow"><b>' + esc(s.name) + '</b>' + (s.you ? ' (' + esc(T('you')) + ')' : '') + '<div class="sub">' + (s.bot ? '🤖 ' + esc(T(s.bot)) : s.host ? '👑 ' + esc(T('host_label')) : '') + '</div></div><span class="dot' + (s.online ? '' : ' off') + '"></span>');
      if (sess && sess.isHost) {
        if (s.bot) { const b = h('button', 'btn small', '⟳'); b.onclick = () => sess.setBotLevel(i, { easy: 'normal', normal: 'hard', hard: 'easy' }[s.bot]); it.appendChild(b); }
        if (i > 0) { const up = h('button', 'btn small', '↑'); up.onclick = () => sess.moveSeat(i, -1); it.appendChild(up); }
        if (!s.host) { const b = h('button', 'btn small', '✕'); b.onclick = () => sess.removeSeat(i); it.appendChild(b); }
      }
      S.appendChild(it);
    });
    const H = $('#lHost'); H.innerHTML = '';
    if (sess && sess.isHost) {
      const ab = h('button', 'btn', '🤖 ' + esc(T('add_bot'))); ab.onclick = () => sess.addBot(set.soloLevel || 'normal'); ab.disabled = lobby.seats.length >= def.players.max; H.appendChild(ab);
      const st = $('#lStart'); st.classList.remove('hide'); st.disabled = lobby.seats.length < def.players.min;
      st.onclick = () => { const e = sess.start(); if (e) toast(e); };
      $('#lMsg').textContent = lobby.seats.length < def.players.min ? T('need_players', { n: def.players.min }) : '';
      $('#lLeave').onclick = () => { if (confirm(T('sure_leave'))) { sess.leave(true); sess = null; home(); } };
    } else { $('#lStart').classList.add('hide'); $('#lMsg').textContent = T('waiting_host'); $('#lLeave').onclick = () => { sess.leave(); sess = null; home(); }; }
    voiceRow($('#lVoice'));
  }
  function voiceRow(el) {
    el.innerHTML = '';
    const sg = h('div', 'seg'); sg.style.flex = '1'; el.appendChild(sg);
    seg(sg, [['off', '🔇 ' + T('voice_off')], ['ptt', '🎙 ' + T('voice_ptt')], ['open', '🔊 ' + T('voice_open')]], Voice.mode, v => { Voice.setMode(v).then(updPtt); });
    updPtt();
  }
  function updPtt() { $('#ptt').classList.toggle('hide', Voice.mode !== 'ptt' || !sess || sess.mode === 'solo'); }

  /* ---------- cards ---------- */
  function cardDef(t) { return I.cards[t] || { name: t }; }

  /* ---------- board (grid, hex or graph) ---------- */
  let boardZoom = 1;
  function spaceName(id) {
    if (!id || !def.board) return '';
    const S = I.board.spaces[id]; if (!S) return String(id);
    if (I.board.type === 'graph') return tx((def.board.spaces.find(x => '#' + x.id === id) || {}).name) || id.slice(1);
    return String.fromCharCode(65 + (S.x % 26)) + (S.y + 1);
  }
  function svOf(id, k) { const sv = view.board && view.board.sv[id]; if (sv && k in sv) return sv[k]; const S = I.board.spaces[id]; return S ? S.tags[k] : undefined; }
  function roomTint(r) { if (r == null) return ''; let hh = 0; for (const ch of String(r)) hh = (hh * 31 + ch.charCodeAt(0)) % 360; return 'hsla(' + hh + ',35%,55%,.28)'; }
  function drawBoard() {
    const B = I.board, D = def.board, v = view, ch = v.choice;
    const wrap = h('div', 'boardwrap');
    const tools = h('div', 'btools');
    const zi = h('button', 'ic', '＋'), zo = h('button', 'ic', '－');
    zi.onclick = () => { boardZoom = Math.min(4, boardZoom * 1.3); drawGame(); }; zo.onclick = () => { boardZoom = Math.max(0.6, boardZoom / 1.3); drawGame(); };
    tools.appendChild(zo); tools.appendChild(zi); wrap.appendChild(tools);
    const scroller = h('div', 'bscroll'); wrap.appendChild(scroller);
    const avail = Math.min(window.innerWidth - 16, 900) * boardZoom;
    let W, H, cell, pos;
    if (B.type === 'graph') {
      W = avail; H = avail * (D.aspect || 0.75); cell = Math.max(26, W / 14);
      pos = S => [S.x * W, S.y * H];
    } else if (B.type === 'hex') {
      cell = avail / (B.w + 0.5); W = avail; H = (B.h - 1) * cell * 0.866 + cell;
      pos = S => [(S.x + (S.y & 1) * 0.5) * cell + cell / 2, S.y * cell * 0.866 + cell / 2];
    } else {
      cell = avail / B.w; W = avail; H = cell * B.h;
      pos = S => [S.x * cell + cell / 2, S.y * cell + cell / 2];
    }
    const el = h('div', 'board ' + B.type); el.style.width = W + 'px'; el.style.height = H + 'px';
    if (D.image) el.style.backgroundImage = 'url("game/' + D.image + '")';
    scroller.appendChild(el);
    const canS = ch && ch.kind === 'space' ? ch.opts.map(o => o.s) : [];
    const canP = ch && ch.kind === 'piece' ? ch.opts.map(o => o.pc) : [];
    if (B.type === 'graph') {
      const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); svg.setAttribute('width', W); svg.setAttribute('height', H); svg.classList.add('links');
      for (const id of B.list) for (const l of B.spaces[id].links) if (id < l) {
        const [x1, y1] = pos(B.spaces[id]), [x2, y2] = pos(B.spaces[l]);
        const ln = document.createElementNS('http://www.w3.org/2000/svg', 'line');
        ln.setAttribute('x1', x1); ln.setAttribute('y1', y1); ln.setAttribute('x2', x2); ln.setAttribute('y2', y2); svg.appendChild(ln);
      }
      el.appendChild(svg);
    }
    for (const id of B.list) {
      const S = B.spaces[id]; if (S.tags.void) continue;
      const [cx, cy] = pos(S);
      const c = h('div', 'sp');
      const size = B.type === 'graph' ? cell * 0.8 : cell;
      c.style.width = c.style.height = size + 'px'; c.style.left = (cx - size / 2) + 'px'; c.style.top = (cy - size / 2) + 'px';
      const hidden = !!svOf(id, 'hidden');
      if (hidden) c.classList.add('fog');
      else if (svOf(id, 'wall') || (svOf(id, 'blocked') && !svOf(id, 'door'))) c.classList.add('wall');
      else { if (svOf(id, 'door')) c.classList.add('door'); const t = roomTint(svOf(id, 'room')); if (t && !D.image) c.style.background = t; }
      const col = svOf(id, 'color'); if (col && !hidden) c.style.background = col;
      const lab = svOf(id, 'label'); if (lab && !hidden) c.appendChild(h('span', 'sl', esc(tx(lab))));
      const k = canS.indexOf(id);
      if (k >= 0) { c.classList.add('can'); c.onclick = () => send(k); }
      el.appendChild(c);
    }
    // pieces
    const byS = {};
    for (const p of (v.board ? v.board.pieces : [])) (byS[p.at] = byS[p.at] || []).push(p);
    for (const at in byS) {
      const S = B.spaces[at]; if (!S) continue;
      const [cx, cy] = pos(S); const list = byS[at];
      list.forEach((p, i) => {
        const P = I.pieces[p.t] || {};
        const size = cell * (list.length > 1 ? 0.55 : 0.78);
        const e = h('div', 'pc'); e.dataset.pc = p.id;
        e.style.width = e.style.height = size + 'px';
        const off = list.length > 1 ? (i - (list.length - 1) / 2) * size * 0.55 : 0;
        e.style.left = (cx - size / 2 + off) + 'px'; e.style.top = (cy - size / 2 + off * 0.3) + 'px';
        e.style.background = P.color || (p.o >= 0 ? COLORS[p.o % COLORS.length] : '#888');
        if (P.image) e.appendChild(Object.assign(h('img'), { src: 'game/' + P.image, alt: '' }));
        else e.appendChild(h('span', '', esc(P.icon || (tx(P.name) || '?')[0])));
        e.style.fontSize = (size * 0.55) + 'px';
        if (p.o === v.seat) e.classList.add('mine');
        const kk = canP.indexOf(p.id);
        if (kk >= 0) { e.classList.add('can'); e.onclick = ev => { ev.stopPropagation(); send(kk); }; }
        else if (canS.indexOf(at) >= 0) e.onclick = () => send(canS.indexOf(at));
        el.appendChild(e);
      });
    }
    return wrap;
  }
  function openPieceZoom(id) {
    const p = view && view.board && view.board.pieces.find(x => x.id === id); if (!p) return;
    const P = I.pieces[p.t] || {}; const z = $('#zoom'); z.innerHTML = '';
    const big = h('div', 'pc big'); big.style.background = P.color || (p.o >= 0 ? COLORS[p.o % COLORS.length] : '#888');
    if (P.image) big.appendChild(Object.assign(h('img'), { src: 'game/' + P.image })); else big.appendChild(h('span', '', esc(P.icon || (tx(P.name) || '?')[0])));
    z.appendChild(big);
    z.appendChild(h('h2', '', esc(tx(P.name)) + (p.o >= 0 && view.players[p.o] ? ' · ' + esc(view.players[p.o].name) : '')));
    const vals = Object.assign({}, P.props || {}, p.v || {});
    const lines = Object.keys(vals).filter(k => typeof vals[k] !== 'boolean' && typeof vals[k] !== 'object').map(k => esc(k) + ': <b>' + esc(vals[k]) + '</b>');
    if (lines.length) z.appendChild(h('div', 'zt', lines.join(' · ')));
    if (P.text) z.appendChild(h('div', 'zt', esc(tx(P.text))));
    z.appendChild(h('div', 'dim', esc(spaceName(p.at))));
    z.classList.remove('hide');
    setTimeout(() => { z.onpointerdown = ev => { ev.stopPropagation(); swallow = true; closeZoom(); }; }, 50);
  }
  function cardEl(c, size) {
    const th = def.theme || {};
    const e = h('div', 'card' + (size ? ' ' + size : ''));
    if (!c || c.blind || !c.t) {
      e.classList.add('back');
      if (th.cardBack) { e.classList.add('img'); e.appendChild(Object.assign(h('img'), { src: 'game/' + th.cardBack, alt: '' })); }
      return e;
    }
    const D = cardDef(c.t);
    e.dataset.t = c.t; if (c.id) e.dataset.id = c.id;
    if (D.image) { const im = h('img'); im.src = 'game/' + D.image; im.alt = tx(D.name); im.onerror = () => { im.remove(); e.appendChild(textFace(D)); }; e.appendChild(im); }
    else e.appendChild(textFace(D));
    if (D.textOverlay) { /* translated text over printed art */ const o = h('div', 'face'); o.style.background = 'none'; o.innerHTML = '<div class="tx" style="margin-top:auto;background:rgba(255,255,255,.85);border-radius:6px;padding:3px">' + esc(tx(D.text)) + '</div>'; e.appendChild(o); }
    if (c.v) { const b = h('div', 'badge', esc(Object.entries(c.v).map(([k, v]) => v === true ? k : v).join(' '))); e.appendChild(b); }
    return e;
  }
  function textFace(D) {
    const f = h('div', 'face');
    const val = D.props && (D.props.value != null ? D.props.value : null);
    f.innerHTML = (val != null ? '<div class="val">' + esc(val) + '</div>' : '') + '<div class="cn">' + esc(tx(D.name)) + '</div><div class="tx">' + esc(tx(D.text)) + '</div>';
    if (D.color) f.style.background = 'linear-gradient(160deg,#fff8,#0000),' + D.color;
    return f;
  }
  function sizeVars(el) { requestAnimationFrame(() => el.querySelectorAll('.card').forEach(c => c.style.setProperty('--cw', c.offsetWidth + 'px'))); }

  /* long-press zoom, stays open until the next tap */
  let pressT = null, pressEl = null, swallow = false;
  document.addEventListener('pointerdown', e => {
    const c = e.target.closest('.card[data-t], .pc[data-pc]');
    if (!c || !$('#zoom').classList.contains('hide')) return;
    pressEl = c; clearTimeout(pressT);
    pressT = setTimeout(() => { swallow = true; if (c.dataset.pc) openPieceZoom(c.dataset.pc); else openZoom(c.dataset.t, c.dataset.id); }, 420);
  }, true);
  ['pointerup', 'pointercancel', 'pointermove'].forEach(ev => document.addEventListener(ev, e => { if (ev === 'pointermove' && pressEl && Math.abs(e.movementX) + Math.abs(e.movementY) < 6) return; clearTimeout(pressT); pressEl = null; }, true));
  document.addEventListener('click', e => { if (swallow) { e.stopPropagation(); e.preventDefault(); swallow = false; } }, true);
  function openZoom(t, id) {
    const D = cardDef(t); const z = $('#zoom'); z.innerHTML = '';
    let c = { t, id }; if (view && id) { const all = []; const scan = zs => { for (const k in zs) (zs[k].cards || []).forEach(x => all.push(x)); }; scan(view.shared); view.players.forEach(p => scan(p.zones)); const f = all.find(x => x.id === id); if (f) c = f; }
    const ce = cardEl(c, 'big'); z.appendChild(ce);
    z.appendChild(h('h2', '', esc(tx(D.name))));
    if (D.text) z.appendChild(h('div', 'zt', esc(tx(D.text))));
    if (D.rule && tx(D.rule) !== tx(D.text)) z.appendChild(h('div', 'zt zr', '<b>' + esc(T('in_this_game')) + '</b> ' + esc(tx(D.rule))));
    if (D.count != null && D.count !== 1) z.appendChild(h('div', 'dim', '×' + esc(typeof D.count === 'object' ? (D.count.default || '') : D.count)));
    z.classList.remove('hide'); sizeVars(z);
    setTimeout(() => { z.onpointerdown = ev => { ev.stopPropagation(); swallow = true; closeZoom(); }; }, 50);
  }
  function closeZoom() { const z = $('#zoom'); z.classList.add('hide'); z.onpointerdown = null; }

  /* ---------- text formatting ---------- */
  function fmt(f) {
    if (!f) return '';
    if (typeof f === 'string' || !('x' in f)) return tx(f);
    let s = tx(f.x);
    for (const k in f.a) {
      const a = f.a[k]; let v;
      if (a.k === 'p') v = (a.v || []).map(p => pname(p)).join(', ');
      else if (a.k === 'c') v = (a.v || []).map(t => tx(cardDef(t).name)).join(', ');
      else if (a.k === 'pc') v = (a.v || []).map(t => tx((I.pieces[t] || { name: t }).name)).join(', ');
      else if (a.k === 's') v = spaceName(a.v);
      else v = Array.isArray(a.v) ? a.v.join(', ') : (a.v != null && I.cards[a.v] ? tx(I.cards[a.v].name) : a.v);
      s = s.split('{' + k + '}').join(v);
    }
    return s;
  }
  function pname(p) { if (!view || !view.players[p]) return '?'; return view.players[p].name + (p === view.seat ? ' (' + T('you') + ')' : ''); }
  function varBadges(vars, defs) {
    let s = '';
    for (const k in vars) {
      const D = defs[k]; if (!D || D.show === false || D.sheet || (D.label == null && D.icon == null && !D.show)) continue;
      const v = vars[k];
      if (D.flag) { if (v) s += '<span class="var">' + esc(D.icon || '') + ' ' + esc(tx(D.label)) + '</span>'; continue; }
      if (typeof v === 'object' && v !== null) continue;
      s += '<span class="var">' + esc(D.icon || '') + ' ' + (D.icon ? '' : esc(tx(D.label)) + ' ') + '<b>' + esc(v === true ? '✓' : v === false ? '✗' : v) + '</b></span>';
    }
    return s;
  }

  /* ---------- game drawing ---------- */
  /* card animations (FLIP): remember where every visible card was, draw the new view, then slide each card from its old
     place to the new one; cards that just appeared (drawn from a hidden pile) grow in */
  function drawGame() {
    const anim = set.anim !== false && !(G.matchMedia && G.matchMedia('(prefers-reduced-motion: reduce)').matches) && $('#game').classList.contains('on');
    const before = {};
    if (anim) $$('#game .card[data-id]').forEach(e => { if (!e.closest('#zoom,#overlay,#sheet')) before[e.dataset.id] = e.getBoundingClientRect(); });
    drawGameInner();
    if (!anim || !Object.keys(before).length) return;
    $$('#game .card[data-id]').forEach(e => {
      if (e.closest('#zoom,#overlay,#sheet') || !e.animate) return;
      const r0 = before[e.dataset.id], r1 = e.getBoundingClientRect();
      try {
        if (r0) {
          const dx = r0.left - r1.left, dy = r0.top - r1.top, sc = r1.width ? r0.width / r1.width : 1;
          if (Math.abs(dx) + Math.abs(dy) > 3 || Math.abs(sc - 1) > 0.05)
            e.animate([{ transform: 'translate(' + dx + 'px,' + dy + 'px) scale(' + sc + ')', zIndex: 5 }, { transform: 'none', zIndex: 5 }], { duration: 320, easing: 'cubic-bezier(.2,.8,.2,1)' });
        } else e.animate([{ opacity: 0, transform: 'translateY(-14px) scale(.85)' }, { opacity: 1, transform: 'none' }], { duration: 260, easing: 'ease-out' });
      } catch (x) { }
    });
  }
  function drawGameInner() {
    if (!view) return;
    const v = view, me = v.seat;
    $('#tbTitle').textContent = tx(def.title);
    $('#tbInfo').textContent = (def.round ? T('round', { n: v.round }) + ' · ' : '') + T('turn', { n: v.turnNo });
    // opponents (start after me)
    const O = $('#opps'); O.innerHTML = '';
    const n = v.players.length, order = [];
    for (let k = 1; k <= n; k++) { const p = (Math.max(me, 0) + k) % n; if (p !== me) order.push(p); }
    const pickable = v.choice && v.choice.kind === 'player' ? v.choice.opts.map(o => o.p) : [];
    for (const p of order) O.appendChild(chip(p, pickable));
    // center
    const C = $('#center'); C.innerHTML = '';
    const gv = varBadges(v.vars, I.gvars); if (gv) C.appendChild(h('div', 'gvars', gv));
    if (def.board) C.appendChild(drawBoard());
    for (const Z of def.zones) {
      if (Z.scope === 'player' || Z.hidden) continue;
      const z = v.shared[Z.id]; if (!z) continue;
      C.appendChild(zoneEl(Z, z, 'tw'));
    }
    if (lastRoll && Date.now() - lastRoll.at < 60000) { const d = h('div', 'zone'); d.innerHTML = '<div class="zt">' + esc(pname(lastRoll.p)) + '</div>'; d.appendChild(diceEl(lastRoll.r, true)); C.appendChild(d); }
    // mine
    const M = $('#mine'); M.innerHTML = ''; const H = $('#hand'); H.innerHTML = '';
    if (me >= 0) {
      const P = v.players[me];
      const top = h('div', 'chip' + (v.turnPlayer === me ? ' turn' : '') + (P.out ? ' out' : '')); top.id = 'chip' + me;
      top.innerHTML = '<div class="nm"><span class="av" style="background:' + COLORS[me % COLORS.length] + '">' + esc(P.name[0]) + '</span>' + esc(P.name) + '</div><div class="vars">' + varBadges(P.vars, I.pvars) + '</div>';
      if (pickable.includes(me)) { top.classList.add('pick'); top.onclick = () => answerOpt(pickable.indexOf(me)); }
      M.appendChild(top);
      for (const Z of def.zones) {
        if (Z.scope !== 'player' || Z.hidden) continue;
        const z = P.zones[Z.id];
        const isHand = Z.layout === 'hand' || (!Z.layout && (Z.show || 'owner') === 'owner');
        if (isHand) H.appendChild(zoneEl(Z, z, 'h', true));
        else if (z.n || Z.layout !== 'hideEmpty') M.appendChild(zoneEl(Z, z, 'tw', true));
      }
    }
    sizeVars(document.getElementById('game'));
    drawPrompt();
  }
  function chip(p, pickable) {
    const v = view, P = v.players[p];
    const c = h('div', 'chip' + (v.turnPlayer === p ? ' turn' : '') + (P.out ? ' out' : '')); c.id = 'chip' + p;
    const seatInfo = lobby && lobby.seats[p];
    const status = seatInfo ? (seatInfo.bot ? '🤖' : !seatInfo.online ? '⚠' : '') + (seatInfo.auto ? '🤖' : '') : '';
    const waiting = v.waiting && v.waiting.includes(p) ? ' ⏳' : '';
    c.innerHTML = '<div class="nm"><span class="av" style="background:' + COLORS[p % COLORS.length] + '">' + esc((P.name || '?')[0]) + '</span>' + esc(P.name) + ' ' + status + waiting + '</div><div class="vars">' + varBadges(P.vars, I.pvars) + '</div>';
    for (const Z of def.zones) {
      if (Z.scope !== 'player' || Z.hidden) continue;
      const z = P.zones[Z.id]; if (!z || (!z.n && Z.layout !== 'always')) continue;
      const r = h('div', 'zrow'); r.appendChild(h('span', 'zl', esc(tx(Z.label || Z.id))));
      if (z.cards) { const show = Z.layout === 'pile' ? z.cards.slice(-1) : z.cards.slice(-6); show.forEach(cd => r.appendChild(cardEl(cd, 'm'))); if (z.n > show.length) r.appendChild(h('span', 'zl', '+' + (z.n - show.length))); }
      else { r.appendChild(cardEl(null, 'm')); r.appendChild(h('span', 'zl', '×' + z.n)); }
      c.appendChild(r);
    }
    if (pickable.includes(p)) { c.classList.add('pick'); c.onclick = () => answerOpt(pickable.indexOf(p)); }
    return c;
  }
  function zoneEl(Z, z, size, mine) {
    const d = h('div', 'zone'); d.dataset.zone = Z.id;
    d.appendChild(h('div', 'zt', esc(tx(Z.label || Z.id)) + (z.cards ? '' : ' · ' + z.n)));
    const cs = h('div', 'cards'); d.appendChild(cs);
    const ch = view.choice;
    const inline = ch && (ch.kind === 'card' || ch.kind === 'cards') && ch.zone === Z.id && mine && ch.opts.every(o => o.id && z.cards && z.cards.some(c => c.id === o.id));
    if (z.cards) {
      const list = Z.layout === 'pile' ? z.cards.slice(-1) : Z.layout === 'stack' ? z.cards.slice(-1) : z.cards;
      list.forEach(cd => {
        const e = cardEl(cd, size === 'h' ? 'h' : '');
        if (inline) {
          const k = ch.opts.findIndex(o => o.id === cd.id);
          if (k >= 0) { e.classList.add('can'); if (selected.includes(k)) e.classList.add('sel'); e.onclick = () => pickInline(k); }
          else e.classList.add('dimmed');
        }
        cs.appendChild(e);
      });
      if ((Z.layout === 'pile' || Z.layout === 'stack') && z.n > 1) { const w = h('div', 'stack'); const last = cs.lastChild; if (last) { cs.removeChild(last); w.appendChild(last); w.appendChild(h('span', 'n', z.n)); cs.appendChild(w); } }
      if (!z.cards.length) cs.appendChild(h('div', 'dim', '—'));
    } else if (z.top !== undefined) {
      const w = h('div', 'stack'); w.appendChild(z.top ? cardEl(z.top) : h('div', 'dim', '—')); w.appendChild(h('span', 'n', z.n)); cs.appendChild(w);
    } else {
      const w = h('div', 'stack'); w.appendChild(z.n ? cardEl(null, size === 'h' ? 'h' : '') : h('div', 'dim', '—')); if (z.n) w.appendChild(h('span', 'n', z.n)); cs.appendChild(w);
    }
    if (inline) d.dataset.inline = '1';
    return d;
  }
  function diceEl(r, small) { const d = h('div', 'dice'); r.forEach(x => { const e = h('div', 'die', esc(x)); if (small) { e.style.width = e.style.height = '34px'; e.style.fontSize = '1.1em'; } d.appendChild(e); }); return d; }

  /* ---------- choices ---------- */
  function drawPrompt() {
    const v = view, P = $('#prompt'), txt = $('#pText'), B = $('#pBtns'); B.innerHTML = '';
    P.classList.remove('me');
    if (v.err) { txt.textContent = '⚠ ' + T('error') + ': ' + v.err; closeSheet(); return; }
    if (v.over) { txt.textContent = T('game_over'); closeSheet(); return; }
    const ch = v.choice;
    if (!ch) {
      closeSheet(); selected = [];
      const w = (v.waiting || []).map(p => v.players[p].name).join(', ');
      txt.textContent = w ? T('waiting_for', { who: w }) : '…';
      return;
    }
    P.classList.add('me');
    const key = view.pn + ':' + ch.kind;
    if (key !== pendingKey) { pendingKey = key; selected = []; }
    txt.textContent = fmt(ch.prompt) || defaultPrompt(ch);
    if (ch.kind === 'cards') txt.textContent += ' · ' + (ch.min === ch.max ? T('choose_n', { n: ch.min }) : T('choose_range', { a: ch.min, b: ch.max })) + ' (' + selected.length + ')';
    const inline = !!document.querySelector('#game [data-inline]') || ((ch.kind === 'space' || ch.kind === 'piece') && !!document.querySelector('#game .board .can'));
    if (ch.optional) { const b = h('button', 'btn small', esc(ch.passLabel ? tx(ch.passLabel) : T('pass'))); b.onclick = () => send(-1); B.appendChild(b); }
    if (inline) {
      closeSheet();
      if (ch.kind === 'cards' || selected.length) { const ok = h('button', 'btn small main', esc(T('confirm'))); ok.disabled = ch.kind === 'cards' ? (selected.length < ch.min || selected.length > ch.max) : !selected.length; ok.onclick = () => send(ch.kind === 'cards' ? selected.slice().sort((a, b) => a - b) : selected[0]); B.appendChild(ok); }
      return;
    }
    if (ch.kind === 'player' && !$('#sheet').classList.contains('hide') === false) { /* chips are pickable too, but also show a sheet */ }
    openSheet(ch);
  }
  function defaultPrompt(ch) { return ch.kind === 'player' ? T('choose_player') : ch.kind === 'card' || ch.kind === 'cards' ? T('choose_card') : T('choose'); }
  function pickInline(k) {
    const ch = view.choice; Audio2.play('click');
    if (ch.kind === 'cards') { const i = selected.indexOf(k); if (i >= 0) selected.splice(i, 1); else if (selected.length < ch.max) selected.push(k); }
    else { if (selected[0] === k) { send(k); return; } selected = [k]; }
    drawGame();
  }
  function openSheet(ch) {
    const S = $('#sheet'); S.innerHTML = ''; S.classList.remove('hide');
    S.appendChild(h('h3', '', esc(fmt(ch.prompt) || defaultPrompt(ch))));
    const box = h('div', 'opts'); S.appendChild(box);
    ch.opts.forEach((o, k) => {
      let el;
      if (o.blind || o.t) {
        el = h('div', 'ccol'); const c = cardEl(o.blind ? null : { id: o.id, t: o.t }, 'h');
        if (selected.includes(k)) c.classList.add('sel');
        c.classList.add('can'); el.appendChild(c);
        if (o.t && !o.id) el.appendChild(h('span', '', esc(tx(cardDef(o.t).name))));
        c.onclick = () => { if (ch.kind === 'cards') { const i = selected.indexOf(k); if (i >= 0) selected.splice(i, 1); else if (selected.length < ch.max) selected.push(k); openSheet(ch); drawPromptButtons(ch); } else send(k); };
      } else if (o.p != null) {
        el = h('button', 'btn' + (selected.includes(k) ? ' main' : ''), '<span class="av" style="background:' + COLORS[o.p % COLORS.length] + '">' + esc((view.players[o.p].name || '?')[0]) + '</span> ' + esc(pname(o.p)));
        el.onclick = () => { if (ch.kind === 'cards') { const i = selected.indexOf(k); if (i >= 0) selected.splice(i, 1); else if (selected.length < ch.max) selected.push(k); openSheet(ch); drawPromptButtons(ch); } else send(k); };
      }
      else if (o.n != null) { el = h('button', 'btn', esc(o.n)); el.style.minWidth = '22%'; el.onclick = () => send(k); }
      else {
        el = h('button', 'btn' + (selected.includes(k) ? ' main' : ''), (o.img ? '<img src="game/' + esc(o.img) + '" style="height:1.4em;vertical-align:middle"> ' : '') + esc(tx(o.label)));
        // several values (e.g. dice to keep): tap to select, then Confirm
        el.onclick = () => { if (ch.kind === 'cards') { const i = selected.indexOf(k); if (i >= 0) selected.splice(i, 1); else if (selected.length < ch.max) selected.push(k); openSheet(ch); drawPromptButtons(ch); } else send(k); };
      }
      box.appendChild(el);
    });
    const row = h('div', 'row');
    if (ch.optional) { const b = h('button', 'btn', esc(ch.passLabel ? tx(ch.passLabel) : T('pass'))); b.onclick = () => send(-1); row.appendChild(b); }
    if (ch.kind === 'cards') { const ok = h('button', 'btn main', esc(T('confirm'))); ok.disabled = selected.length < ch.min || selected.length > ch.max; ok.onclick = () => send(selected.slice().sort((a, b) => a - b)); row.appendChild(ok); }
    const peek = h('button', 'btn', '👁'); peek.style.flex = '0'; peek.onclick = () => { S.classList.add('hide'); setTimeout(() => { if (view && view.choice) S.classList.remove('hide'); }, 2500); }; row.appendChild(peek);
    S.appendChild(row); sizeVars(S);
  }
  function drawPromptButtons(ch) { drawPrompt(); }
  function closeSheet() { $('#sheet').classList.add('hide'); }
  function answerOpt(k) { send(k); }
  function send(a) {
    if (!sess || !view || !view.choice) return;
    Audio2.play('card');
    selected = []; closeSheet();
    if (view.choice.kind === 'card' && typeof a === 'number' && view.choice.opts[a]) recordCard(view.choice.opts[a].t);
    sess.localAnswer(a, view.pn);
  }

  /* ---------- events (sounds, dice, reveals, game over) ---------- */
  let lastRoll = null, lastRecorded = null;
  function events() {
    const v = view; if (!v) return;
    for (const e of v.ev) {
      if (e.s <= lastSeq) continue;
      switch (e.k) {
        case 'move': case 'deal': Audio2.play('card'); break;
        case 'piece': Audio2.play(e.to == null ? 'out' : 'click'); break;
        case 'shuffle': Audio2.play('shuffle'); break;
        case 'roll': Audio2.play('dice'); lastRoll = { p: e.p, r: e.r, at: Date.now() }; queueOverlay(() => { const o = $('#overlay'); o.innerHTML = '<h2>🎲 ' + esc(pname(e.p)) + '</h2>'; o.appendChild(diceEl(e.r)); return 1300; }); break;
        case 'reveal': Audio2.play('reveal'); queueOverlay(() => { const o = $('#overlay'); o.innerHTML = '<h2>' + esc(e.text ? fmt(e.text) : T('revealed') + ': ' + pname(e.p)) + '</h2>'; const cs = h('div', 'cards'); e.cards.forEach(c => cs.appendChild(cardEl(c, 'h'))); o.appendChild(cs); sizeVars(o); return 0; }); break;
        case 'out': Audio2.play('out'); break;
        case 'turn': if (e.p === v.seat && !v.over) { Audio2.play('turn'); toast(T('your_turn')); } break;
        case 'round': if (e.n > 1) toast(T('round', { n: e.n }), 1600); break;
        case 'roundWin': toast(T('round_win') + ': ' + e.w.map(pname).join(', '), 2400); Audio2.play('good'); break;
        case 'sfx': Audio2.play(e.n); break;
        case 'over': { const key = (sess && (sess.room || (sess.lobby && sess.lobby.room))) + ':' + (lobby ? lobby.gid : 0); if (key !== lastRecorded) { lastRecorded = key; recordGame(v); } queueOverlay(() => gameOverOverlay()); } Audio2.play(v.winners.includes(v.seat) ? 'win' : 'lose'); break;
      }
    }
    lastSeq = v.seq;
  }
  function queueOverlay(f) { overlayQ.push(f); if ($('#overlay').classList.contains('hide')) nextOverlay(); }
  function nextOverlay() {
    const o = $('#overlay'); clearTimeout(o.tm);
    const f = overlayQ.shift();
    if (!f) { o.classList.add('hide'); return; }
    o.classList.remove('hide');
    const auto = f();
    if (auto) { o.onclick = null; o.tm = setTimeout(nextOverlay, auto); }
    else if (!o.querySelector('.keep')) { const b = h('button', 'btn main', esc(T('ok'))); b.onclick = ev => { ev.stopPropagation(); nextOverlay(); }; o.appendChild(b); }
  }
  function gameOverOverlay() {
    const v = view, o = $('#overlay');
    const W = v.winners || [];
    o.innerHTML = '<h2>' + esc(T('game_over')) + '</h2><div style="font-size:1.3em">' + (W.length ? (W.includes(v.seat) ? '🏆 ' + esc(T('you_win')) + '<br>' : '') + esc(T(W.length > 1 ? 'winners' : 'winner')) + ': <b>' + W.map(p => esc(v.players[p].name)).join(', ') + '</b>' : esc(T('no_winner'))) + '</div>';
    const row = h('div', 'row keep');
    if (sess && sess.isHost) { const r = h('button', 'btn main', esc(T('rematch'))); r.onclick = () => { o.classList.add('hide'); sess.rematch(); }; row.appendChild(r); }
    const l = h('button', 'btn', esc(T('leave'))); l.onclick = () => { o.classList.add('hide'); if (sess) sess.leave(sess.isHost); sess = null; view = null; home(); }; row.appendChild(l);
    const k = h('button', 'btn', esc(T('ok'))); k.onclick = () => nextOverlay(); row.appendChild(k);
    o.appendChild(row);
    return 0;
  }

  /* ---------- menus ---------- */
  function wire() {
    $$('[data-go]').forEach(b => b.onclick = () => home());
    // score sheet: player values marked "sheet": true, one row per value, one column per player (e.g. Yahtzee boxes)
    $('#bSheet').onclick = () => {
      if (!view) return;
      const keys = Object.keys(I.pvars).filter(k => I.pvars[k].sheet);
      const o = $('#overlay'); overlayQ.unshift(() => {
        let t = '<h2>' + esc(T('sheet')) + '</h2><table class="sheet"><tr><th></th>' + view.players.map(P => '<th>' + esc(P.name) + '</th>').join('') + '</tr>';
        for (const k of keys) {
          const D = I.pvars[k];
          t += '<tr><td>' + esc(D.icon || '') + ' ' + esc(tx(D.label || k)) + '</td>' + view.players.map(P => { const v = P.vars[k]; return '<td>' + (v == null || v === '' ? '–' : esc(v === true ? '✓' : v === false ? '✗' : v)) + '</td>'; }).join('') + '</tr>';
        }
        o.innerHTML = t + '</table>'; return 0;
      }); nextOverlay();
    };
    $('#bLog').onclick = () => {
      const o = $('#overlay'); overlayQ.unshift(() => {
        o.innerHTML = '<h2>' + esc(T('log')) + '</h2>';
        const L = h('div', 'log'); (view ? view.log : []).slice().reverse().forEach(l => L.appendChild(h('div', '', esc(fmt(l))))); o.appendChild(L); return 0;
      }); nextOverlay();
    };
    $('#bVoice').onclick = () => {
      const S = $('#sheet'); S.innerHTML = '<h3>' + esc(T('voice')) + '</h3>'; const r = h('div', 'row'); S.appendChild(r); voiceRow(r);
      const hr = h('div', 'row'); const hb = h('button', 'btn', (Voice.hear ? '🔊 ' : '🔇 ') + esc(T('hear'))); hb.onclick = () => { Voice.hear = !Voice.hear; Voice.saveSet(); hb.innerHTML = (Voice.hear ? '🔊 ' : '🔇 ') + esc(T('hear')); }; hr.appendChild(hb);
      const cl = h('button', 'btn main', esc(T('ok'))); cl.onclick = () => { closeSheet(); if (view && view.choice) drawPrompt(); }; hr.appendChild(cl); S.appendChild(hr);
      S.classList.remove('hide');
    };
    $('#bMenu').onclick = () => {
      const S = $('#sheet'); S.innerHTML = ''; const box = h('div', 'opts');
      const add = (label, f) => { const b = h('button', 'btn', esc(label)); b.onclick = () => { closeSheet(); f(); }; box.appendChild(b); };
      add(T('rules'), () => rules(true)); add(T('settings'), () => settings(true));
      if (view) add('⚑ ' + T('rulebug'), ruleBug);
      add(T('leave'), leaveMenu);
      add(T('cancel'), () => { if (view && view.choice) drawPrompt(); });
      S.appendChild(box); S.classList.remove('hide');
    };
    const ptt = $('#ptt');
    const down = e => { e.preventDefault(); Voice.talking = true; ptt.classList.add('on'); }, up = () => { Voice.talking = false; ptt.classList.remove('on'); };
    ptt.addEventListener('pointerdown', down); ptt.addEventListener('pointerup', up); ptt.addEventListener('pointercancel', up); ptt.addEventListener('pointerleave', up);
  }
  // "This rule is wrong": what the player says should have happened, with the last moves, goes to the Studio
  // (from the PC playtest straight to the Studio; on a phone it is copied or shared, to paste into the Studio)
  function ruleBug() {
    const S = $('#sheet'); S.innerHTML = '<h3>' + esc(T('rulebug_q')) + '</h3>';
    const ta = h('textarea', 'bugtext'); ta.rows = 4; ta.placeholder = T('rulebug_ph'); S.appendChild(ta);
    const box = h('div', 'opts');
    const send = h('button', 'btn main', esc(T('rulebug_send')));
    send.onclick = async () => {
      const what = ta.value.trim(); if (!what) { ta.focus(); return; }
      const lines = (view && view.log ? view.log : []).slice(-25).map(l => { try { return fmt(l); } catch (e) { return ''; } }).filter(x => x);
      const rep = { game: def.id, title: tx(def.title), what, when: new Date().toISOString(), version: (window.AB && AB.appVersion) ? AB.appVersion() : null,
        players: view ? view.players.map(P => P.name) : [], turn: view ? view.turnNo : null, choice: view && view.choice ? (view.choice.prompt || '') : '', log: lines };
      const text = 'RULE PROBLEM in ' + tx(def.title) + ': ' + what + '\nLast moves:\n' + lines.slice(-12).join('\n');
      closeSheet();
      let sent = false;
      if (/^https?:/.test(location.protocol) && /^(localhost|127\.|\[::1\])/.test(location.hostname)) {
        try { const r = await fetch('/api/rulebug', { method: 'POST', body: JSON.stringify(rep) }); sent = r.ok; } catch (e) { sent = false; }
      }
      if (sent) { toast(T('rulebug_sent'), 4000); }
      else {
        try { if (navigator.share) { await navigator.share({ text }); sent = true; } } catch (e) { }
        if (!sent) { try { await navigator.clipboard.writeText(text); sent = true; } catch (e) { } }
        toast(sent ? T('rulebug_copied') : text, sent ? 5000 : 12000);
      }
      if (view && view.choice) drawPrompt();
    };
    const no = h('button', 'btn', esc(T('cancel'))); no.onclick = () => { closeSheet(); if (view && view.choice) drawPrompt(); };
    box.appendChild(send); box.appendChild(no); S.appendChild(box); S.classList.remove('hide'); ta.focus();
  }
  function leaveMenu() {
    const S = $('#sheet'); S.innerHTML = '<h3>' + esc(T('sure_leave')) + '</h3>'; const box = h('div', 'opts');
    const add = (label, f, main) => { const b = h('button', 'btn' + (main ? ' main' : ''), esc(label)); b.onclick = () => { closeSheet(); f(); }; box.appendChild(b); };
    if (sess && sess.isHost && sess.mode !== 'solo') { add(T('leave_resume'), () => { sess.leave(false); sess = null; view = null; home(); }); add(T('end_game'), () => { sess.leave(true); sess = null; view = null; home(); }); }
    else if (sess && sess.isHost) add(T('leave'), () => { sess.leave(false); sess = null; view = null; home(); });
    else add(T('leave'), () => { if (sess) sess.leave(!(view && !view.over)); sess = null; view = null; home(); });
    add(T('cancel'), () => { if (view && view.choice) drawPrompt(); }, true);
    S.appendChild(box); S.classList.remove('hide');
  }
  let returnTo = null;
  function rules(fromGame) {
    returnTo = fromGame ? $('.screen.on').id : null;
    translateStatic(); show('rules');
    const tabs = [];
    if (def.rulesText) tabs.push(['quick', T('quick_rules')]);
    if (def.rulebook && def.rulebook.length) tabs.push(['book', T('rulebook')]);
    tabs.push(['cards', T('cards')]);
    const showTab = t => {
      const B = $('#rBody'); B.innerHTML = '';
      if (t === 'quick') tx(def.rulesText).split(/\n\s*\n/).forEach(p => B.appendChild(h('p', '', esc(p).replace(/\n/g, '<br>'))));
      else if (t === 'book') pageViewer(B, def.rulebook);
      else { const box = h('div', 'cards'); box.style.cssText = 'display:flex;flex-wrap:wrap;gap:8px;justify-content:center'; (def.cards || []).forEach(c => { const col = h('div', 'ccol'); col.style.cssText = 'display:flex;flex-direction:column;align-items:center;font-size:.8em;max-width:var(--hw)'; col.appendChild(cardEl({ t: c.id }, 'h')); col.appendChild(h('span', '', esc(tx(c.name)) + (c.count > 1 ? ' ×' + c.count : ''))); box.appendChild(col); }); B.appendChild(box); sizeVars(B); }
    };
    seg($('#rTabs'), tabs, tabs[0][0], showTab); showTab(tabs[0][0]);
    $('#rBack').onclick = () => { if (returnTo) { show(returnTo); if (returnTo === 'game') drawGame(); } else home(); };
  }
  function pageViewer(B, pages) {
    let k = 0; const wrap = h('div', 'pages'); B.appendChild(wrap);
    const nav = h('div', 'row'); B.appendChild(nav);
    const img = h('img'); wrap.appendChild(img);
    let sc = 1, x = 0, y = 0, base = 1;
    const apply = () => { img.style.transform = 'translate(' + x + 'px,' + y + 'px) scale(' + sc * base + ')'; };
    const load = () => { img.onload = () => { base = wrap.clientWidth / img.naturalWidth; sc = 1; x = 0; y = 0; apply(); }; img.src = 'game/' + pages[k]; lbl.textContent = (k + 1) + ' / ' + pages.length; };
    const prev = h('button', 'btn', '◀'), lbl = h('span', 'dim'), next = h('button', 'btn', '▶'), zi = h('button', 'btn', '+'), zo = h('button', 'btn', '−');
    lbl.style.alignSelf = 'center';
    prev.onclick = () => { if (k > 0) { k--; load(); } }; next.onclick = () => { if (k < pages.length - 1) { k++; load(); } };
    zi.onclick = () => { sc = Math.min(6, sc * 1.4); apply(); }; zo.onclick = () => { sc = Math.max(1, sc / 1.4); if (sc === 1) { x = 0; y = 0; } apply(); };
    [prev, lbl, next, zo, zi].forEach(e => nav.appendChild(e));
    const pts = new Map(); let lastDist = 0, lastTap = 0;
    wrap.onpointerdown = e => { wrap.setPointerCapture(e.pointerId); pts.set(e.pointerId, { x: e.clientX, y: e.clientY }); if (Date.now() - lastTap < 300) { sc = sc > 1 ? 1 : 2.5; if (sc === 1) { x = 0; y = 0; } apply(); } lastTap = Date.now(); };
    wrap.onpointermove = e => {
      const p = pts.get(e.pointerId); if (!p) return;
      if (pts.size === 1) { x += e.clientX - p.x; y += e.clientY - p.y; }
      pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (pts.size === 2) { const [a, b] = [...pts.values()]; const d = Math.hypot(a.x - b.x, a.y - b.y); if (lastDist) sc = Math.max(1, Math.min(6, sc * d / lastDist)); lastDist = d; }
      apply();
    };
    wrap.onpointerup = wrap.onpointercancel = e => { pts.delete(e.pointerId); lastDist = 0; };
    load();
  }
  function settings(fromGame) {
    returnTo = fromGame ? $('.screen.on').id : null;
    translateStatic(); show('settings');
    $('#sName').value = set.name;
    seg($('#sLang'), I18N.langs.map(l => [l, l.toUpperCase()]), I18N.lang, l => { I18N.set(l); translateStatic(); });
    $('#sMusic').value = Audio2.musicVol; $('#sSfx').value = Audio2.sfxVol; $('#sVVol').value = Voice.vol;
    $('#sMusic').oninput = e => { Audio2.musicVol = +e.target.value; Audio2.apply(); Audio2.save(); };
    $('#sSfx').oninput = e => { Audio2.sfxVol = +e.target.value; Audio2.apply(); Audio2.save(); };
    $('#sVVol').oninput = e => { Voice.vol = +e.target.value; Voice.saveSet(); };
    seg($('#sSpeed'), [[0.6, T('slow')], [1, T('normal')], [2, T('fast')]], set.botSpeed, v => { set.botSpeed = v; saveSet(); });
    seg($('#sVoice'), [['off', T('voice_off')], ['ptt', T('voice_ptt')], ['open', T('voice_open')]], Voice.mode, v => Voice.setMode(v).then(updPtt));
    seg($('#sTable'), [['game', T('tbl_game')], ['felt', T('tbl_felt')], ['wood', T('tbl_wood')], ['dark', T('tbl_dark')], ['blue', T('tbl_blue')]],
      set.table || (def.theme && def.theme.table) || 'game', v => { set.table = v; saveSet(); applyTable(); });
    seg($('#sAnim'), [[true, T('on')], [false, T('off')]], set.anim !== false, v => { set.anim = v; saveSet(); });
    if (G.AndroidBridge && G.AndroidBridge.cfgValue && G.AndroidBridge.cfgValue('update') && !$('#sUpd')) {
      const b = h('button', 'btn', esc(T('upd_check'))); b.id = 'sUpd'; b.onclick = () => checkAppUpdate(true);
      $('#sBack').parentNode.insertBefore(b, $('#sBack'));
    }
    $('#sBack').onclick = () => { const n = $('#sName').value.trim(); if (n) set.name = n.slice(0, 20); saveSet(); if (returnTo) { show(returnTo); if (returnTo === 'game') drawGame(); } else home(); };
  }

  // test hooks (used by the Studio's automatic playtest)
  G.BGS_TEST = { get view() { return view; }, get sess() { return sess; }, send, startHost, home };
  window.addEventListener('load', boot);
})(window);
