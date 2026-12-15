// Multiplayer test: host + 2 guests over local brokers. Password lobby, voice (fake mic), drop -> bot -> rejoin, game to the end.
const { chromium } = require('playwright');
const URL = process.argv[2] || 'http://localhost:8765/';
const ok = [], bad = [];
const check = (c, m) => (c ? ok : bad).push(m);
(async () => {
  const b = await chromium.launch({ args: ['--use-fake-ui-for-media-stream', '--use-fake-device-for-media-stream', '--autoplay-policy=no-user-gesture-required'] });
  async function phone(name, cid) {
    const ctx = await b.newContext({ viewport: { width: 400, height: 800 }, permissions: ['microphone'] });
    const p = await ctx.newPage();
    p.errs = []; p.on('pageerror', e => p.errs.push(e.message));
    await p.addInitScript(([name, cid]) => {
      window.BGS_BROKERS = ['ws://localhost:8881', 'ws://localhost:8882', 'ws://localhost:8883'];
      if (!localStorage.getItem('bgs_set')) localStorage.setItem('bgs_set', JSON.stringify({ name, cid, botSpeed: 20 }));
      localStorage.setItem('bgs_lang', 'en');
    }, [name, cid]);
    await p.goto(URL); await p.waitForTimeout(500);
    p.ctx = ctx; return p;
  }
  const H = await phone('Hostie', 'h1'), A = await phone('Alice', 'a1'), C = await phone('Carl', 'c1');
  // host creates a password lobby
  await H.click('#homeMenu .btn:has-text("Host a game")');
  await H.fill('#hName', 'Test table'); await H.fill('#hPass', 'pw');
  await H.click('#hGo'); await H.waitForTimeout(1500);
  // guest finds it
  await A.click('#homeMenu .btn:has-text("Find games")');
  await A.waitForSelector('#fList .item', { timeout: 15000 });
  check((await A.textContent('#fList')).includes('Test table') && (await A.textContent('#fList')).includes('🔒'), 'lobby listed with lock');
  // wrong password
  let alerted = '';
  for (const P of [A, C]) { P.dlg = []; P.on('dialog', d => { if (d.type() === 'alert') alerted = d.message(); const v = P.dlg.shift(); d.accept(v === undefined ? '' : v).catch(() => { }); }); }
  A.dlg.push('nope');
  await A.click('#fList .btn');
  await A.waitForTimeout(3000);
  check(/wrong/i.test(alerted), 'wrong password rejected (' + alerted + ')');
  // right password
  await A.click('#homeMenu .btn:has-text("Find games")'); await A.waitForSelector('#fList .item', { timeout: 15000 });
  A.dlg = ['pw']; await A.click('#fList .btn');
  await A.waitForSelector('#lSeats .item >> nth=1', { timeout: 10000 });
  await C.click('#homeMenu .btn:has-text("Find games")'); await C.waitForSelector('#fList .item', { timeout: 15000 });
  C.dlg = ['pw']; await C.click('#fList .btn');
  await H.waitForFunction(() => document.querySelectorAll('#lSeats .item').length === 3, null, { timeout: 10000 });
  check(true, '3 players in lobby');
  // voice: host always-on with fake mic -> others receive frames
  const got = await A.evaluate(() => { window.__v = 0; const o = Voice.receive; Voice.receive = (s, d) => { window.__v++; o.call(Voice, s, d); }; return true; });
  await H.evaluate(() => Voice.setMode('open'));
  await H.waitForTimeout(2500);
  const frames = await A.evaluate(() => window.__v);
  check(frames > 3, 'voice frames received: ' + frames);
  await H.evaluate(() => Voice.setMode('off'));
  // start
  await H.click('#lStart');
  await Promise.all([H, A, C].map(p => p.waitForSelector('#game.on', { timeout: 10000 })));
  check(true, 'game started on all phones');
  // play: everybody answers randomly; drop Carl for 40 s in the middle
  const phones = [H, A, C];
  let dropped = false, rejoined = false, botTook = false, t0 = Date.now();
  async function act(p) {
    try {
      const st = await p.evaluate(() => { const v = BGS_TEST.view; return v && { over: v.over, choice: !!v.choice, err: v.err }; });
      if (!st) return null;
      if (st.err) { bad.push('engine error ' + st.err); return 'over'; }
      if (st.over) return 'over';
      if (await p.isVisible('#overlay')) { const ok = await p.$('#overlay .btn.main'); if (ok) await ok.click({ timeout: 800 }).catch(() => { }); return; }
      if (!st.choice) return;
      if (await p.isVisible('#sheet')) { const c = await p.$$('#sheet .opts .card.can, #sheet .opts .btn'); if (c.length) await c[Math.floor(Math.random() * c.length)].click({ timeout: 800 }).catch(() => { }); }
      else { const c = await p.$$('#game .card.can'); if (c.length) { await c[Math.floor(Math.random() * c.length)].click({ timeout: 800 }).catch(() => { }); await p.waitForTimeout(80); const s = await p.$('#game .card.sel'); if (s) await s.click({ timeout: 800 }).catch(() => { }); } }
    } catch (e) { }
  }
  let over = false;
  for (let i = 0; i < 4000 && !over && Date.now() - t0 < 420000; i++) {
    if (!dropped && i === 30) { await C.ctx.setOffline(true); await C.evaluate(() => { BGS_TEST.sess.tr.close(); }); dropped = Date.now(); }
    if (dropped && !rejoined) {
      const auto = await H.evaluate(() => { const s = BGS_TEST.sess; return s.seats.some(x => x.auto); });
      if (auto && !botTook) { botTook = true; check(Date.now() - dropped > 25000, 'bot took over after ' + Math.round((Date.now() - dropped) / 1000) + ' s'); }
      if (botTook) {
        await C.ctx.setOffline(false);
        await C.reload(); await C.waitForTimeout(800);
        const txt = await C.textContent('#homeMenu');
        check(txt.includes('Rejoin'), 'Rejoin offered after drop');
        await C.click('#homeMenu .btn:has-text("Rejoin")');
        await C.waitForSelector('#game.on', { timeout: 15000 }).then(() => check(true, 'rejoined into the game'), () => check(false, 'rejoin failed'));
        await C.waitForTimeout(1500);
        const handed = await H.evaluate(() => !BGS_TEST.sess.seats.some(x => x.auto));
        check(handed, 'seat handed back from bot');
        rejoined = true;
      }
    }
    for (const p of phones) { if (p === C && dropped && !rejoined) continue; if (await act(p) === 'over') over = true; }
    await H.waitForTimeout(60);
  }
  check(over, 'game reached the end');
  if (over) {
    await H.waitForTimeout(1500);
    const w = await Promise.all(phones.map(p => p.evaluate(() => JSON.stringify(BGS_TEST.view.winners))));
    check(w[0] === w[1] && w[1] === w[2], 'same winners on all phones ' + w.join(' '));
  }
  // no hidden card leaks: a guest's view of others' hands must not include cards
  const leak = await A.evaluate(() => { const v = BGS_TEST.view; return v.players.some((p, i) => i !== v.seat && p.zones.hand && p.zones.hand.cards); });
  check(!leak, 'no hidden hand leak');
  // host closes -> lobby removed + guests told
  await H.evaluate(() => { BGS_TEST.sess.leave(true); });
  await A.waitForTimeout(2500);
  check(await A.isVisible('#home.on'), 'guest returned home after host closed');
  const D = await phone('Dora', 'd1');
  await D.click('#homeMenu .btn:has-text("Find games")'); await D.waitForTimeout(4000);
  check(!(await D.textContent('#fList')).includes('Test table'), 'lobby removed from the list');
  for (const p of [H, A, C, D]) if (p.errs.length) bad.push('page errors: ' + p.errs.slice(0, 3).join(' | '));
  console.log('PASS', ok.length, ok.join('\n  ✓ '));
  console.log('FAIL', bad.length, bad.join('\n  ✗ '));
  await b.close(); process.exit(0);
})();
