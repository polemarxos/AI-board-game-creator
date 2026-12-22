// Tests of the automatic-test core (1.16): rule tests, failure reports, parts of the rules that never ran, the state
// of a game at a turn, and that every tested example in docs/patterns.json still matches its sample game.
// node tests/testcore.js
const fs = require('fs'), path = require('path');
const R = path.join(__dirname, '..', 'Runtime', 'www', 'js');
global.self = global; global.window = global;
['expr.js', 'engine.js', 'bots.js', 'testcore.js'].forEach(f => eval(fs.readFileSync(path.join(R, f), 'utf8')));
const TC = BGS.TestCore;
const root = path.join(__dirname, '..');
let bad = 0;
const ok = (c, m) => { if (!c) { bad++; console.log('FAIL ' + m); } else console.log('ok   ' + m); };
function run(def, tests, games) {
  const report = { games: 0, errors: [], perCount: {} };
  for (let np = def.players.min; np <= def.players.max; np++) {
    const Rr = report.perCount[np] = { games: 0, finished: 0, wins: Array(np).fill(0), draws: 0, turns: 0, choices: 0, maxTurns: 0 };
    for (let g = 0; g < games; g++) TC.addResult(report, Rr, TC.playOne(def, np, g, 'easy', '', { tests, cov: true }), '');
  }
  report.neverRan = TC.neverRan(def, report.cov); delete report.cov;
  return report;
}
const ll = JSON.parse(fs.readFileSync(path.join(root, 'Samples', 'love-letter-classic.json'), 'utf8'));
const tests = [
  { id: 'deck', rule: '16 cards', kind: 'setup', expect: "count('deck') + count('aside') + count('faceup') + sum(players(), p => count('hand', p)) == 16" },
  { id: 'face2', rule: '3 face up with 2 players', kind: 'setup', players: 2, expect: "count('faceup') == 3" },
  { id: 'hand', rule: 'at most 2 cards', kind: 'always', expect: "all(players(), p => count('hand', p) <= 2)" },
  { id: 'princess', rule: 'the Princess is played', kind: 'sometimes', expect: "plays('princess') > 0 || logged('Princess') > 0" },
  { id: 'winner', rule: 'one winner', kind: 'end', expect: 'len(winners) == 1' },
  { id: 'wrong', rule: 'goal is 10 (wrong on purpose)', kind: 'setup', expect: 'goal == 10' },
  { id: 'broken', rule: 'broken on purpose', kind: 'always', expect: 'nosuchname > 1' }];
const r = run(ll, tests, 5);
ok(r.errors.length === 0, 'Love Letter plays without errors with rule tests');
ok(r.tests.deck.fails === 0 && r.tests.hand.fails === 0 && r.tests.winner.fails === 0, 'true rule tests pass');
ok(r.tests.face2.games === 5, 'a test for 2 players only runs with 2 players');
ok(r.tests.princess.hits > 0, 'a "sometimes" test sees the Princess');
ok(r.tests.wrong.fails === 15 && /turn/.test(r.tests.wrong.ex), 'a wrong rule test fails, with an example');
ok(/does not work/.test(r.tests.broken.err), 'a broken rule test is recognised as broken');
// a broken game: a reaction card's effect written in onPlay
const bad1 = JSON.parse(fs.readFileSync(path.join(root, 'Samples', 'court-assassin.json'), 'utf8'));
const as = bad1.cards.find(c => c.id === 'assassin'); as.onPlay = as.onChosen; delete as.onChosen;
const r2 = run(bad1, null, 3);
ok(r2.errors.length > 0 && r2.failure && r2.failure.tail.length > 0, 'a failing game reports its last log lines');
ok(/Unknown name 'by'|Unknown name 'chooser'/.test(r2.failure.error) && /cards\.8\.onPlay/.test(r2.failure.at), 'the failure says what and where');
ok(r2.failure.tail.some(l => /^\[turn \d+\] /.test(l)), 'log lines carry their turn');
// a game that never ends: the choice that keeps coming back is named
const loop = JSON.parse(JSON.stringify(ll)); loop.round.end = 'false'; loop.round.after = []; loop.end = { when: 'false', winners: '[]' };
loop.cards.forEach(c => { if (c.id === 'princess') delete c.onPlay; }); loop.setup = (loop.setup || []);
loop.turn = [{ op: 'choose', kind: 'option', as: 'x', options: [{ id: 'a', label: 'A' }, { id: 'b', label: 'B' }] }];
const r3 = TC.playOne(loop, 2, 0, 'easy', '', {});
ok(/did not end/.test(r3.err) && /keeps coming back: turn\.0/.test(r3.loop || ''), 'an endless game names the choice that keeps coming back');
// never ran: a card effect branch that can never happen
const nr = JSON.parse(JSON.stringify(ll));
nr.cards.find(c => c.id === 'king').onPlay.unshift({ op: 'if', cond: '1 == 2', then: [{ op: 'log', text: 'never' }] });
const r4 = run(nr, null, 3);
ok(r4.neverRan.some(l => /King onPlay › if \(1 == 2\) then — never happened/.test(l)), 'a branch that never happens is listed');
// the state of a game at a turn
const st = TC.inspect(ll, { players: 3, game: 2, turn: 5, exprs: ["count('deck')", 'nosuch'] });
ok(st.players === 3 && st.turn >= 5 && st.zones && st.values.length === 2 && /error/.test(st.values[1]), 'inspect shows a game at a turn, with expression values');
// scenario tests: one card in an exact situation
const sc = [
  { id: 'baron', kind: 'scenario', players: 2, turn: 0, give: { 0: { hand: ['baron', 'priest'] }, 1: { hand: ['guard'] } }, play: 'baron', target: 1, expect: 'target.out' },
  { id: 'guard', kind: 'scenario', players: 3, turn: 0, give: { 1: { hand: ['priest'] } }, play: 'guard', target: 1, choose: 'priest', expect: 'target.out' },
  { id: 'king', kind: 'scenario', players: 2, turn: 0, give: { 0: { hand: ['king', 'princess'] }, 1: { hand: ['guard'] } }, play: 'king', target: 1, expect: "typeOf(first(zone('hand', 1))) == 'princess'" },
  { id: 'wrong', kind: 'scenario', players: 2, turn: 0, give: { 0: { hand: ['baron', 'priest'] }, 1: { hand: ['guard'] } }, play: 'baron', target: 1, expect: '!target.out' },
  { id: 'nocard', kind: 'scenario', players: 2, play: 'dragon', expect: 'true' }];
const rs = {}; TC.runScenarios(ll, sc, rs, 4);
ok(rs.tests.baron.hits === 4 && rs.tests.guard.hits === 4 && rs.tests.king.hits === 4, 'scenarios: Baron, Guard and King do what the rules say');
ok(rs.tests.wrong.fails === 4 && /was false/.test(rs.tests.wrong.ex), 'a wrong scenario fails, with the last log lines');
ok(/does not work/.test(rs.tests.nocard.err), 'a scenario with a card the game does not have is broken');
// "setup" tests are checked before the first turn (Love Letter: 1 card each, not 2 after the first draw)
const rsu = run(ll, [{ id: 'one', kind: 'setup', expect: "all(players(), p => count('hand', p) == 1)" }], 2);
ok(rsu.tests.one.fails === 0, 'setup tests are checked before the first turn');
// cardCount / typeCount
const rc = run(ll, [{ id: 'cc', kind: 'setup', expect: 'cardCount == 16 && typeCount.guard == 5' }], 2);
ok(rc.tests.cc.fails === 0 && rc.tests.cc.games === 6, 'cardCount and typeCount are right');
// explorer players play without errors and reach the rules
const seen = { plays: {}, opts: {} }; let xe = 0;
for (let g = 0; g < 6; g++) { const x = TC.playOne(ll, 3, g, 'easy', '', { seen }); if (x.err) xe++; }
ok(xe === 0 && Object.keys(seen.plays).length >= 6, 'explorer players play without errors and play most cards');
// card effects: no players out of the round, no protected players (except the chooser), and "forceTarget" (Sycophant)
{
  const E = BGS.Engine;
  const tg = { format: 'bgs-1', id: 'tg', title: { en: 'tg' }, players: { min: 4, max: 4 },
    playerVars: { protected: { start: false }, hit: { start: 0 } },
    zones: [{ id: 'deck', scope: 'shared', show: 'count' }, { id: 'hand', scope: 'player', show: 'owner' }, { id: 'played', scope: 'shared', show: 'all' }],
    startZone: 'deck',
    cards: [
      { id: 'poke', count: 3, onPlay: [{ op: 'choose', kind: 'player', list: 'players()', as: 't' }, { op: 'add', pvar: 'hit', of: 't', value: 1 }] },
      { id: 'syc', count: 1, onPlay: [{ op: 'choose', kind: 'player', list: 'active()', as: 'target' }, { op: 'set', var: 'forceTarget', value: 'target' }] }],
    setup: [{ op: 'set', pvar: 'protected', of: '0', value: true }, { op: 'eliminate', player: '3' }],
    turn: [{ op: 'move', from: 'deck', to: 'hand', as: 'c' }, { op: 'move', cards: 'c', to: 'played' }, { op: 'trigger', card: 'c' }, { op: 'nextPlayer' }],
    end: { when: "count('deck') == 0", winners: 'players()' } };
  const st = E.create(tg, [{}, {}, {}, {}], 1);
  E.step(tg, st);
  const P0 = st.pending; // player 0 plays the Sycophant
  ok(P0 && P0.per[0].vals.join() === '0,1,2', 'card effects: a player out of the round is not offered');
  E.answer(tg, st, 0, P0.per[0].vals.indexOf(2)); E.step(tg, st);
  // player 1's poke must choose player 2 (the only choice, so it is answered at once)
  ok(st.players[2].vars.hit === 1, 'forceTarget: the next card chooses the forced player');
  const P2 = st.pending; // the next poke: forceTarget is gone; player 0 is protected, player 3 is out
  const w = P2 && P2.who[0];
  ok(P2 && P2.per[w].vals.join() === '1,2', 'forceTarget is cleared after one card; protected players are not offered (the chooser is)');
}
// the Game Maker's built-in Love Letter Premium effects (1.20): Dowager Queen, Bishop, Assassin, Sycophant, Jester, Constable
{
  const cp = JSON.parse(fs.readFileSync(path.join(root, 'Samples', 'court-premium.json'), 'utf8'));
  const ct = JSON.parse(fs.readFileSync(path.join(__dirname, 'court-premium-tests.json'), 'utf8'));
  const rp = { games: 0, errors: [], perCount: {} };
  for (let np = cp.players.min; np <= cp.players.max; np++) {
    const Rr = rp.perCount[np] = { games: 0, finished: 0, wins: Array(np).fill(0), draws: 0, turns: 0, choices: 0, maxTurns: 0 };
    for (let g = 0; g < 10; g++) TC.addResult(rp, Rr, TC.playOne(cp, np, g, 'easy', '', { tests: ct }), '');
  }
  TC.runScenarios(cp, ct, rp);
  for (const t of ct) { const x = rp.tests[t.id]; ok(x && !x.err && x.fails === 0 && (t.kind !== 'sometimes' && t.kind !== 'scenario' || x.hits > 0), 'built-in effect test ' + t.id + (x && (x.err || x.ex) ? ' — ' + (x.err || x.ex) : '')); }
  ok(rp.errors.length === 0, 'court-premium plays without errors');
}
// every tested example must still be what its sample game does
const pats = JSON.parse(fs.readFileSync(path.join(root, 'docs', 'patterns.json'), 'utf8'));
ok(pats.length >= 20, 'patterns.json has ' + pats.length + ' examples');
for (const p of pats) {
  if (p.from === 'engine') continue; // engine features, tested above
  const g = fs.readFileSync(path.join(root, 'Samples', p.from + '.json'), 'utf8');
  const sample = JSON.stringify(JSON.parse(g));
  const ops = Array.isArray(p.ops) ? p.ops : [p.ops];
  ok(ops.every(o => sample.includes(JSON.stringify(o))), 'example "' + p.id + '" is in ' + p.from);
}
console.log(bad ? bad + ' test(s) failed' : 'all tests passed');
process.exit(bad ? 1 : 0);
