// node tests/blueprints/shots.js game.json out.png [choices]
// Serves Runtime/www with the given game, starts a solo game against easy bots, makes some choices by tapping, takes a screenshot.
const { chromium } = require('playwright');
const fs = require('fs'), path = require('path'), http = require('http');
const www = path.join(__dirname, '../../Runtime/www');
const [gameFile, outPng, nChoices] = [process.argv[2], process.argv[3] || '/tmp/bp.png', +(process.argv[4] || 6)];
const game = fs.readFileSync(gameFile);
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.png': 'image/png', '.jpg': 'image/jpeg' };
const srv = http.createServer((q, r) => {
  let u = decodeURIComponent(q.url.split('?')[0]); if (u === '/') u = '/index.html';
  if (u === '/game/game.json') { r.writeHead(200, { 'Content-Type': 'application/json' }); return r.end(game); }
  const f = path.join(www, u);
  if (!f.startsWith(www) || !fs.existsSync(f) || fs.statSync(f).isDirectory()) { r.writeHead(404); return r.end(); }
  r.writeHead(200, { 'Content-Type': types[path.extname(f)] || 'application/octet-stream' }); fs.createReadStream(f).pipe(r);
}).listen(0, async () => {
  const url = 'http://127.0.0.1:' + srv.address().port + '/';
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 400, height: 860 }, deviceScaleFactor: 2 });
  const errs = []; p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
  await p.addInitScript(() => { localStorage.setItem('bgs_set', JSON.stringify({ name: 'Tester', cid: 'tester1', botSpeed: 25, soloLevel: 'easy' })); });
  await p.goto(url); await p.waitForTimeout(700);
  await p.click('#homeMenu .btn >> nth=0'); await p.waitForTimeout(300);
  await p.click('#soloGo'); await p.waitForTimeout(900);
  let made = 0;
  for (let i = 0; i < 400 && made < nChoices; i++) {
    const st = await p.evaluate(() => { const v = BGS_TEST.view; return v ? { over: v.over, err: v.err, choice: !!v.choice } : null; });
    if (!st) { await p.waitForTimeout(200); continue; }
    if (st.err) { console.log('ENGINE ERR', st.err); break; }
    if (st.over) break;
    if (await p.isVisible('#overlay')) { const ok = await p.$('#overlay .btn.main'); if (ok) { try { await ok.click({ timeout: 1500 }); } catch (e) { } } else await p.waitForTimeout(120); continue; }
    if (!st.choice) { await p.waitForTimeout(150); continue; }
    made++;
    if (made === nChoices) break;
    if (await p.isVisible('#sheet')) { const c = await p.$$('#sheet .opts .card.can, #sheet .opts .btn'); if (c.length) try { await c[0].click({ timeout: 1500 }); } catch (e) { } }
    else {
      const bc = await p.$$('#game .board .can'); if (bc.length) { try { await bc[bc.length - 1].click({ timeout: 1500 }); } catch (e) { } }
      else { const c = await p.$$('#game .card.can'); if (c.length) { try { await c[0].click({ timeout: 1500 }); await p.waitForTimeout(120); const c2 = await p.$$('#game .card.sel'); if (c2[0]) await c2[0].click({ timeout: 1500 }); } catch (e) { } }
             else { const pass = await p.$$('#game .pass, #game .btn.pass'); if (pass[0]) try { await pass[0].click({ timeout: 1500 }); } catch (e) { } } }
    }
    await p.waitForTimeout(400);
  }
  await p.waitForTimeout(500);
  await p.screenshot({ path: outPng });
  console.log(path.basename(gameFile), 'choices', made, 'errors', JSON.stringify(errs.slice(0, 5)));
  await b.close(); srv.close();
});
