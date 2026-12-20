const { chromium } = require('playwright');
(async () => {
  const url = process.argv[2] || 'http://localhost:8765/', out = process.argv[3] || '/tmp/play/shots';
  require('fs').mkdirSync(out, { recursive: true });
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 400, height: 820 }, deviceScaleFactor: 2 });
  const errs = []; p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
  await p.addInitScript(() => { localStorage.setItem('bgs_set', JSON.stringify({ name: 'Tester', cid: 'tester1', botSpeed: 25, soloLevel: 'easy' })); });
  await p.goto(url); await p.waitForTimeout(600);
  await p.screenshot({ path: out + '/1-home.png' });
  await p.click('#homeMenu .btn >> nth=0'); await p.waitForTimeout(300);
  await p.screenshot({ path: out + '/2-solo.png' });
  await p.click('#soloGo'); await p.waitForTimeout(800);
  let shots = 0, steps = 0, zoomText = '';
  for (let i = 0; i < 3000; i++) {
    const st = await p.evaluate(() => { const v = BGS_TEST.view; return v ? { over: v.over, err: v.err, choice: !!v.choice } : null; });
    if (!st) { await p.waitForTimeout(300); continue; }
    if (st.err) { console.log('ENGINE ERR', st.err); break; }
    if (i % 200 === 0 && i > 0) { console.log('DUMP', await p.evaluate(() => { const s = BGS_TEST.sess; const P = s.st.pending; return JSON.stringify({ who: P && P.who, ans: P && P.ans, kind: P && P.kind, path: P && P.path, seats: s.seats, err: s.st.err, flow: s.st.flow, think: Object.keys(s.thinking).slice(-3), seq: s.st.seq, closed: s.closed }); }), 'ERRS', JSON.stringify(errs)); }
    if (i % 200 === 0) console.log('it', i, 'steps', steps, JSON.stringify(st), await p.evaluate(() => JSON.stringify({ ov: !document.querySelector('#overlay').classList.contains('hide'), ovt: document.querySelector('#overlay').innerText.slice(0, 60), sh: !document.querySelector('#sheet').classList.contains('hide'), shb: document.querySelectorAll('#sheet .opts .btn, #sheet .opts .card.can').length })));
    if (st.over) break;
    // close overlays
    if (await p.isVisible('#overlay')) { if (shots < 3) await p.screenshot({ path: out + '/ov' + (shots++) + '.png' }); const ok = await p.$('#overlay .btn.main'); if (ok) { try { await ok.click({ timeout: 1500 }); } catch (e) { } } else await p.waitForTimeout(120); continue; }
    if (st.choice) {
      steps++;
      if (steps === 2) await p.screenshot({ path: out + '/3-choice.png' });
      if (steps === 1) { // hold a card: the zoom shows its text and, if the game has it, what it does in this game
        const card = await p.$('#game .card[data-t]');
        if (card) { const bb = await card.boundingBox(); await p.mouse.move(bb.x + bb.width / 2, bb.y + bb.height / 2); await p.mouse.down(); await p.waitForTimeout(700); await p.mouse.up();
          const zt = await p.evaluate(() => document.querySelector('#zoom').classList.contains('hide') ? null : document.querySelector('#zoom').innerText);
          console.log('ZOOM', JSON.stringify(zt)); zoomText = zt || ''; await p.screenshot({ path: out + '/3b-zoom.png' });
          await p.mouse.click(5, 5); await p.waitForTimeout(300); }
      }
      const sheet = await p.isVisible('#sheet');
      if (sheet) {
        if (steps === 3 || steps === 6) await p.screenshot({ path: out + '/4-sheet' + steps + '.png' });
        const c = await p.$$('#sheet .opts .card.can, #sheet .opts .btn'); try { await c[Math.floor(Math.random() * c.length)].click({ timeout: 1500 }); } catch (e) { }
      } else {
        const bc = await p.$$('#game .board .can'); if (bc.length) { try { await bc[Math.floor(Math.random() * bc.length)].click({ timeout: 1500 }); } catch (e) { } await p.waitForTimeout(250); continue; }
        const c = await p.$$('#game .card.can'); if (!c.length) { const pass = await p.$$('#game .pass, #game .btn.pass'); if (pass[0]) { try { await pass[0].click({ timeout: 1500 }); } catch (e) { } } await p.waitForTimeout(300); continue; }
        const i2 = Math.floor(Math.random() * c.length); try { await c[i2].click({ timeout: 1500 }); await p.waitForTimeout(150); const c2 = await p.$$('#game .card.sel'); if (c2[0]) await c2[0].click({ timeout: 1500 }); } catch (e) { }
      }
      await p.waitForTimeout(250);
    } else await p.waitForTimeout(120);
  }
  await p.waitForTimeout(800);
  await p.screenshot({ path: out + '/5-end.png' });
  const fin = await p.evaluate(() => { const v = BGS_TEST.view; return v && { over: v.over, winners: v.winners, round: v.round, log: v.log.length }; });
  console.log('steps', steps, JSON.stringify(fin), 'errors', JSON.stringify(errs.slice(0, 5)));
  // statistics on the phone: the finished game is counted and the screen opens from the home menu
  const stat = await p.evaluate(() => { const k = Object.keys(localStorage).find(x => x.startsWith('bgs_stats_')); return k ? JSON.parse(localStorage.getItem(k)) : null; });
  console.log('STATS', JSON.stringify(stat));
  const hasRule = await p.evaluate(() => fetch('game/game.json').then(r => r.json()).then(d => (d.cards || []).some(c => c.rule)));
  const zoomOk = !hasRule || /In this game/.test(zoomText);
  for (let k = 0; k < 10 && await p.isVisible('#overlay'); k++) { const okb = await p.$('#overlay .btn.main, #overlay .btn'); if (okb) await okb.click({ timeout: 2000 }).catch(() => { }); await p.waitForTimeout(200); }
  await p.evaluate(() => BGS_TEST.home()); await p.waitForTimeout(400);
  const sb = await p.$$('#homeMenu .btn'); let opened = false;
  for (const x of sb) { if ((await x.innerText()).includes('statistics')) { await x.click(); await p.waitForTimeout(500); opened = await p.isVisible('#overlay'); await p.screenshot({ path: out + '/6-stats.png' }); break; } }
  await b.close();
  const ok = fin && fin.over && errs.length === 0 && stat && stat.played === 1 && opened && zoomOk;
  if (!ok) console.log('FAIL', JSON.stringify({ stat, opened, zoomOk }));
  process.exit(ok ? 0 : 1);
})();
