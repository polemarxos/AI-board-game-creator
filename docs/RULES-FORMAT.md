# Game definition format `bgs-1` (game.json)

One JSON object describes a whole game. The engine on the phone reads it, runs the rules, shows the table,
asks players for choices, plays computer players, and keeps hidden cards hidden in multiplayer.

## Top level

| key | meaning |
|---|---|
| `format` | always `"bgs-1"` |
| `id` | short lower-case id, letters/digits only, e.g. `"loveletter"` |
| `title` | text (see Texts) |
| `players` | `{"min": 2, "max": 4}` |
| `theme` | `{"music": "calm", "bg": "#20263a", "accent": "#e3b04b", "cardRatio": 1.4, "cover": "img/cover.jpg", "cardBack": "img/back.jpg"}` — music styles: calm, medieval, war, pirate, mystery, jazz, tango, epic |
| `vars` | global variables with start values: `{"goal": 4, "pot": {"start": 0, "label": {"en": "Pot"}, "show": true}}` |
| `playerVars` | variables every player has: `{"score": {"start": 0, "label": {"en": "Score", "el": "Πόντοι"}, "icon": "★"}, "protected": {"start": false, "label": {...}, "icon": "🛡", "flag": true}}`. Shown on the player chips when they have a `label` or `icon`. `"hidden": true` = only the owner sees it (secret roles, teams). `"flag": true` = shown only while true. `"sheet": true` = a box on the score sheet (📋 button: a table of all players × all sheet boxes, like a Yahtzee pad) instead of a chip badge |
| `zones` | list of card places (see Zones) |
| `cards` | list of card types (see Cards) |
| `startZone` | zone where all cards start (default: the first shared zone) |
| `setup` | ops run once at the start of the game |
| `round` | optional: `{"setup": [ops], "end": "expr", "after": [ops]}` — games played in rounds |
| `turn` | ops for one player's turn (`me` = the player whose turn it is) |
| `end` | `{"when": "expr", "winners": "expr"}` — checked after every turn and after every round |
| `procs` | named op lists you can `call`: `{"drawTwo": [ops]}` |
| `direction` | `1` clockwise (default) or `-1`. A global var named `direction` (1 or -1) overrides it during play: a Reverse card does `set var direction value -direction`, and `next()`/`prev()` follow it |
| `firstPlayer` | seat number of the first player (default 0) |
| `bot` | hints for computer players (see Bots) |
| `rulesText` | text shown as "Quick rules" in the app |
| `rulebook` | list of page images shown in the app, e.g. `["rules/rules-p001.jpg"]` |
| `languages` | e.g. `["en", "el"]` (default) |
| `script` | optional `custom.js` file with extra functions/ops (advanced) |

### Texts
Any text can be a plain string or a translation object: `{"en": "Draw a card", "el": "Τράβα μια κάρτα"}`.
Log and prompt texts may contain placeholders: `{p:expr}` a player name, `{c:expr}` card name(s), `{expr}` a value.
Example: `{"en": "{p:me} plays {c:played} against {p:target}"}`.

## Flow
1. `setup` runs once.
2. If there is a `round`: each round runs `round.setup`, then turns until `round.end` is true (checked after each turn), then `round.after`.
3. A turn runs the `turn` ops with `me` = current player. Then `end.when` is checked; if true the game is over and `end.winners` win.
4. The next player is the next one clockwise who is not out (`eliminate`), unless `nextPlayer` or `extraTurn` chose someone.
5. `win`, `endTurn` and `endRound` stop things immediately.

## Zones
`{"id": "hand", "scope": "player", "show": "owner", "layout": "hand", "label": {"en": "Hand"}}`

- `scope`: `"shared"` (one for the table) or `"player"` (every player has their own).
- `show`: who sees the cards — `"all"` everyone; `"owner"` only the owner (default for player zones); `"count"` nobody, only how many (default for shared); `"top"` only the top card.
- `layout` (display only): `"hand"` big cards at the bottom (my zone), `"row"`, `"pile"`/`"stack"` only top card with a count, `"always"` show even when empty.
- `refillFrom`: when cards are drawn from this empty zone, shuffle that shared zone into it first (e.g. deck refills from discard). `"refillKeepTop": true` keeps the top card of the discard.
- `hidden: true`: technical zone, not drawn on the table.
- The top of a zone is the end of its list. `move` takes from the top by default.

## Cards
```json
{ "id": "guard", "name": {"en": "Guard", "el": "Φρουρός"}, "count": 5, "image": "img/guard.jpg",
  "props": {"value": 1}, "text": {"en": "…", "el": "…"},
  "onPlay": [ ops ] }
```
- `count`: copies (or `{"2": 3, "default": 2}` by player count). `"perPlayer": true` multiplies the count by the number of players (personal decks; deal them in `setup`).
- `zone`: start zone of this card type (shared zone).
- `props`: any values you need in expressions (`card.value`, `it.color`…).
- `onPlay` (or any `onSomething`): ops run by the `trigger` op. Inside, `card` = the card and `me` = who played it.
- `onChosen`: a **reaction**. When a player is chosen (`kind: player`) by someone else's effect, every card that player holds in a
  secret player zone (`show: owner`, or any zone with `"react": true`) that has `onChosen` runs first. Inside: `me` = the holder,
  `card` = this card, `chooser` = who chose, `by` = the card whose effect did the choosing (or null). Use `if` to react only to some cards
  (`typeOf(by) == 'guard'`). The op `cancel` then stops the rest of the effect that chose (e.g. the Guard never gets to guess).
  `"react": false` on a `choose` turns reactions off for that choice.
- `color`: CSS colour for the text-only face when there is no image.
- Without `image`, the app draws a clean text card (value, name, text).

## Expressions
Strings in fields like `cond`, `value`, `list`, `filter`, `when` are expressions, JavaScript-like:
`+ - * / %`, `== != < <= > >=`, `&& || !`, `a ? b : c`, `a ?? b`, lists `[1, 2]`, `x[0]`, `obj.field`, lambdas `p => p.score > 3`.
Strings use single quotes: `'princess'`. Never use a single `=`.

**Values**: players are seat numbers 0,1,2…; cards are ids like `"@12"`. `p.name`, `p.out`, `p.<playerVar>`;
`c.type`, `c.name`, `c.owner`, `c.zone`, `c.<prop>`.

**Names you can use**: `me`, `turnPlayer`, `round`, `turnNo`, `playerCount`, every global var, every `let`/`as` name in scope, `card` inside card effects, `it` inside `filter`/`bot`.

**Functions**
- Zones: `zone('hand', p)` cards in a zone (p optional = me for player zones), `count('deck')`, `count(list)`, `count(list, c => …)`, `top('discard')`, `bottom('deck')`
- Players: `players()` all seats, `active()` not out, `others(p)` / `opponents(p)` active except p (default me), `next(p)`, `prev(p)`, `left(p, k)`, `right(p, k)`
- Lists: `filter(l, f)`, `map(l, f)`, `any(l, f)`, `all(l, f)`, `none(l, f)`, `find(l, f)`, `sum(l, f)`, `max(l, f)`, `min(l, f)` (also `max(a, b)`), `best(l, f)` all elements with the highest value, `worst(l, f)`, `sort(l, f)`, `reverse(l)`, `first(l)`, `last(l)`, `len(l)`, `contains(l, x)`, `indexOf(l, x)`, `range(a, b)` inclusive, `concat(a, b…)`, `unique(l)`, `slice(l, a, b)`, `without(l, x)`, `countOf(l, x)`, `groups(l, f)` sizes of equal groups (largest first)
- Cards: `ofType(l, 'guard')` or `ofType(l, ['a','b'])`, `typeOf(c)`, `owner(c)`, `zoneOf(c)`, `isCard(x)`, `name(x)`
- Lines and paths: `ray(s, dx, dy, n)` the spaces in a straight line from s (not s itself) until the board edge or a wall, `dirs(diag)` the 4 (or 8) directions as `[dx, dy]`,
  `takeWhile(l, f)` the first elements while f is true, `path(a, b, s => canEnter)` shortest list of spaces from a to b (or null), `connected(a, b, s => ok)` true if a path exists
  through spaces where ok is true (routes you own), `towards(a, b, s => canEnter)` the next space to step on to get closer to b (monsters chasing heroes; null if next to it or no way)
- Other: `pv(p, 'score')`, `gv('pot')`, `prop(x, 'value')`, `rand(n)` 0…n-1, `abs`, `floor`, `ceil`, `round`, `str`, `num`, `not`, `if(c, a, b)`, `keys(o)`, `values(o)`, `get(o, k)`

## Ops
Every step is an object with `"op"`. Player fields (`of`, `fromOf`, `toOf`, `player`) are expressions; default is `me`.

| op | fields | does |
|---|---|---|
| `shuffle` | `zone`, `of` | shuffles a zone |
| `move` | `from`, `fromOf`, `to`, `toOf`, `count` (1), `pick` top/bottom/random/all, `cards` (expr instead of from), `at` top/bottom, `as` | moves cards; `as` stores the moved card (count 1) or list |
| `deal` | `from`, `to`, `count`, `players` (default active()) | deals one at a time round the table |
| `set` / `add` | `var` (global) or `pvar` + `of` (player var, `of` may be a list) or `local` or `card` + `prop`; `value`, `min`, `max`, `key` | sets or adds |
| `let` | `name`, `value` | local variable for the rest of this block |
| `if` | `cond`, `then`, `else` | |
| `switch` | `on`, `cases: {"a": [ops]}`, `default` | |
| `forEach` | `list`, `as` (default `it`), `do` | |
| `repeat` | `times` or `while`, `as` (counter), `do` | `while` is checked after each pass |
| `choose` | see Choices | asks a player |
| `trigger` | `card` (expr, card or list), `event` (default onPlay), `by`, `args` | runs the card's effect |
| `call` | `proc`, `args: {"name": expr}`, `me` | runs a proc |
| `roll` | `dice`, `sides` (6), `faces` (list of custom faces), `as` (default `roll`), `var` | rolls; result is a list |
| `reveal` | `cards`, `to` (players, default all), `text` | shows cards in a popup |
| `log` | `text`, `to` | message in the game log |
| `eliminate` | `player` | player is out (skipped, cannot be chosen by `others()`) |
| `revive` | `player` (default all) | back in |
| `win` | `players`, `text` | game over now |
| `endTurn` | | ends the current turn |
| `endRound` | `winners` (shown) | ends the round now (`round.after` runs) |
| `nextPlayer` | `player` | who plays next |
| `extraTurn` | | `me` plays again |
| `setTurnPlayer` | `player` | |
| `cancel` | | inside a reaction (`onChosen`): stops the effect that chose this player |
| `sound` | `name`: card, shuffle, dice, good, bad, out, win, lose, coin, reveal | |

## Choices
```json
{ "op": "choose", "kind": "card", "from": "hand", "of": "me", "filter": "it.value < 5",
  "as": "picked", "prompt": {"en": "Play a card"}, "optional": false, "bot": "-it.value" }
```
- `kind`:
  - `card` one card — from a zone (`from` + `of`) or a `list` expression; `blind: true` shows the backs (pick blindly)
  - `cards` several cards, `min`, `max`. With a `list` of plain values (dice results) it picks several of them, e.g. the dice to keep
  - `player` — `list` (default: active players except the chooser), `filter`
  - In a card's effect, `player` and `players` never offer players who are out of the round, nor players whose `protected` player value is true (except the chooser) — no need to filter them yourself. `"anyone": true` turns this off.
  - `{"op": "set", "var": "forceTarget", "value": "target"}` (the Sycophant): the NEXT card whose effect chooses players must choose that player; it is cleared after that card and at the start of a round.
  - `players` several players, `min`, `max` (pick a team); `as` gets a list of seats
  - `type` — a card type name, `list` of type ids (default all); good for "name a card"
  - `value` — any `list` of values; `labels: {"3": {"en": "three"}}`
  - `number` — `min`…`max`
  - `option` / `action` — `options: [{"id": "draw", "label": {...}, "if": "expr", "do": [ops]}]`; options whose `if` is false are hidden; the chosen option's `do` runs; `as` gets the id
- `player`: who chooses (default me). `players`: a list → everybody chooses **at the same time**; `as` becomes a map, read it with `choice[p]` (for `option`, the chosen option's id, e.g. `votes[p] == 'yes'`). Count with `count(players(), p => votes[p] == 'yes')`.
- `as`: variable for the answer (default `choice`). `null` when there was nothing to choose.
- `optional: true` adds a Pass button (answer `null`); `passLabel` changes its text.
- `ifNone`: ops to run when nothing could be chosen.
- If exactly one option exists the engine picks it automatically (`"auto": false` to always ask).
- `bot`: expression scoring each option for computer players (`it` = the option: card, player, value, option id). Higher = better.

## Bots
Computer players are fair: they never look at cards they could not see. "Normal" and "hard" re-deal the unknown
cards many times and play the game out quickly to judge each option; "easy" mostly uses the `bot` hints.
```json
"bot": { "eval": "me.score / goal", "horizon": "game", "delta": false, "think": 1, "maxOps": 6000 }
```
- `eval`: how good a position is for `me`, 0…1 (used when a simulated game is cut short). For round games use `"horizon": "round"` and `"eval": "me.tokens", "delta": true` (gain during the round).
- `think`: time multiplier.

## Boards and pieces
For games with a map: add `board` and `pieces`. Spaces are written as ids starting with `#`:
grid and hex squares are `"#x,y"` (x = column from 0, y = row from 0), graph spaces are `"#" + id`.
Pieces (figures, monsters, tokens, markers) are ids starting with `&`. Everyone sees the board,
except pieces on spaces marked `hidden`.

```json
"board": { "type": "grid", "image": "img/board.jpg", "diagonal": false,
  "cells": [ "#########", "#aaD....#", "#aa#....#", "#########" ],
  "legend": { "a": {"room": "a", "hidden": true}, "D": {"door": true} } }
```
- `type`: `grid` (squares), `hex` (odd rows shifted right), `graph` (named places joined by lines, like a map of cities).
- grid/hex: `width` + `height`, or `cells` = one text row per board row; each letter is looked up in `legend` to give
  the square its tags. Built in: `#` wall (blocked), `.` floor, space = outside the board.
- `diagonal: true` lets grid moves and distances go diagonally.
- graph: `"spaces": [{"id": "athens", "name": {"en": "Athens"}, "x": 0.62, "y": 0.71, "links": ["sparta", "thebes"], "tags": {}}]` —
  x, y from 0 to 1 over the board picture; links work both ways; `"aspect": 0.75` = height/width of the picture.
- `extra`: `{"3,4": {"trap": true}}` adds tags to single squares.
- Tags you can use in rules: `blocked`/`wall` (cannot enter, blocks sight), `hidden` (dark until revealed, pieces there are secret),
  `door`, `room`, `label`, `color`, or anything you like (`s.trap`, `s.city`).

```json
"pieces": [ { "id": "hero", "name": {"en": "Hero"}, "perPlayer": true, "count": 1, "at": ["1,1", "2,1"], "icon": "🛡",
              "props": {"body": 6, "attack": 3} },
            { "id": "orc", "name": {"en": "Orc"}, "count": 3, "at": ["5,2", "6,2", "7,2"], "color": "#5a8f3c",
              "props": {"foe": true, "body": 2} } ]
```
- `count`, `perPlayer` (each player gets `count`, owned by them), `owner` (seat), `at` (start square, or a list for the copies;
  without it the piece starts off the board), `image` or `icon` (emoji) or `color`, `props`.
- Values: `pc.type`, `pc.name`, `pc.at` (its space or null), `pc.owner`, `pc.x`, `pc.y`, `pc.<prop>` (props can change: see `set`).
  An unowned piece (a monster) has `owner` -1; `zone('gear', -1)` / `count('gear', -1)` give an empty list / 0, so `a.owner >= 0 ? sum(zone('gear', a.owner), …) : 0` is safe.
  Space values: `s.name`, `s.x`, `s.y`, `s.pieces`, `s.piece`, `s.<tag>` (changed tags win over the printed ones).

**Board functions**: `spaces(s => …)` all spaces (filtered), `space(x, y)`, `neighbors(s)`, `adjacent(a, b)`, `distance(a, b)` (steps),
`reach(from, steps, s => canEnter)` spaces reachable in up to `steps` (default: not blocked, not hidden, empty),
`los(a, b)` clear line of sight (walls and pieces in between block it), `blocked(s)`, `piecesAt(s)`, `pieceAt(s)`, `spaceOf(pc)`,
`pieces(pc => …)` all pieces, `onBoard(pc => …)` pieces on the board, `piecesOf(player, 'type')`, `isSpace(x)`, `isPiece(x)`.

**Board ops**
| op | fields | does |
|---|---|---|
| `place` | `piece` (a piece, or a piece type = a free one of that type), `at` (space), `owner`, `as` | puts a piece on the board |
| `movePiece` | `piece`, `to` | moves it |
| `removePiece` | `piece` (one or a list) | takes it off the board |
| `set` / `add` | `space` (one or a list) + `prop`, or `piece` + `prop`, `value` | changes a tag of squares (e.g. `hidden` false = reveal) or a value of a piece (e.g. `body` −1) |

**Board choices**: `{"op": "choose", "kind": "space", "list": "reach(h.at, sum(r))", "as": "dest"}` — the player taps a square.
`{"op": "choose", "kind": "piece", "list": "filter(onBoard(m => m.foe), m => adjacent(h.at, m.at))", "as": "foe"}` — taps a piece
(default list: the chooser's own pieces on the board).

Pattern — move by dice, reveal rooms through doors, fight adjacent monsters: see `Samples/dungeon-dash-board.json`.

Pattern — map with routes (Ticket to Ride): cities and routes are both graph spaces; a route space links its two cities and has tags
`route`, `color`, `len`. Claiming = `place` a train piece on the route space. A ticket is done when
`connected('#athens', '#sparta', s => s.city || (pieceAt(s) != null && pieceAt(s).owner == p))`. See `Samples/train-routes.json`.

Pattern — four in a row with gravity (Connect Four): choose a column as `kind: value` over `range(0, 6)`, the landing square is
`space(col, max(filter(range(0, 5), r => pieceAt(space(col, r)) == null)))`; a line of 4 through `dest`:
`any([[1,0],[0,1],[1,1],[1,-1]], d => 1 + len(takeWhile(ray(dest, d[0], d[1]), s => pieceAt(s) != null && pieceAt(s).owner == me)) + len(takeWhile(ray(dest, -d[0], -d[1]), s => pieceAt(s) != null && pieceAt(s).owner == me)) >= 4)`.
See `Samples/connect-four.json`.

Pattern — co-op adventure: after the last hero (`if me == last(active())`), `forEach onBoard(m => m.foe)`: attack a hero next to it, else
`movePiece` to `towards(m.at, near.at)`. Fights are a `proc` with args `a` (attacker) and `d` (defender) rolling dice. Everyone wins together:
`"winners": "len(onBoard(m => m.foe)) == 0 ? players() : []"`. See `Samples/hero-crawl.json`.

## Patterns
- Draw, then play one card and run its effect:
```json
"turn": [
  {"op": "move", "from": "deck", "to": "hand"},
  {"op": "choose", "kind": "card", "from": "hand", "as": "played", "prompt": {"en": "Play a card"}},
  {"op": "move", "cards": "played", "to": "discard"},
  {"op": "trigger", "card": "played"} ]
```
- Action menu: `{"op": "choose", "kind": "action", "options": [{"id": "take", "label": {...}, "if": "count('market') > 0", "do": [...]}, …]}`
- Push your luck: `{"op": "repeat", "while": "go", "do": [ roll …, choose action roll/stop that sets local go false ]}`
- Simultaneous secret choice: `{"op": "choose", "players": "active()", "kind": "card", "from": "hand", "as": "bids"}` then `forEach` players using `bids[p]`.
- Round winner gets a token and starts next round: in `round.after` → `add pvar tokens of ws`, `nextPlayer first(ws)`.
- Reaction card (Assassin): `"onChosen": [{"op": "if", "cond": "typeOf(by) == 'guard'", "then": [ …punish chooser…, {"op": "cancel"} ]}]`. See `Samples/court-assassin.json` ('guard' there is the Guard card's id — use the card id of your game, e.g. 'c1_guard').
- Reverse / Skip (Uno): var `direction` = 1; Reverse `set var direction value -direction`; Skip `nextPlayer next(next(me))`. Play only matching cards with a `filter`; the deck `refillFrom` the discard with `refillKeepTop`. See `Samples/uno-lite.json`.
- Dice keep and reroll (Yahtzee): `roll` 5 → `repeat` up to 2 more times: `choose kind cards list "dice" min 0 max 5 optional` = the dice to keep, roll the rest, `concat` them. Score boxes are `playerVars` with `"start": null, "sheet": true` and one `action` option per box with `"if": "me.fives == null"`. See `Samples/dice-sheet.json`.
- Drafting (Sushi Go): everyone picks at once (`choose players "active()" kind card from hand as picks`), then `forEach` player: move `picks[p]` to their table, move the rest of the hand to `pass` of `left(p)`; then move every `pass` to `hand`. See `Samples/sushi-draft.json`.
- Resources and trading (Splendor): resources are `playerVars`; costs subtract what you own (`max(0, c.cost - count(filter(zone('owned'), o => o.bonus == 'ruby')))`); a trade is an `action` that asks the other player `{"op": "choose", "player": "with", "kind": "option", "options": [yes, no]}` and swaps with `add pvar … of with`. See `Samples/gem-traders.json`.
- Hidden roles and teams (The Resistance): deal one secret role card each (counts by player number), copy it into a `"hidden": true` playerVar; the leader picks a team with `kind: players`; everybody votes at once; team members play Success/Fail at once (the Fail option has `"if": "me.spy"`); the winners are a team: `filter(players(), p => p.spy)`. See `Samples/hidden-roles.json`.
- Personal decks: cards with `"perPlayer": true`, then in setup `forEach players` move `first(filter(zone('pool'), c => c.type == …))` to each player.

## Rule tests
The Studio writes checks from the rulebook (`autobuild\rule-tests.json`) that every computer test game must pass. You can
edit that file; a check that does not work itself (unknown name, error) is taken out by itself.
```json
{"tests": [
  {"id": "deck", "rule": "16 cards with 2-4 players", "kind": "setup", "players": "2-4", "expect": "count('deck') + count('aside') + sum(players(), p => count('hand', p)) == 16"},
  {"id": "hand", "rule": "At most 2 cards in a hand", "kind": "always", "expect": "all(players(), p => count('hand', p) <= 2)"},
  {"id": "princess", "rule": "Discarding the Princess knocks you out", "kind": "sometimes", "expect": "logged('Princess') > 0"},
  {"id": "winner", "rule": "One player wins", "kind": "end", "expect": "len(winners) == 1"}
]}
```
- `kind`: `setup` (right after set-up), `always` (after every move), `never` (must never be true), `end` (when the game
  ends; `winners` = list of seats), `sometimes` (must happen at least once in a game).
- `players` (optional): `"2-4"`, `"5+"`, `3` or `[5, 6]`. `when` (optional): check only while this is true.
- Only in tests: `logged('words')` = how many log lines so far contain the words, `plays('cardId')` = how often cards
  with that id were played, `cardCount` = all cards in the game, `typeCount.<card id>` = copies of that card.
- `scenario`: one card in an exact situation — cards are put into zones first (`give`), then the player at `turn`
  plays `play`, choosing `target` (a seat) and `choose` (an option id, value or card type) when asked; `expect` is
  checked the moment the card's effect has finished (`seat`, `target` exist there):
  `{"id": "baron", "kind": "scenario", "players": 2, "turn": 0, "give": {"0": {"hand": ["baron", "priest"]}, "1": {"hand": ["guard"]}}, "play": "baron", "target": 1, "expect": "target.out"}`

## Limits
Good for card games, dice games, bidding, bluffing, set collection, trick taking, drafting, reaction cards, score sheets,
resources and trading, hidden roles and teams, co-op games, and board games with squares, hexes or map spaces
(movement, lines of N, gravity, routes and networks, exploring, fighting, racing, area control). Real-time games and tile laying
with edge matching (Carcassonne) need custom JavaScript in `custom.js`: `BGS.fn.myFunc = (api, ...args) => value` and `BGS.op.myOp = (api, op, ctx) => {}`.
