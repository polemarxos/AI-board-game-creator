# Changelog

## 1.20.2 — 2026-12-23

### Faster
- **The rulebook check is much shorter.** On the 27B it used to take 16 + 10 minutes, then the same again after the fix.
  - With the numbered rule list, only the rule-by-rule check runs. The whole-game check is no longer asked as well; it repeated the same work and wrote pages of reasoning.
  - After a fix, only the rules that were different are checked again, not all of them.
  - Rules you marked as right in Rules review are not checked again.
  - At most 15 differences go into one fix, the most important first (players, set-up, cards).
  - Answers are kept short (at most 10 problems per batch, short sentences).
- **The checker no longer reports what the app always does by itself.** For example: discarding a knocked-out player's hand, revealing hands at the end, protected or out players who cannot be chosen, drawing the removed card when the deck is empty, winning at once with enough tokens, details the description does not mention. These made long, useless fixes.

### Fixed
- **Deck sizes:** the game sheet now warns for every number of players ("with 2–4 players 15 cards, the rulebook speaks of 16"). A deck-size difference is no longer sent to the AI to fix: the copies come from the game sheet, so the log tells you to correct the sheet instead.
- **Card pictures:** when a reference card shows other copies ("Baron ×2") and with them the deck size matches the rulebook, the pictures win when the AI decides.

## 1.20.1 — 2026-12-23

### Fixed
- **The Studio closed by itself again at step 4** (27B on a 16 GB card next to other programs). The model filled the graphics card, so the AI's working memory (550 MB) did not fit, and a second try on the full card ended the program inside the graphics driver.
  - **Room is checked before the working memory is made.** The start test measures how much of the card the working memory takes. Before it is made for real, the free room on the card is checked; if there is too little, it waits 3 seconds once (the picture reader may still be freeing its memory) and checks again.
  - **No more risky second try.** When the working memory does not fit, the AI is loaded again with safer memory: fewer layers on the graphics card and a shorter memory. The question is then asked again and the build goes on. Safer AI memory stays on (Settings → AI).
  - **When the model only fits by itself,** some of its layers now go to the processor, so the memory and the working buffers fit on the card. The log says how many layers are on the card.
  - **The same applies when the model runs partly on the processor:** the room for the AI's memory on the card is counted before the layers are placed.
  - **The crash notice now knows when the AI was answering,** so Safer AI memory is turned on at the next start.
  - **Log lines from the AI reach the log file at once,** so they are not lost when the program is taken down.
- **A rule test mixed up the Princess and the Prince** ("Princess: 1 copy" checked the Prince). Names are matched exactly first; a plural "s" is removed only from a single "s".
- **Situation tests of cards used only with 5–8 players** were taken out as "no card left to give". They are now played with enough players for every card they need.
- **Closing the Studio after its game folder was deleted outside the Studio** gave an error. Nothing is saved then.

## 1.20.0 — 2026-12-23

Following the rulebook to the letter: every rule is counted, checked, tested and shown.

### Added
- **Numbered rule list.** In step 2 the rulebook is cut into numbered single rules (R1, R2, …).
  - Special cases ("if the deck is empty…", ties) and every card's effect each get their own item.
  - The list goes with every question to the AI, so no rule is forgotten.
  - A rule list that makes a question too long for the AI's memory is left out of the questions; the rules are still checked one by one.
- **Rule-by-rule check.** After the rules are written, every numbered rule is checked on its own against the game (done, missing or different). Missing and different rules go to the differences list with **Fix this**.
- **Rule tests for every numbered rule.** The tests are written from the rule list by a checker that does not see how the game was made, so a mistake in the rules is not "tested" as right. Special cases and card effects become exact-situation tests. Each test keeps the number of its rule.
- **An independent checker AI** (Settings → AI → "Check the rules and write the tests with the online AI").
- **📋 Rules review** (Home screen):
  - Every numbered rule appears next to what the game does: the card's rule, the deck size for each number of players, or the matching sentence of the game's rules.
  - Each rule shows its check and tests: ✔ done and tested, ⚠ not tested, ✖ missing, different or failing.
  - Tick **Right** or write **Your correction**; **Fix** changes only those rules and the ✖ ones.
  - A filter shows only the problems, the untested rules or the special cases.
  - **A sample game…** shows one computer game written out in full, from the last test games.
- **The build result and the Health check** show the rule coverage ("42 numbered rules: 35 ✔ · 4 ⚠ · 3 ✖").
- **Card pictures against the rulebook.** Before the rules are written, the text read from the card pictures is compared with the rulebook. Where they really disagree (an older edition of the cards), or a reference card shows copies the game sheet does not have ("Guard ×8"), you are asked which one is right. The answers go to the decisions and the game sheet.
- **New ready-made card effects**, which the AI uses instead of writing code:
  - higher value is out (Dowager Queen)
  - guess a number to gain a token, and the player may redraw (Bishop)
  - the next card must choose a player (Sycophant)
  - look at up to n hands (Baroness)
  - two players switch hands (Cardinal)
  - bet on the round's winner (Jester)
  - a token when knocked out with the card in front of you (Constable)
  - a trap against guessing cards (Assassin)
- **New card values for the end of a round:** *endValue* (the Princess beats the Bishop) and *endBonus* (+1 for each Count in front of you).
- **Engine:** cards can react when their owner is knocked out (`onOut`).
- **⭐ Keep as a reference game** (Rules review). An approved game is saved with its rulebook, rules and the tests that passed. It then:
  - becomes a benchmark game (Help → Benchmark the AI builds it again and checks it)
  - is the example for a new game with mostly the same cards
  - has its card rules kept as learned examples
- **The benchmark** has a 9th game, Court Premium (2–8 players, 16/32 cards, all the special cards).
- **A Court Premium sample game** that uses all the new effects, with exact-situation tests in CI.

### Fixed
- The 1.18 check for card types reported piece types (`x.type == 'hero'` on a board) as unknown cards. Piece types now count as types, and the automatic name fix never changes them.

## 1.19.0 — 2026-12-23

### Added
- **Delete a game:** right-click a game on the Home screen → 🗑 Delete this game…
  - The game's folder goes to the Recycle Bin, so it can be brought back.
  - It asks first. If the game has a signing key, it warns that the app already on phones could then never be updated, and points to "Back up the signing key".
  - If the game is open, it is closed first. It also leaves the recent list.
  - If the folder cannot go to the Recycle Bin, the Studio asks before deleting it for good.
  - It cannot be used while a build is running.

## 1.18.1 — 2026-12-23

### Fixed
- **Stop did nothing for a long time.** Stop used to wait until the current AI step finished, and with a big model a step can take minutes. It now works at once.
  - **AI answers:** the built-in AI stops within a second. It finishes its last internal step in the background, so the next question never runs on top of it.
  - **Test games:** the browser that plays the test games is closed at once, instead of after up to 4 minutes.
  - **Programs the Studio runs** (PDF reading, building the app) are closed at once.
  - **The Stop button** changes to "Stopping…" and the log says so.
- The AI self-test now checks Stop too: an answer stopped after 1 second must end at once, and the AI must answer the next question.

## 1.18.0 — 2026-12-22

Fixes for rule mistakes found in a real Love Letter Premium build. Each fix works for every game, not only that one.

### Fixed
- **Cards used only with more players were in every game.** "1 copy, 1 from 5 players" now means "only from 5 players on".
- **Card copies now follow the game sheet.** After the AI writes the cards, every card gets the copies on the game sheet, for every number of players. Your own "Change it" requests about copies are left alone.
- **Cards named by name instead of id** (`typeOf(by) == 'guard'` where the card is `c1_guard`) never matched, so the Assassin never worked. These are now corrected automatically. The rules check reports the ones it cannot correct.
- The Assassin example given to the AI said 'guard' without explaining that it is a card id; it now explains this.

### Added
- **Choosing players in a card's effect follows the usual rules automatically.** Players who are out of the round are never offered. Players protected by another card (the Handmaid) are never offered either, except the one choosing. `"anyone": true` turns this off.
- **`forceTarget` (the Sycophant):** the next card that chooses players must choose that player. The AI learns it from a new tested example.
- **The game sheet shows how many cards are in play** for every number of players, and it warns when that adds up to less than the rulebook says (for example 26 instead of 32 because the reference cards were not read).

## 1.17.2 — 2026-12-22

### Changed
- **Build my game clears the old "rules may differ from the rulebook" list.** Those differences were about the old rules. The new rules get their own check, and its list appears when the build ends. Reports from playing ("From play: …") are kept.
- While the Studio is building or fixing, the list is hidden, so its Fix buttons cannot be pressed during a build.

## 1.17.1 — 2026-12-22

### Fixed
- **The Studio closed by itself (no error) at "Write the rules"** with the built-in AI on the graphics card. The AI's reading memory (two text slots plus guessing-ahead snapshots) did not fit next to other programs, and the graphics driver ended the program before an error could be written.
  - The memory test at start now tries the same memory the AI really uses, so the right size is chosen from the start.
  - The memory planner keeps more room on the graphics card for working buffers.
  - If the reading memory still does not fit, the AI tries once more with less working memory and no guessing ahead, instead of closing.
  - Models with experts kept in RAM keep them in RAM for the reading memory too.

### Added
- **Settings → AI → Safer AI memory**: a little less text at once, no guessing ahead, 1.5 GB more left free on the graphics card.
- **The Studio notices when it closed by itself.** At the next start the log says what the AI was doing at that moment, and when it was the AI's memory, Safer AI memory is turned on automatically.

## 1.17.0 — check the numbers once, test every card, learn from every game
- **Game sheet.** In step 2 the AI fills in one page: every component with its copies for each number of players
  (e.g. Guard "2-4: 5; 5-8: 8"), the set-up, a turn, the end of a round and of the game. You check it once in a
  table and fix what is wrong; the rules, the rulebook check and every fix follow it, and the card numbers you checked
  become rule tests without the AI. (A sheet nobody checked is only a hint; a sheet that is mostly junk is not used.)
- **Card scenario tests.** A rule test can now set up an exact situation and play one card in it ("P1 holds a Baron and
  a Priest, P2 a Guard; P1 plays the Baron at P2 → P2 is out"), checked the moment the card's effect has finished.
  The AI writes one for each special card — random games may never reach such a case.
- **Explorer test players.** Every third test game, the computer players go for the cards played least and the options
  never chosen, so rules that random players hardly ever reach get tested too.
- **Overnight benchmark** (Help → Benchmark the AI): 8 known games (Samples\bench) are built from their rulebooks with
  your AI and every step is scored — the kind of game, players, card numbers, whether the test games end, rule tests —
  with a report and a history to compare models and versions (`--benchmark` on the command line).
- **"This rule is wrong…"** in the game's menu: say what should have happened; from a game played on this PC it goes
  straight to the Studio's Home screen (Fix this / Not a problem) with the last moves; on a phone it is copied or shared
  to paste into the Studio.
- **Learning from your games:** after a game passes its tests, every special card rule that was really played is kept
  as an example; your next games get the matching ones (data folder, learned-patterns.json).
- **Speed tip:** when the built-in AI writes slowly (under 6 words a second), the log says what would make it faster
  for this PC (the 35B-A3B model, the online AI for the rules, closing programs that use the graphics card).
- **New game type: routes** (Ticket to Ride-like: claim routes on a map with train cards, tickets for connected cities).
  15 game types in all.
- Rule tests can read `cardCount` and `typeCount.<card id>`.
- Fixed: "setup" rule tests were checked at the first choice — by then the first player may already have drawn (a
  right test like "every player has 1 card" failed). They are checked when the set-up is done, before the first turn.
- Fixed: the same rule test written twice is kept once.
- Fixed: the example game of the Bluff type was made by an older version and had a mistake (`zone('brs')`); all 15
  game-type examples are made again by the current generators and pass the rules check.

## 1.16.0 — the AI tests the game like a person would
- **Rule tests from the rulebook.** After writing the rules, the AI writes checks that every computer test game must
  pass: the number of cards for each number of players, the set-up, hand limits, how a round and the game end, who
  wins, and that every special card really does something. A failed check is a problem the fix rounds work on, just
  like a game that never ends; a check that does not work itself is taken out by itself (`autobuild\rule-tests.json`).
- **The AI looks for the cause before it fixes.** In every fix round the AI first uses test tools: play games with a
  chosen number of players, search what happened in their logs, look at a game at any turn (all zones, variables,
  the open choice, the values of its own expressions), read any part of the rules, and try out its own checks. Then it
  changes the rules with what it found. It can also find that a rule test is itself wrong.
- **Better reports when a test game fails:** the last log lines before it went wrong, the choice that was open, a
  choice that keeps coming back (a game that never ends), and the parts of the rules that never happened in any game.
- **One card at a time:** when the problem is inside one special card of a Game Maker game, only that card's rule is
  written again.
- **A rule that keeps failing is asked about.** After two fix rounds on the same problem the Studio shows it with what
  the AI found, its proposed fix and the 📖 rulebook page: fix it like this, the check is wrong, leave it, or type what
  the rule really says. (Untick *Ask me when the rulebook is unclear* to let the AI decide.)
- **A separate AI for the rules** (Settings → AI): the built-in AI keeps reading the rulebook, the pictures and doing
  the checks, while an online AI (your key) writes and fixes the rules — a few cents per game for much better rules.
- **Tested examples for the AI:** 26 small rule examples, each taken from a sample game that passes the computer
  tests (guess a card, compare hands, swap hands, reactions, skip/reverse, wild colour, drafting, keep-and-reroll dice,
  score sheets, markets and trading, team votes, monsters that chase, dice combat, lines on a grid, routes…). The AI
  gets the 2–3 that fit the card or problem it is writing (`docs\patterns.json`).
- **Four new ready-made game types:** lines on a grid (tic-tac-toe, Connect Four, Gomoku), dice with a score sheet
  (Yahtzee), drafting (Sushi Go), hidden teams with missions (The Resistance). 14 game types in all.
- The built-in AI's answers can now have a length limit (shorter, faster answers while it investigates).
- Rule tests that name things the rules do not have (a piece, zone or card id, a function) are left out when they are
  written, so no fix round chases a problem that is not there.
- When the rulebook clearly reads like one of the new game types (in a row / column / diagonal; score sheet / reroll;
  pass the rest; mission / vote / team) and the AI chose another type, the Studio uses the right one and says so.
- Fixed: the example picker of 1.15 matched parts of words ("route" in "throughout", "city" in "CityState") — it gave
  the Love Letter Premium rulebook a train-routes example. Whole words only now.
- Fixed: a changes-only design answer that put "remove" or "cards" inside "set" changed nothing (now understood).
- The special-card writer's question is about a third shorter (no full Love Letter game in it any more — it gets the
  matching tested examples instead): faster, and it fits a smaller AI memory.

## 1.15.2 — faster "Fix" for Game Maker games, Assassin-type cards
- **Fix / Fix all / Tell the AI what's wrong / the test-fix rounds are much faster on Game Maker games.** The AI used to
  write the whole design again for every change (all cards with their special rules, thousands of words: 30–40 minutes
  with a 27B model on a PC). Now it answers with only what changes (e.g. 5 card counts), which the Studio merges into
  the design; the special rules of cards it does not touch are kept. The log shows what changed.
- **Fewer false "differs from the rulebook" items about card counts:** the checker read "0 (1 from 5 players)" as "no
  copies". The game is now described in plain words ("0 copies with 2–4 players, 1 copy with 5–8 players").
- **Reaction cards in Game Maker games** (Love Letter's Assassin: "if a player chooses you with a Guard…"): a special
  card whose rule uses `chooser` / `by` now runs when its holder is chosen (`onChosen`) instead of crashing every game
  with "Unknown name 'chooser'" (the games never ended). The AI is told how to write such cards, the quick fixer moves
  them without the AI, and the rules check says where `chooser` / `by` may be used.

## 1.15.1 — installer
- New `BoardGameStudio-Setup-1.15.1.exe`: installs the Studio in its own folder (only for you, no administrator needed; you can choose another drive), with a Start menu entry and an uninstaller that asks before deleting your games and models. The portable zip is still there; both update themselves.

## 1.15.0 — the engine makes more kinds of board games
Nine new tested sample games, one for each kind of game the engine could not do well before, and the engine changes
they needed. When a rulebook sounds like one of them, the AI gets the closest one as an extra example.
- **Reaction cards** (e.g. an Assassin that strikes back when a Guard chooses you): a card's `onChosen` runs when its
  holder is chosen, with `chooser` and `by` (the card that chose); the new op `cancel` stops the rest of that effect.
- **Play direction** can change during the game (Uno's Reverse): a global var `direction` (1 / −1) is followed by the
  turn order, `next()` and `prev()`.
- **Grid lines and gravity** (Connect Four): `ray`, `dirs`, `takeWhile`.
- **Routes and maps** (Ticket to Ride): `connected(a, b, ok)`, `path(a, b, ok)`; graph spaces have a `name`.
- **Monsters that chase heroes** (co-op adventures): `towards(a, b)` gives the next step; an unowned piece's player
  zones read as empty instead of stopping the game.
- **Dice keep and reroll + score sheet** (Yahtzee): choose several of the rolled dice; playerVars with `"sheet": true`
  are shown in a 📋 score sheet table (all players × all boxes).
- **Pick a team** (The Resistance): new choice kind `players` (several players).
- **Everyone answers at once** now gives the option ids (`votes[p] == 'yes'`), as a single answer does — before it gave
  the option's number, so such votes never counted.
- The rules checker knows the new op, functions and choice kind; RULES-FORMAT.md has a pattern for each kind of game.

## 1.14.1 — Love Letter Premium, round 2
- **5–8 player cards no longer turn up with 2–4 players.** The AI wrote them as "1 copy, and 1 copy from 5 players"
  (meaning "only from 5 players on"), which put them in every game. That form is now read as "only from 5 players on",
  the AI can say it plainly with `fromPlayers`, and it is told that the deck size per number of players must match the
  rulebook.
- **Check the cards shows the deck size for every number of players** ("2–4 players: 16 cards · 5–8 players: 32
  cards") and updates it while you change copies; copies can be written as "0 (3 from 5)".
- **Played cards without a picture show their name** at small size (before only the number, e.g. "2", "3").
- **Fewer false "differs from the rulebook" items:** the built-in effects now describe exactly what they do in the
  rulebook's words (Guard "other than 1", King "still in the round", Prince "set-aside card if the deck is empty",
  Princess "no matter how or why", Countess "if you ever have…"), and the checker is told that the same rule in other
  words is not a difference.

## 1.14.0 — fixes from a Love Letter Premium build
- **Cards were drawn as wide strips** (pictures cut to a band, "4 Προστάτης" squeezed): when a game was opened while its
  game folder was missing, the empty *Card shape* box (0.50) was saved into the game at the next build. Now the look
  boxes start with the normal values, are only written back once they were read from the game, and a game already saved
  with 0.50 is set back to 1.40 when opened (rebuild the app to update the phone).
- **Test games crashed with "Cannot read properties of undefined (reading 't')"** — so no game ever ended: a card
  choice was given numbers (e.g. "name a number") instead of cards. The engine now treats such a choice as choosing a
  value, and skips things that are not cards in card lists.
- **New Game Maker effect "Guess a number"** (Love Letter Premium's Guard: "name a number other than 1; if that player
  has it, they are out"). The AI is told to use it when a card says "name a number".
- **Cards used only with more players:** a card can have 0 copies with fewer players and some from e.g. 5 players on
  (Love Letter Premium: 16 cards for 2–4 players, 32 for 5–8). The AI is told how to write that, *Check the cards* shows
  it ("0 (1 from 5)") and the rulebook check sees the deck size for each number of players.
- **Special card rules:** text lines and steps without "op" in the AI's answer are removed instead of failing the card;
  cards that only work at the round's end (Constable, Count) are accepted when their rule is in the round-end steps.
- **The AI's reuse of the read rulebook failed on the graphics card** ("External component has thrown an exception"):
  the Studio now tries again without guessing ahead before falling back to the slower way.
- **Closing the Studio with a missing game folder** no longer shows an error (and no near-empty game.json is made).

## 1.13.1 — fixes from a user's log
- **A value chosen by a card and read later is fixed at once.** Example from Love Letter Premium: the Jester's chosen
  player (`jesterTarget`) was saved only inside the Jester card, but the round's end reads it → "Unknown name
  'jesterTarget'" in every test game and games that never ended. The rules check now finds this before any test
  game ("saved with as/local in another part … only exists there"), and the Studio fixes it without the AI: the
  value becomes a game variable, saved right after the choice and emptied when a new round starts. The AI that writes
  special card rules is also told how to keep a value for later.
- **The rulebook check no longer lists rules that match** (the AI sometimes listed a rule and then wrote "(Matches.)").
- **Update check blocked by a firewall:** instead of "An attempt was made to access a socket in a way forbidden by its
  access permissions", the Studio says that a firewall or security program blocks it and what to allow.

## 1.13.0 — checked and tidied
- **Rules (advanced) → Fix problems / Change… no longer overflow the AI's memory** on big games: they now use the same
  size-safe way as the automatic build (long rules are changed by small edits).
- **Safer signing keys:** new games get a random 20-character key password (before it was the game's short name + the
  year, easy to guess). Games you already have keep their key and password. The *Make the app* page no longer shows the
  password on screen.
- **Home screen:** the "may differ from the rulebook" list keeps every item's buttons on the right and no longer cuts
  off the last items; the *My games* strip fits the window width without an extra scroll bar; the *Table* choice shows
  its whole text; tooltips explain every main button.
- **Check the cards:** long card texts wrap instead of being cut, and the text column uses the window's width.
- **Rulebook and pictures page:** the file list has its intended width (it was squeezed to a narrow strip) and its
  title is no longer cut.
- **Make your game / Cut out cards:** the boxes leave room for bigger text, so the last choice ("Dice: push your luck")
  and its help are no longer cut off.
- Quick fixes without the AI no longer guess "me.…" for a player value written alone (that can be wrong inside
  `p => …`); the AI handles that case. A Gemini model typed as "models/…" also works.

## 1.12.0 — faster and fewer problems
- **Online AI: Google Gemini** (Settings → AI → Service). A free key from Google AI Studio works (*Get a free Gemini
  key…*). The Studio picks Google's newest stable Flash model by itself, reads pictures, and waits and tries again when
  the service is busy or a per-minute limit is reached (Claude and OpenAI-compatible services now do that too).
- **Fix simple mistakes without the AI:** misspelt names (`goalz` → `goal`), zones, procs and ops, and `=` for `==`
  are fixed at once. In a test, a mistake that 5 AI rounds with a small model could not fix was fixed in under a second.
- **Better rules check before testing:** it now finds unknown names and unknown zones written in `zone('…')` etc. in
  seconds, and a quick 2-game test runs before the full test.
- **One cause per round:** the AI gets the biggest problem first (errors before "games do not end", which they usually
  cause) — a smaller question gets a better answer.
- **Stop when stuck:** when a fix round does not change the problems, the fixing stops instead of wasting rounds.
- **Every fix round is saved:** after a stop, sleep or crash, *Continue* goes on from the same round.
- **Parallel test games:** the test games run on all processor cores at the same time (same games, much less waiting
  on PCs with many cores).
- **Skip unchanged steps:** the AI's answers of the reading steps are kept; running a build again only asks the AI
  what changed (*Forget the AI's answers* on Home asks everything again). A long rulebook's summary is made again when
  the rulebook changes (before, an old summary could be reused by mistake).
- **Picture reader only when needed:** the built-in AI loads its picture part only for picture steps and puts it away
  after them.
- **Check before start:** low disk space and a missing browser for the tests are reported at the start; graphics
  memory used by other programs (games, browsers…) is measured and the AI plans with what is really free.
- **Fixed (found by the new check):** in the *bluff* game type, computer players could not judge a challenge of a
  block (their hint looked at a zone that does not exist).
- **Long rulebook check:** the build says at once whether the rulebook fits the AI's memory whole or will be summarised
  in parts, and suggests a bigger model or an online AI for very long rulebooks.

## 1.11.1 — fix
- **Fixed "The context window is full … ThrowException" in *Test with computer players and fix*.** A fix round sent the
  whole rules file to the AI and asked for the whole file back; for big games the question plus the answer did not fit
  in the AI's memory, and the build stopped. Now:
  - long rules are fixed by **changes only** — the AI names what to change ("cards/guard/onPlay", "end/when" …) and
    the Studio applies it, so the answer is small whatever the size of the game;
  - the rules are sent compact, without the looks, rulebook pages and quick rules text (they are kept as they were);
  - Game Maker / game-type games are fixed at that level (much smaller) instead of in the rules file;
  - the AI's answer length is always fitted to the memory that is left, and a question that is really too long gives
    a clear message (bigger model / online AI) instead of the engine error;
  - if a fix round still cannot run, the build **keeps the best version so far and goes on** instead of stopping.
  The same applies to *Tell the AI what to change*.

## 1.11.0 — faster
- **Faster AI writing (guessing ahead):** while the built-in AI writes, the Studio guesses the next words from the text
  it already has (card names, rule texts, JSON keys are copied a lot) and the AI checks several guesses in one step.
  The AI still chooses every word itself, so the answers are the same — only faster. In a test about 60 % of the words
  came from correct guesses; on a graphics card that means roughly 1.5–2× faster writing (on a processor the gain is
  small). This is the same idea as Qwen's MTP, done in a way the Studio's AI engine supports today.
- **Smaller pictures for the AI:** card pictures are shrunk to at most 896 pixels (board checks 768, rulebook pages
  1600) before the AI looks at them — far fewer picture pieces to read, so the picture steps are much faster.
- **Smooth computer turns (phone app):** computer players think in the background (a web worker), so the screen never
  freezes while they decide. In a test with hard players the longest freeze went from 0.47 s to 0.03 s.
- **Smaller, faster apps:** the pictures in apps and web versions are resized (cards 1000 px, rulebook pages 1800 px)
  and saved as WebP (Google's cwebp, now next to the Studio) — usually several times smaller. The game folder itself
  is not changed.

## 1.10.0
- **🩺 Health check** (Home): checks a game from end to end — rules, test games with computer players, the play-test
  report, the rulebook check, pictures, special cards, the phone app, the signing key and publishing — and shows a
  green / orange / red list. **It also runs by itself when a build is finished** (the summary is in the result).
- **🌐 Web version:** publishes the game as a website that plays in any browser — **iPhone, iPad and PC too**
  ("Add to Home Screen" makes it look like an app). It goes to the same place as the app updates: GitHub Pages
  (branch `gh-pages`, folder per game) or your own server.
- **🖨 Print-and-play PDF:** every card (each copy) at real size with cut marks, 9 to an A4 page, a back page after
  every card page (print double-sided, flip on the long edge), the board and the quick rules — in English or Greek.
- **Table look:** green felt, wood, dark or blue under the cards (Home → *Table*, and players can change it in the
  app's Settings).
- **Longer rulebooks:** the AI's memory is now compressed (8-bit) and as large as the free memory allows (up to
  128k tokens on big graphics cards), so long rulebooks fit whole instead of being summarised. Falls back to the old
  memory by itself if the PC cannot make it.
- **Manage models** (Settings → AI): the downloaded AI models with their size, free disk space, and delete the ones
  you don't use.

## 1.9.0
- **📖 Show the rulebook page:** every rulebook difference and every unclear-rule question has a **📖 Page** button
  that opens the rulebook page it comes from (zoom, ◀ ▶ to the other pages).
- **The AI reads rulebook photos:** photos of rulebook pages (and scanned PDFs) are read by the AI's eyes — better than
  OCR, and Greek too (needs a model that reads pictures, like the built-in Qwen). You can now build from photos of a
  rulebook alone; the photos also become the rulebook pages in the app, and they are not mistaken for cards.
- **Card animations in the phone app:** cards slide between hand, table and discard, and new cards grow in.
  Settings → Card animations (on/off; off automatically when the phone asks for less motion).
- **Phone apps update themselves:** Settings → *Phone app updates*: choose **GitHub releases** (a public repository
  of yours + a token) or **your own web server** (uploaded with scp and your SSH key, e.g. your Oracle server).
  - **🌍 Publish update** (Home) uploads the newest app; optionally automatically after every build.
  - The app checks when it starts (every few hours) and in Settings → *Check for updates*, and shows
    **"New version … — tap to install"**.
  - After publishing, a link and QR code let friends install the app the first time.
  - Apps made before this version must be installed once more to know where to look.
- A rebuilt game whose rules changed now always gets a higher app version, so phones install it as an update.

## 1.8.0
- **The AI asks when the rulebook is unclear.** After understanding the game, the AI lists the rules the book leaves
  open (ties, empty deck, 2-player changes…) with the possible answers and its guess. You choose — or tick
  **"Let the AI decide"** (Home screen: *Ask me when the rulebook is unclear*), and the build goes on by itself.
  Several games in a row always let the AI decide. The decisions are saved (`autobuild\decisions.txt`) and every later
  step follows them.
- **The card pictures are read.** The AI now reads all the text printed on each card picture (name, number and rule
  text). Every step sees it next to the rulebook, and the rulebook check compares each card with what is printed on it.
- **Smarter test players.** After the tests pass, a thinking computer player plays against easy ones (in a different
  seat each game). The play-test report shows whether skill matters, and warns when the game looks like pure luck.
- **Phone app:**
  - **Hold a card** to see its text and, new, *what it does in this game* (its effect, "must play" rules, its value).
  - **My statistics:** games played (vs computer / with people), won, lost, best winning streak and the cards you
    play most — kept on the phone, per game.
  - **Continue a saved game** now also checks the game wasn't updated in between (an old save no longer breaks a new
    version; the app says so instead).
  - The zoom and message screens are darker, so text over the game is easier to read.
- **Export / import a game:** one `.bgsgame` file with the rulebook, pictures, rules and build steps (File menu,
  right-click a game, or drop the file on the Home screen). You choose whether the signing key goes with it (yes for
  your own other PC, no for a friend).

## 1.7.0
- **Fix this:** the rules that may differ from the rulebook are listed on the Home screen, each with **Fix this** and
  **Not a problem** (and **Fix all**). After a fix the AI checks the rulebook again and the list is updated.
- **🃏 Check the cards:** every card's picture next to its text and what the game makes it do. For Game Maker games
  you can correct copies, number, effect and "must be played with" right there; for every game, **Ask the AI…**
  on a card starts a "Tell the AI what's wrong" about it.
- **📊 Play-test report:** after the computer players' test games — how long games last, how often each seat wins,
  how often each card is played, and what looks unusual (cards never played, a seat that wins far too often, games that
  never end or end at once).
- **Faster AI:** the rulebook now comes first in every question, and the built-in AI keeps it read between questions,
  so it only reads the new part (in a test, a second question took 1.4 s instead of 18 s). Ollama and the online AI
  (Anthropic prompt caching) benefit too.
- **Notification when done:** a sound, a Windows notification and a flashing taskbar button when a build or change
  finishes or stops with a problem.
- **Build several games:** tick games and they are built one after another (each goes on where it stopped), with a
  list of results at the end.
- Fixed: clicking another game in *My games* during a build switched the open game in the middle of the build.
- Fixed (found by the new play-test report): in a Game Maker game whose cards knock players out, a round could end with
  every player out and nobody winning when "only one player left" was not ticked. Now the round always ends when one
  player is left.

## 1.6.1
- **Progress bar** on the Home screen while a game is built or changed: how far it is (%), what it is doing now
  (e.g. "naming picture 12 of 40", "checking against the rulebook"), how many words the AI has written, the time so far
  and about how long is left. The Studio's taskbar button shows the same progress, so you can follow it minimised.
- Fixed: "Continue where it stopped" could be pressed while a build was running.

## 1.6.0
- **The rules now follow the rulebook more closely.** After writing the rules, the AI compares the game with the
  rulebook (players, setup, every card, forced plays, round end, rounds to win), fixes what differs, and lists what
  may still differ in the log, on the Home screen and in `autobuild\rule-check.txt`.
- **Game Maker** games can now have:
  - rounds to win **by number of players** (e.g. 7 with 2 players, 5 with 3, 4 with 4);
  - cards set aside **face up in 2-player games**;
  - **"must play"** cards (the Countess rule: you must play it when you also hold the King or a Prince);
  - card counts by number of players;
  - **custom** cards: when a card's text is not one of the ready-made effects, the AI writes its rule itself and the
    Studio checks it, instead of the card silently doing nothing.
- The AI is told to copy the rulebook exactly instead of simplifying, and sees what every effect does, so it no
  longer picks an effect that only looks similar.
- "Tell the AI what's wrong" now also sees the rulebook.
- The quick rules in the app show the new settings.
- **Better AI for 8 and 12 GB graphics cards:**
  - 12 GB cards now get **Qwen3.8 27B (UD-IQ2_S, 9.4 GB)**, the same big model as 16 GB cards, more compressed.
  - 6–10 GB cards with 32 GB RAM or more now get **Qwen3.5 35B-A3B**: its main part runs on the graphics card and its
    experts stay in RAM (only a few work for each word), so it is quick and much better than the 9B.
  - Any mixture-of-experts model that does not fit on the card (also your own GGUF file) now runs this way.

## 1.5.1
- Fixed: **WebP pictures** (for example `cards.webp`) could not be opened ("Parameter is not valid"). The Studio now
  reads them with Google's dwebp, which comes with it in `helpers\`.
- **Cards lying side by side** (a photo of a laid-out set, or a print sheet without gaps) are now found and cut one by
  one: when the cards touch, the Studio looks for the evenly spaced card edges instead. Also in "Cut out cards" → Auto-detect.

## 1.5.0
- **Qwen3.8 27B** replaces Qwen3.5 27B for big graphics cards: UD-IQ3_S (12.9 GB with the picture reader) for
  16 GB cards, UD-Q4_K_M (17.5 GB) for 24 GB cards. The older Qwen3.5 27B models stay selectable.
- **Your own model file**: Settings → AI → Model → "Your own model file (.gguf)…" uses any GGUF model on your PC
  (a `mmproj*.gguf` next to it lets it read pictures).
- Fixed: the built-in AI could not start ("The type initializer for 'LLama.Native.NativeApi' threw an exception").
  The graphics-card (Vulkan) files needed the processor part of llama.cpp, which was in another folder; they are now
  put together and loaded one by one. If the graphics card cannot be used, the AI starts on the processor instead.
- The Visual C++ runtime files the AI needs now come with the Studio, so it also works on PCs without the
  Visual C++ Redistributable.
- Processors with AVX-512 use the faster AVX-512 build of the AI.
- AI errors now write the full details to the log, and Settings → Test the AI shows what the AI runs on.

## 1.4.0
- **New app icon.**
- **My games gallery** on the Home screen: every game with its picture and when its app was made; click to open,
  **📱 Update phone app** to send the newest version (a changed game gets a higher version number automatically, so the
  phone installs it as an update). Right-click: open the folder, back up the signing key.
- **Signing key backup**: after the first app is made, the Studio offers to copy the game's signing key (with its
  password note) to a USB stick or a cloud folder — without it a game can never be updated on phones.
- **Error log**: everything the Studio does and every error is written to `data\logs` (kept 14 days). Unexpected
  errors no longer close the Studio. **Help → Report a problem** makes a zip on the Desktop (logs, PC details, optionally
  the game's rules — never your pictures, rulebooks or keys) and opens the GitHub page to report it.
- **Four new ready-made game types**: bluffing / hidden roles (Coup, Werewolf), auction / bidding (For Sale, High Society),
  worker placement (Stone Age), cooperative against the game (Pandemic, Forbidden Island).
- Trick-taking games are shorter.

## 1.3.0
- **Built-in AI, no Ollama needed**: Qwen3.5 runs inside the Studio (llama.cpp). The model size is chosen from the
  graphics card memory and RAM and downloaded into the `models` folder. One model writes the rules and reads the card pictures.
  Uses NVIDIA, AMD and Intel graphics cards (Vulkan), or the processor.
- Answers are forced into valid JSON, so broken AI answers no longer stop a build.
- Optional: Ollama, or an online AI with your own key (Anthropic Claude or an OpenAI-compatible service).
- **One simple Home screen**: new game → drop the files → ✨ Build my game → ▶ Play → 📱 Send to my phone.
  All the detailed steps are still there behind "Show all steps (advanced)".
- **Tell the AI what's wrong**: describe a change in your own words; the AI changes the game and tests it again.
- **Ready-made game types** the AI fills in: dungeon crawler, roll-and-move race, trick-taking, set collection,
  deck-builder, area control (plus the four Game Maker card/dice styles).
- **Portable**: unzip and run, .NET included. Tools, AI models, games and settings stay in the Studio's folder.
- **Smaller tool download** (about 190 MB instead of 600 MB): only Java, android.jar, aapt2, zipalign and apksigner,
  straight from Google (checksums verified); no Android SDK manager. The phone app's code comes precompiled.
- **Repair tools** button.
- **Self-update** from GitHub releases (your games, tools and models are kept).
- Fixed: the Windows build failed with WinForms designer errors (WFO1000) and an ambiguous Timer.

## 1.2.0
- Boards and pieces (grid, hex and map boards, hidden rooms, line of sight), the HeroQuest-like sample.
- "Build it for me" with Ollama.

## 1.1.0
- Beginner version: Start page with steps, Game Maker, send to phone with a QR code.
