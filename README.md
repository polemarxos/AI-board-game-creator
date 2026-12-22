<img src="assets/icon-256.png" width="96" align="right">

# AI Board Game Creator (Board Game Studio)

Turn a board game **rulebook (PDF)** and **card pictures** into an **Android app** you can play against the
computer, over the Internet or on the same Wi-Fi — without programming.

Drop the files in, press **✨ Build my game**, and a built-in AI reads the manual, cuts out the cards, writes the
rules, lets computer players test them, fixes what goes wrong and makes the app. Everything runs **offline on your
own Windows PC**: no Ollama, no account, no internet needed after the first downloads.

![Home screen](docs/screenshots/home.png)

![Games made with the Studio on a phone: dungeon crawler, area control, race, Love Letter](docs/screenshots/phone-games.png)

## Download and start

1. Download **`BoardGameStudio-Setup-x.y.z.exe`** (installer: own folder, Start menu, uninstall; no administrator needed) or **`BoardGameStudio-portable-win-x64.zip`** (unzip into a folder of its own) from the [latest release](https://github.com/polemarxos/AI-board-game-creator/releases/latest).
2. Unzip it into a simple folder, for example `C:\BoardGameStudio` (avoid Greek letters and spaces in the folder name —
   the Android tools cannot handle them; if you do, the Studio keeps its files in `C:\BoardGameStudio` instead).
3. Double-click **`BoardGameStudio.exe`**. Nothing is installed in Windows; .NET is included.
4. The first time, the Studio offers to download, **into its own folder**:
   - the app-making tools (about 190 MB): Java runtime, Google's Android packaging files, Poppler for PDFs;
   - the built-in AI chosen for your PC (see the table below).

To remove everything, delete the folder. To move it, move the folder.

## How it works

| Step | What you do | What the Studio does |
|---|---|---|
| 1 | **＋ New game** in *My games*, give it a name | Makes a folder in `Games\`; every game appears in the gallery with its picture |
| 2 | **Drop** the rulebook PDF and card sheets / photos | Copies them into the game |
| 3 | **✨ Build my game** | Reads the manual → understands the game → cuts and names the cards → writes the rules → **checks them against the rulebook and fixes what differs** → computer players test them and the AI fixes the problems → makes the app |
| 4 | **▶ Play it on this PC** / **📱 Send to my phone** | Opens the game in your browser / shows a QR code; scan it with the phone on the same Wi-Fi to install |
| 5 | **Tell the AI what's wrong**, e.g. *"the hero moves with two dice"* | Changes the game and tests it again |

A progress bar shows how far the build is, what it is doing, and about how long is left (also on the taskbar button). Every step is saved, so **Continue where it stopped** goes on after a stop. Even every fix round is saved, so a
sleeping PC or a closed Studio goes on from the same round. Running a build again reuses the AI's answers for steps whose
input did not change (**Forget the AI's answers** asks everything again).

**Testing and fixing:** a fast rules check (seconds) and a quick 2-game test run before the full test, so broken rules
do not waste time. Simple mistakes — a misspelt name (`goalz` → `goal`), zone, proc or op, or `=` for `==` — are fixed
at once without the AI. The AI then fixes one cause per round (the biggest first), and the fixing stops by itself when a
round changes nothing. Test games run on all processor cores at the same time. In *My games*, **📱 Update phone app**
sends the newest version of a game (it gets a higher version number automatically, so phones install it as an update). **Show all steps (advanced)** opens the
full toolbox: cut cards by hand, the Game Maker card table, the rules editor, automatic tests, build options.

### Ready-made game types

Small AI models are much better at *filling in settings* than at *writing programs*, so the AI first decides what kind
of game the rulebook describes and fills in a tested, ready-made game type:

| Type | Like |
|---|---|
| Draw and play / Match the top card / Play and refill / Push-your-luck dice | Love Letter, UNO, simple point games, Pig |
| Dungeon crawler | HeroQuest |
| Roll and move race | Ludo, Snakes & Ladders |
| Trick-taking | Hearts, Whist |
| Set collection | Rummy-like |
| Deck-builder | Dominion |
| Area control | Risk |
| Bluffing / hidden roles | Coup, Werewolf |
| Auction / bidding | For Sale, High Society |
| Worker placement | Stone Age |
| Cooperative against the game | Pandemic, Forbidden Island |
| Lines on a grid | Tic-tac-toe, Connect Four, Gomoku |
| Dice with a score sheet | Yahtzee, Kniffel |
| Drafting (pick and pass) | Sushi Go |
| Hidden teams and missions | The Resistance, Avalon |
| Routes on a map | Ticket to Ride |

Games that fit none of these are written in the full rules format ([docs/RULES-FORMAT.md](docs/RULES-FORMAT.md)) — that
works best with a big model or the online AI. The engine handles, and the AI is shown a tested sample game of, each of these:

| Kind of game | Sample in `Samples\` |
|---|---|
| Reaction cards that answer being chosen and cancel the effect | `court-assassin.json` (Love Letter + Assassin) |
| Colour matching, Skip, Reverse (play direction), Wild | `uno-lite.json` |
| Lines of pieces on a grid, gravity | `connect-four.json` |
| Keep and reroll dice, score sheet with boxes (📋 in the app) | `dice-sheet.json` (Yahtzee-like) |
| Everyone picks at once, pass the rest (drafting) | `sushi-draft.json` |
| Map of cities and routes, tickets for connected cities | `train-routes.json` (Ticket to Ride-like) |
| Resources, market, trading between players | `gem-traders.json` (Splendor-like) |
| Secret roles and teams, team pick, votes | `hidden-roles.json` (The Resistance-like) |
| Co-op adventure: heroes, monsters that chase them, combat dice | `hero-crawl.json` (HeroQuest-like) |

When the rulebook sounds like one of them, the closest sample goes to the AI as an extra example (when it fits in what
the AI can read).

## The built-in AI

The Studio uses **Qwen3.5 / Qwen3.8** models (llama.cpp through [LLamaSharp](https://github.com/SciSharp/LLamaSharp)). One model
both writes the rules and reads the card pictures. It picks the size from your graphics card memory (VRAM) and RAM
and downloads it from Hugging Face into `models\`:

| Your PC | Model | Download |
|---|---|---|
| Weak PC (8 GB RAM, no graphics card) | Qwen3.5 2B | 2.0 GB |
| 16 GB RAM, or a 4–6 GB graphics card | Qwen3.5 4B | 3.4 GB |
| 6–10 GB graphics card and 32 GB RAM or more | Qwen3.5 35B-A3B — main part on the card, experts in RAM | 22.9 GB |
| 8 GB graphics card, less than 32 GB RAM | Qwen3.5 9B | 6.6 GB |
| 12 GB graphics card | Qwen3.8 27B (UD-IQ2_S) | 9.4 GB |
| 32 GB RAM or more, no graphics card | Qwen3.5 35B-A3B | 22.9 GB |
| 16 GB graphics card | Qwen3.8 27B (UD-IQ3_S) | 13.0 GB |
| 24 GB graphics card or more | Qwen3.8 27B (UD-Q4_K_M) | 17.5 GB |

- Graphics cards are used through **Vulkan** (NVIDIA, AMD and Intel); without one it runs on the processor.
- The AI's answers are forced into valid JSON (llama.cpp grammars), so "the model gave broken JSON" cannot happen.
- You can choose another size, **your own GGUF model file**, or switch to **Ollama** or an **online AI with your own API key**
  (**Google Gemini** — a free key from Google AI Studio works, *Get a free Gemini key…* opens the page —, Anthropic Claude,
  or any OpenAI-compatible service) in **Settings → AI**. With Gemini the Studio picks Google's newest Flash model by itself
  (or type a model name). When the service is busy or a free per-minute limit is reached, the Studio waits and tries
  again. The online AI is off by default; when on, the rulebook text and pictures are sent to that service. The key is
  stored encrypted for your Windows user. Long rulebooks fit whole into an online AI's memory.

### Check the result

- **Differences from the rulebook** are listed on the Home screen with **Fix this** / **Not a problem** buttons.
- **🃏 Check the cards** shows every card's picture, text and what the game makes it do; Game Maker cards can be
  corrected there, and **Ask the AI…** describes any card to the AI.
- **📊 Play-test report**: game length, wins per seat, how often each card is played, and what looks unusual.
- **Unclear rules**: the AI asks you what the game should do where the rulebook is unclear (or decides itself, if you untick *Ask me when the rulebook is unclear*).
- **Rule tests**: after writing the rules, the AI writes checks from the rulebook (deck size for each number of players,
  hand limits, how the game ends, that every special card really does something). Every test game must pass them
  (`autobuild\rule-tests.json`, editable).
- **The AI tests before it fixes**: when a test game fails, the AI first looks for the cause with test tools — plays
  games with a chosen number of players, searches their logs, looks at a game at any turn, reads any part of the rules,
  and tries out its own checks — and only then changes the rules. A problem inside one special card rewrites only that card.
- **Game sheet**: before the rules are written you check one page with every component and its numbers for each
  player count, the set-up, a turn and the end; everything after follows it.
- **Card scenario tests**: every special card is also tested in an exact situation (cards given, card played, result
  checked), and some test players go for what was tried least.
- **This rule is wrong…** (game menu): reports from play land on the Home screen with **Fix this**.
- **Help → Benchmark the AI**: 9 known games (and your reference games) built and scored overnight — see where your AI goes wrong.
- **A rule that keeps failing**: after two fix rounds the Studio asks you, with what the AI found and the 📖 page:
  fix it like this, the check is wrong, or leave it.
- **A separate AI for the rules** (Settings → AI): the built-in AI reads the rulebook and pictures, and an online AI
  (your key) writes and fixes the rules — a few cents per game for much better rules.
- **📋 Numbered rule list and Rules review**: the rulebook is cut into numbered single rules (R1, R2, …). Each rule is
  checked on its own against the game, gets its own rule tests (special cases become exact-situation tests), and the
  Rules review screen shows every rule next to what the game does: ✔ done and tested, ⚠ not tested, ✖ missing,
  different or failing. Tick *Right* or write a correction, and **Fix** changes only those rules.
- **An independent checker** (Settings → AI): the rule tests are written by an AI that does not see how the game was
  made (the online AI, if you tick it) — so a mistake in the rules is not "tested" as right.
- **Card pictures against the rulebook**: where the printed cards disagree with the rulebook (an older edition), or a
  reference card shows copies the rulebook does not give, you are asked which one is right.
- **⭐ Keep as a reference game** (Rules review): an approved game becomes a benchmark game, an example for similar games
  and learned card rules.
- **🩺 Health check**: one click (and automatically after every build) checks rules, test games, rulebook, pictures, app and publishing.
- **🖨 Print-and-play** PDF of all cards (with backs and cut marks), the board and the rules.
- **🌐 Web version**: the game as a website (GitHub Pages or your server) — plays on iPhone and PC browsers too.
- **📖 Page** next to a difference or an unclear-rule question opens the rulebook page it comes from.
- **Photos of a rulebook** (or a scanned PDF) are read by the AI — no PDF needed.
- **Phone app updates** (Settings): publish new versions to your GitHub releases or your own web server; the apps
  offer the update by themselves (**🌍 Publish update** on the Home screen).
- **Export / import**: a game travels as one `.bgsgame` file (File menu or right-click a game).
- **Build several games…** builds the ticked games one after another (e.g. overnight); a sound and a Windows
  notification say when it is done.

### Checked against the rulebook

After writing the rules, the AI reads the rulebook again and compares it with the game it made: player counts, what
changes with the number of players (cards, face-up cards, rounds to win), every card's count, number and effect,
"you must play this card" rules, how rounds end and how the game is won. Whatever differs is fixed once, and whatever
still differs is listed in the log, on the Home screen and in `autobuild\rule-check.txt` — copy a line into
**Tell the AI what's wrong** to fix it.

Cards whose rule is not one of the Game Maker's ready-made effects (for example the extra cards of a premium edition)
get the effect **custom**: the AI writes their rules itself, and the Studio checks each one before it is used.

**Be realistic:** simple card and dice games usually come out right. Big games come out playable but partly different
from the book with a home-PC model — then tell the AI what's wrong, use a bigger model, or the online AI.

## The phone apps

- Play against computer players (easy / normal / hard), online with friends (password lobbies), or on the same Wi-Fi.
- Voice chat, reconnect (a computer player takes over a dropped player), music, English and Greek.
- Cards slide between hand, table and discard (Settings → Card animations); choose the table: felt, wood, dark or blue.
- Hold a card to see its text and what it does in this game; *My statistics* keeps your wins, streaks and favourite cards; a game against the computer continues where you left it.
- Hidden cards stay hidden in multiplayer; computer players never look at cards they could not see.
- Android 5.0 and newer. The app is signed with a key kept in the game folder (`release.keystore`) — **keep it**:
  updates of the app must be signed with the same key. After the first app the Studio offers to back it up to a USB
  stick or a cloud folder (also: right-click the game → *Back up the signing key*).

## Folders (all inside the Studio folder)

| Folder | Contents |
|---|---|
| `Games\<game>\` | `sources\` (your files), `game\` (what goes into the app), `out\` (the APKs), `design.json` / `blueprint.json`, `release.keystore` |
| `tools\` | `java\`, `android\` (android.jar, aapt2, zipalign, apksigner), `poppler\`, `platform-tools\` (adb, only for USB installs) |
| `models\` | the AI models |
| `data\` | settings, and `logs\` (what the Studio did and any errors, last 14 days) |

**Settings → Repair tools** downloads the tools again. **Help → Report a problem** puts the logs and PC details in a zip
on the Desktop (never your pictures, rulebooks or keys) and opens the GitHub page to report it. Updates: the Studio checks GitHub for a new version when it
starts (can be switched off) and replaces only its program files — games, tools and models stay.

## Command line

```
BoardGameStudio --new       "C:\BoardGameStudio\Games\mygame" "My Game"
BoardGameStudio --autobuild "C:\BoardGameStudio\Games\mygame" [settings | ollama:MODEL | gguf:MODEL.gguf] [fromStep 1-6] [noapk]
BoardGameStudio --change    "C:\BoardGameStudio\Games\mygame" "the hero moves with two dice"
BoardGameStudio --check     "C:\BoardGameStudio\Games\mygame"
BoardGameStudio --build     "C:\BoardGameStudio\Games\mygame"
BoardGameStudio --blueprint dungeon example game.json
BoardGameStudio --tools [repair]
BoardGameStudio --benchmark [settings | gguf:MODEL.gguf] [drop-four,court-letters,…]
BoardGameStudio --merge-design design.json changes.json out.json   (a changes-only design edit, without the AI)
BoardGameStudio --autofix game.json out.json                        (the quick fixes, without the AI)
```

## Building from source

- Windows: .NET 10 SDK, then `dotnet publish BoardGameStudio.vbproj -c Release -o dist\BoardGameStudio`.
- The app code that runs on the phone is precompiled (`Runtime/android/classes.dex`); to rebuild it after changing
  `MainActivity.java` or `Lan.java`, run `Runtime/android/build-dex.sh` (needs a JDK and Android build-tools).
- `--closest rules.txt` shows which sample game the AI would get as an example.
- Tests (Linux or Windows): `node tests/sim.js Samples/love-letter-classic.json 50 3`, `node tests/simall.js`,
  `dotnet run --project tests/blueprints`.
- `tests/check` is a Linux build of the same sources (Mono) used to run the whole pipeline in CI.

Game rulebooks and pictures you use belong to their owners — make apps of games you own, for your own use.
