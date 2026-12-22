/* Board Game Studio — automatic playtest. Open index.html?autotest=200 to let computer players play N games
   for every player count, check that cards are never lost or duplicated and that hidden cards never leak,
   then post a report to the Studio (/api/report). */
(function (G) {
  'use strict';
  const q = new URLSearchParams(location.search);
  const N = +q.get('autotest');
  if (!N) return;
  G.BGS_AUTOTEST = true;
  window.addEventListener('load', async () => {
    document.body.innerHTML = '<pre id="at" style="padding:12px;white-space:pre-wrap;font:14px monospace;color:#eee"></pre>';
    const out = document.getElementById('at');
    const say = s => { out.textContent += s + '\n'; };
    let def;
    try { def = await (await fetch('game/game.json', { cache: 'no-store' })).json(); }
    catch (e) { say('game.json could not be read: ' + e.message); post({ ok: false, error: 'game.json: ' + e.message }); return; }
    if (def.script) await new Promise(r => { const s = document.createElement('script'); s.src = 'game/' + def.script; s.onload = r; s.onerror = r; document.head.appendChild(s); });
    const E = G.BGS.Engine, B = G.BGS.Bots;
    // a job from the Studio: rule tests, which parts of the rules ran, logs as text, some player counts only, or one game's state
    let job = {};
    if (q.get('job')) { try { job = await (await fetch('/api/job', { cache: 'no-store' })).json() || {}; } catch (e) { job = {}; } }
    if (job.inspect) {
      let res; try { res = G.BGS.TestCore.inspect(def, job.inspect); } catch (e) { res = { error: e.message }; }
      say(JSON.stringify(res, null, 1)); post({ ok: true, inspect: res }); return;
    }
    const opts = { tests: job.tests || null, cov: !!job.cov, keepLog: !!job.keepLog, explore: !!job.explore };
    const level = q.get('level') || 'easy';
    // smart=normal|hard: in every game one seat (a different one each game) is a thinking player, the others play easy —
    // shows whether skill matters (a game of pure luck gives the thinking player no edge)
    const smart = q.get('smart') || '';
    const report = { ok: true, game: def.id, games: 0, errors: [], perCount: {}, level, smart };
    say('Automatic test of ' + (def.title && (def.title.en || def.title)) + ' — ' + N + ' games per player count, bots: ' + level);
    const TC = G.BGS.TestCore;
    // every third game has explorer players (when asked): they go for what was tried least
    const seen = { plays: {}, opts: {} };
    const explorerFor = g => opts.explore && g % 3 === 2 ? Object.assign({}, opts, { seen }) : opts;
    const counts = []; for (let np = def.players.min; np <= def.players.max; np++) if (!job.counts || job.counts.includes(np)) counts.push(np);
    if (!counts.length) counts.push(def.players.min);
    const newR = np => ({ games: 0, finished: 0, wins: Array(np).fill(0), draws: 0, turns: 0, choices: 0, maxTurns: 0, ms: 0, smartGames: 0, smartWins: 0 });
    const finishR = (np, R) => {
      R.avgTurns = R.finished ? +(R.turns / R.finished).toFixed(1) : 0;
      say(np + ' players: ' + R.finished + '/' + R.games + ' finished, average ' + R.avgTurns + ' turns, wins by seat ' + R.wins.join('/') + (R.draws ? ', no winner ' + R.draws : '') + ' (' + R.ms + ' ms)');
    };
    // games run at the same time on all processor cores (each game is the same as on the page: same seeds, same players)
    const cores = +q.get('workers') > 1 ? Math.min(16, +q.get('workers')) : Math.max(1, Math.min(8, (navigator.hardwareConcurrency || 2) - 1));
    const useWorkers = typeof Worker !== 'undefined' && !def.script && !opts.keepLog && q.get('workers') !== '0' && cores > 1 && N * counts.length >= 4;
    let results = null;
    if (useWorkers) {
      try { results = await runInWorkers(def, counts, N, level, smart, cores, opts); say('(' + cores + ' games at a time)'); }
      catch (e) { say('(parallel test not possible: ' + e.message + ' — one game at a time)'); results = null; }
    }
    for (const np of counts) {
      const R = report.perCount[np] = newR(np);
      const t0 = performance.now();
      for (let g = 0; g < N; g++) {
        let r;
        if (results) { r = results[np + '/' + g]; if (!r) continue; R.ms += r.ms || 0; }
        else r = TC.playOne(def, np, g, level, smart, explorerFor(g));
        TC.addResult(report, R, r, smart);
        if (report.errors.length > 30) break;
        if (!results && g % 10 === 9) await new Promise(res => setTimeout(res, 0));
      }
      if (!results) R.ms = Math.round(performance.now() - t0); else R.ms = Math.round(R.ms);
      finishR(np, R);
      if (report.errors.length > 30) break;
    }
    const uniq = {}; report.errors.forEach(e => { const k = e.error + ' @ ' + e.at; uniq[k] = (uniq[k] || 0) + 1; });
    report.errorSummary = Object.entries(uniq).map(([k, n]) => n + '× ' + k);
    TC.runScenarios(def, opts.tests, report, 4);
    report.ok = report.errors.length === 0;
    if (report.cov) { report.neverRan = TC.neverRan(def, report.cov); delete report.cov; }
    if (opts.tests) report.testDefs = opts.tests;
    // one game written out in full, for the designer to read (the rules review screen)
    if (job.sample) {
      try {
        const np = counts.includes(3) ? 3 : counts[0];
        const r = TC.playOne(def, np, 1, level, '', { keepLog: true });
        report.sample = { players: np, lines: (r.lines || []).slice(-400), winners: r.winners || null };
      } catch (e) { }
    }
    say(report.ok ? '\nNo problems found.' : '\nProblems:\n' + report.errorSummary.join('\n'));
    post(report);
    // plays all games in `cores` workers; stops early when many games fail (like the one-at-a-time test)
    function runInWorkers(def, counts, N, level, smart, cores, opts) {
      return new Promise((resolve, reject) => {
        const jobs = []; for (const np of counts) for (let g = 0; g < N; g++) jobs.push({ np, g });
        const out = {}; let next = 0, done = 0, errs = 0, finished = false;
        const ws = [];
        const end = (err) => { if (finished) return; finished = true; ws.forEach(w => { try { w.terminate(); } catch (x) { } }); err ? reject(err) : resolve(out); };
        const give = w => {
          if (finished) return;
          if (next >= jobs.length || errs > 30) { if (done >= next) end(); return; }
          const j = jobs[next++]; w.postMessage({ t: 'play', job: j.np + '/' + j.g, np: j.np, g: j.g, level, smart });
        };
        const timer = setTimeout(() => end(new Error('workers did not answer')), 15000);
        for (let k = 0; k < cores; k++) {
          let w;
          try { w = new Worker('js/testworker.js'); } catch (e) { end(e); return; }
          ws.push(w);
          let t0 = 0;
          w.onerror = ev => end(new Error((ev && ev.message) || 'worker failed'));
          w.onmessage = e => {
            const m = e.data;
            if (m.t === 'ready') { clearTimeout(timer); t0 = performance.now(); give(w); return; }
            if (m.t === 'result') {
              const t1 = performance.now(); m.r.ms = t1 - t0; t0 = t1;
              out[m.job] = m.r; done++; if (m.r.err) errs++;
              if (done >= jobs.length || (errs > 30 && done >= next)) { end(); return; }
              give(w);
            }
          };
          w.postMessage({ t: 'def', def, opts });
        }
      });
    }
    function post(r) { fetch('/api/report', { method: 'POST', body: JSON.stringify(r) }).catch(() => { }); }
  });
})(window);
