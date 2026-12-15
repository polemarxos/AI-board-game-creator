# Changelog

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
