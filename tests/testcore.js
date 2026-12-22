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
// every tested example must still be what its sample game does
const pats = JSON.parse(fs.readFileSync(path.join(root, 'docs', 'patterns.json'), 'utf8'));
ok(pats.length >= 20, 'patterns.json has ' + pats.length + ' examples');
for (const p of pats) {
  const g = fs.readFileSync(path.join(root, 'Samples', p.from + '.json'), 'utf8');
  const sample = JSON.stringify(JSON.parse(g));
  const ops = Array.isArray(p.ops) ? p.ops : [p.ops];
  ok(ops.every(o => sample.includes(JSON.stringify(o))), 'example "' + p.id + '" is in ' + p.from);
}
console.log(bad ? bad + ' test(s) failed' : 'all tests passed');
process.exit(bad ? 1 : 0);
