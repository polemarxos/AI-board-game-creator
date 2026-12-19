# Changelog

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
