# PROJECT: "KurdiMart Supermarket Simulator" — AI-powered supermarket simulator (Unity 6.6)

## Your role

You are a senior Unity developer. Build this game in Unity 6.6 (6000.6.12f1), URP (Universal 3D template), C#, for Android and Windows. The project is already created and this file sits in the project root.

## HOW TO WORK (very important)

- Build the game in the 7 PHASES listed at the bottom of this file, in order.
- Work on ONE phase at a time. When a phase is done, STOP and give me:
  - A list of the files you created or changed
  - The exact steps I must do by hand in the Unity Editor (menus, clicks, which object to drag where)
  - How to test the phase (what to press and what I should see)
- Then WAIT. Do not start the next phase until I type "continue" or "next phase".
- If I paste errors from the Unity Console, fix them before moving on.
- When I say "commit", commit the current work to git with a clear message AND push it to the GitHub repository (remote "origin", branch "main").

## Git & GitHub

- The project lives in a PRIVATE GitHub repo named "kurdimart-supermarket-simulator", created with the GitHub CLI (gh). If it does not exist yet, create it, add it as "origin" and push.
- Use the standard Unity .gitignore (never commit Library/, Temp/, Obj/, Logs/, UserSettings/, Builds/).
- Use Git LFS for large binary files (.fbx, .png, .jpg, .psd, .tga, .wav, .mp3, .ogg, .mp4, .ttf, .otf, .asset files over 10 MB). Set up .gitattributes before the first commit.
- Never commit API keys, secrets, .env files or keystore files.
- Before choosing between options that cost money or change the architecture, ask me.
- Keep track of progress: at the end of every phase, update the "PROGRESS" section at the very bottom of this file (phase number + done/not done + notes), so a new session knows where we are.
- I am using Windows. Give PowerShell commands, not Linux commands.

## Game concept

A first-person supermarket simulator inspired by "Supermarket Simulator"-style games:

- The player owns a small supermarket: orders stock on an in-game computer/tablet, receives delivery boxes, unpacks and places products on shelves, sets prices, runs the cash register (cash + card, giving correct change), cleans, and handles customers.
- Progression: earn money + XP → level up → unlock licenses for new product categories, expand the store (buy walls/rooms), buy more shelves, fridges, freezers, hire staff.
- Task system: daily/weekly tasks (e.g. "Serve 20 customers", "Stock the dairy fridge", "Clean 5 spills", "Deliver 3 online orders") with XP/money rewards, a task board UI and a task log. In multiplayer, tasks can be assigned to specific players.
- Delivery: a delivery truck brings ordered stock; later unlock "home delivery" missions where the player delivers orders to NPC houses on a small street.
- Day/night cycle, store open/close, end-of-day report (income, expenses, profit, ratings).
- Cloud save (internet is required to play).

## AI NPCs (core feature)

Every customer and key NPC (delivery driver, supplier, landlord, rival shop owner, shoplifters) has a personality and can talk using an LLM through OpenRouter.

Talking to NPCs:

- Quick-chat buttons based on context ("Hello", "Need a bag?", "That's 5,000 IQD", "Sorry, we're out of that", "Get out of my store!") AND free text typing.
- Optional voice input (speech-to-text) and voice output (text-to-speech).
- NPC replies appear in a speech bubble + chat panel, and the NPC plays a matching emotion/animation (happy, angry, laughing, confused).

Personality & humor:

- NPCs have a dark-humor, sarcastic, roasting style and react to what the player does:
  - Price too high / overcharging → customer gets angry, roasts the player, may leave a bad review, store reputation drops.
  - Wrong change / trying to scam them → they insult and roast you, argue, may refuse to pay.
  - Player tries to rob, hit or push an NPC → NPC curses, roasts, calls security or police, reputation drops.
  - Good service and fair prices → friendly jokes, tips, good reviews.
- Mild profanity and roasting are allowed. Hard rules in the system prompt: no slurs, nothing targeting religion, ethnicity, nationality, gender or disability, no sexual content, no real people. Add a "Roast level" setting (Off / Mild / Savage) and a profanity filter toggle.
- Each NPC gets a generated profile (name, age, mood, budget, shopping list, patience, humor style) and short conversation memory for the visit.
- The LLM must return structured JSON so the game can act on it, e.g.: `{ "reply": "...", "emotion": "angry", "action": "leave_store|pay|haggle|complain|none", "reputation_delta": -2, "language": "ckb" }` Validate the JSON; if it is invalid, use pre-written fallback lines.

### OpenRouter integration (FREE models only)

- Use the OpenRouter chat completions API (OpenAI-compatible): POST https://openrouter.ai/api/v1/chat/completions
- Only use free models (model IDs ending in ":free"). Fetch the current list from https://openrouter.ai/api/v1/models, keep only models with zero price, and keep a configurable priority list with automatic fallback to the next model on errors or rate limits (HTTP 429).
- Choose models that handle Kurdish Sorani and Arabic well: write a small test script that sends the same prompt in ckb / ar / en to each candidate and logs the replies so I can compare quality.
- SECURITY: The API key must NEVER be in the Unity client, in this file, or in the git repository. Build a small backend proxy (recommend one and guide me step by step): a) Unity Gaming Services Cloud Code + Secret Manager, or b) Cloudflare Worker (free tier) with the key stored as a secret. The proxy holds the key, enforces per-player rate limits, adds the system prompt and safety rules on the server side, caps max tokens, and caches common replies.
- If AI is unavailable, NPCs use a library of pre-written lines (in all 3 languages) so the game always works.
- Keep prompts short; send only the last ~6 messages to save tokens.

## Languages: Kurdish Sorani, Arabic, English

- Full UI localization with the Unity Localization package (en, ar, ckb).
- Kurdish Sorani and Arabic are right-to-left with connected letters: use TextMeshPro + an RTL solution (e.g. RTLTMPro) and fonts that support all Sorani letters (ڕ ڵ ۆ ێ ە پ چ ژ گ ڤ), e.g. Noto Sans Arabic / Noto Naskh Arabic. Test mixed text (Kurdish + numbers + English). **→ Superseded, see "Decisions" below: UI Toolkit is used instead of TMP + RTLTMPro.**
- Language setting in the menu. NPCs reply in the player's chosen language, or in the language the player types in (auto-detect).
- Text-to-speech: NPCs can read replies aloud in ckb / ar / en. Research and propose the best free option per language (Android/Windows native TTS for en/ar; Sorani support is limited — evaluate options and fall back to text-only if no acceptable Sorani voice exists). Give different NPCs different voices/pitch.
- Speech-to-text for the player: evaluate free options per platform (Android speech recognizer, Windows speech, Whisper-based) and tell me which languages each one really supports BEFORE implementing.

## Multiplayer + single player (internet required)

- Single player: one store, cloud save.
- Multiplayer co-op: up to 4 players (configurable) share ONE supermarket. The host creates the store, friends join with a code. Everyone can stock shelves, run registers, do tasks and talk to the same NPCs (all players see the NPC chat).
- Use Netcode for GameObjects + Unity Relay + Lobby (Unity Gaming Services free tier). Host-authoritative: money, stock, prices, NPC spawning and AI requests happen on the host.
- Sync: shelves/stock, held boxes, cash register state, money, tasks, NPC dialogue, day/night. Handle disconnects (save and return to lobby if the host leaves).
- Text chat between players + quick emotes.
- Authentication: Unity Authentication (anonymous + optional account link).

## Online worlds, city & player economy (added by the user on 2026-12-08)

- **City map:** the supermarket stands in a living city. Visual reference the user gave: a bright, colorful stylized city (wide boulevards with grass medians and trees, paver sidewalks, yellow edge lines + white dashed lanes, pink crosswalks, colorful 2–4 floor buildings with awnings/balconies, rooftop water tanks and vents, street lamps, benches, bins, parked cars, parks). Build an original city in that style — do not copy any specific game's assets. (Note: this differs from "HD, realistic" below — final art direction to be confirmed with the user before Phase 7.)
- **Multi-world:** 10 worlds for now (configurable). Each world holds up to **10 supermarkets** (10 plots on the city map).
- **Join flow:** Play → choose a world → "Build a supermarket" (claim a free plot) or "Join a supermarket" (enter an **invite code** generated by that supermarket's owner).
- **Player economy & shops:** money, status/level, in-game shops: buy a bike, a car, better cars for deliveries; expand the store.
- **Visit other supermarkets** in the same world and buy their products. A visited supermarket is only open to visitors if (a) its owner is online, or (b) the owner upgraded it and hired NPC staff (cashier, cleaner) — staff have **daily costs**. Otherwise the supermarket is **offline**.
- A supermarket that stays **offline for 7 days is automatically deleted** from the map (plot becomes free).
- Genre references from the user: "Supermarket Simulator"-style games (YouTube: "Top 3 Super Market Simulator Like Games In Android", "I Spent 100 Days in Supermarket Simulator"). Use the genre mechanics (order stock on a computer, delivery boxes, unpack to shelves, price labels, scan + cash/card change, licenses, staff, expansion) — KurdiMart keeps its own name, art and identity.
- **Architecture decision pending (ask before Phase 5/6):** persistent shared worlds, offline stores run by NPC staff, daily costs and 7-day deletion need a server backend with persistence and scheduled jobs (e.g. UGS Cloud Code + Cloud Save + scheduled triggers, or Cloudflare Workers + D1 + Cron), and possibly dedicated game servers per world (paid). Present options with costs to the user.

## Graphics & characters (HD, realistic)

- URP with quality presets: High (Windows), Medium/Low (Android). Target 60 fps on PC and 30+ fps on mid-range Android phones. Use LODs, occlusion culling, baked lighting.
- Realistic free characters — give me exact download steps for:
  - Microsoft Rocketbox avatars (free, realistic, rigged), and/or
  - Mixamo characters + animations (walk, idle, pick up, pay, angry, laugh, talk), and/or
  - Free realistic packs from the Unity Asset Store. Check that each license allows commercial use and list every asset in CREDITS.md.
- Randomize NPC appearance (clothes, hair, skin color, accessories), including Kurdish / Middle-Eastern clothing options.
- Simple blendshape-based talking animation when an NPC speaks.
- Products: realistic free product models/textures. Local products may be fictional versions of Kurdish/Iraqi products — do NOT use real brand logos.
- Currency: Iraqi Dinar (IQD) by default, configurable.

## Controls

- Windows: keyboard + mouse, first-person.
- Android: virtual joystick, drag to look, context buttons (pick up, place, scan, talk), on-screen keyboard for chat. Use the new Input System.

## Architecture rules

- Clean, modular C#. Use ScriptableObjects for products, levels, tasks and NPC personalities.
- Separate systems: Economy, Inventory/Stock, Shelves, Checkout, Tasks, XP/Levels, Expansion, Delivery, NPC AI (NavMesh), NPC Dialogue (LLM), Localization, Networking, Save, Audio, UI.
- Folder layout under Assets/_Game/ (Scripts, Prefabs, ScriptableObjects, Scenes, UI, Art, Audio, Localization).
- Async web requests (UnityWebRequest) with timeouts, retries and cancellation.
- No secrets in the repo; only the proxy URL goes in a config file.
- Add a proper Unity .gitignore at the start.

## THE 7 PHASES

### Phase 1 — Foundation

- Add Unity .gitignore, create the folder layout, install/enable packages: Input System, Localization, TextMeshPro, AI Navigation, an RTL text solution for Arabic/Sorani.
- First-person controller for PC (keyboard/mouse) and Android (on-screen joystick + look-drag + action buttons).
- A small store room with floor, walls, door, lighting.
- One shelf type; pick up a product box, open it, place products on the shelf.
- A cash register with a counter (no customers yet).
- Main menu scene with Play, Settings (language, graphics, roast level), Quit.
- Test: walk around on PC, pick up/place products, switch language in the menu and see Kurdish/Arabic text displayed correctly right-to-left.

### Phase 2 — Customers & economy

- NavMesh customers: enter, pick items from their shopping list off the shelves, queue at the register, pay with cash (player gives correct change) or card.
- Price setting per product; customers compare to a "market price" and react.
- Money, expenses, store reputation (stars), end-of-day report.
- Ordering stock on an in-game computer; delivery boxes appear outside the door.
- Day/night cycle and open/close sign.
- Test: open the store, serve several customers, see money and reputation change.

### Phase 3 — AI NPC chat (OpenRouter via proxy)

- Build the backend proxy (recommend Cloudflare Worker or Unity Cloud Code + Secret Manager) and guide me step by step to create the account and store my OpenRouter key as a secret. I will add the key myself.
- Free-model list + fallback chain + model test script for ckb / ar / en.
- Chat UI: quick-chat buttons + free typing, speech bubbles, chat history panel.
- NPC personality profiles, JSON actions, roast/anger reactions to overcharging, wrong change and robbery attempts, roast level setting, profanity toggle.
- Fallback line library in all 3 languages when AI is unavailable.
- Test: chat with a customer in Kurdish, Arabic and English; overcharge one and see them roast you and leave.

### Phase 4 — Languages & voice

- Complete localization of all UI and fallback lines (en, ar, ckb).
- Language auto-detect for typed chat.
- Text-to-speech for NPC replies (research report first, then implement).
- Speech-to-text for player input (research report first, then implement).
- Test: full game playable in each language; NPCs speak replies aloud where supported.

### Phase 5 — Progression, tasks, expansion, delivery

- XP and levels, product licenses that unlock new categories.
- Task system: daily/weekly tasks, task board UI, rewards, task log.
- Store expansion: buy new rooms, more shelves, fridges, freezers; hire staff (cashier, restocker).
- Cleaning (spills, trash).
- Home-delivery missions to NPC houses on a small street.
- Cloud save of all progress.
- Test: complete tasks, level up, unlock a license, expand the store, do a delivery.

### Phase 6 — Multiplayer co-op

- Unity Gaming Services setup (Authentication, Lobby, Relay) — guide me through the Unity Dashboard steps.
- Host / join with a code, up to 4 players in one store.
- Sync shelves, boxes, registers, money, tasks, NPCs, AI chat, day/night.
- Player text chat + emotes, task assignment to players.
- Disconnect handling.
- Test: two instances (PC + phone, or two PC builds) play in the same store together.

### Phase 7 — Realistic visuals, polish & builds

- Replace placeholder characters with realistic free characters + animations (download guide + import + randomization + talking animation).
- Realistic products, store props, lighting, post-processing.
- Quality presets, performance optimization for Android.
- Sound effects, music, UI polish, tutorial for new players.
- CREDITS.md with all asset licenses.
- Build guides: Windows .exe and Android .apk/.aab.
- Test: full play session on PC and phone at good frame rate.

## Decisions (made with the user — follow these in every session)

- **UI system = UI Toolkit (decided 2026-12-08), not TextMeshPro + RTLTMPro.** Reason: Unity 6.6 UI Toolkit uses the HarfBuzz-based Advanced Text Generator by default, which correctly joins every Sorani letter (ێ ڵ ە have no Unicode presentation forms, so RTLTMPro shows them disconnected; RTLTMPro is also unmaintained and reported broken on Unity 6). Unity plans TMP/uGUI shaping no earlier than 6.8. All menus, HUD, chat and speech bubbles use UI Toolkit (world-space panels where needed). Font: **IBM Plex Sans Arabic** (SIL OFL 1.1) — one font that covers Latin + Arabic + every Sorani letter with correct joining forms (verified with fontTools: ێ ڵ گ ڤ پ have init/medi/fina, ە ڕ ۆ have fina), applied via `FontDefinition.FromFont`. Noto Sans Arabic was rejected because it has no Latin letters. Mobile joystick/buttons are custom UI Toolkit controls that feed `PlayerInputReader` (keyboard/mouse/gamepad come from Input System actions).
- **No RTL layout mirroring (user decision 2026-12-08).** The UI layout stays exactly the same (LTR) in en, ar and ckb: no flipped rows, no `LanguageDirection.RTL`. Arabic/Kurdish words are still shaped and ordered correctly inside each text element by the text engine.
- **Backend = Unity Gaming Services only (user decision 2026-12-08).**
  - Authentication handles login.
  - The AI proxy runs in Cloud Code, and the provider keys live in Secret Manager. The server adds the prompt and safety rules, rate-limits each player and caches replies.
  - Cloud Save holds worlds, plots, stores and progress.
  - Scheduled triggers charge daily staff costs and delete stores that have been offline for 7 days.
  - Lobby and Relay handle online co-op.
  - Free tier, then pay as you go. Not Cloudflare, and no dedicated servers.
- **Art style = Realistic HD (user decision 2026-12-08).** The user wants everything realistic: UI, city view, NPCs, buildings, roads and trees.
  - **Order:** the realistic city and environment pass is pulled forward to right after Phase 2. Realistic NPCs follow.
  - **Sources:**
    - Poly Haven and ambientCG (CC0) for PBR textures, HDRI skies and props.
    - Raw downloads go to `ArtSource/`, which is git-ignored. Only the assets the game uses are copied into `Assets/_Game/Art`.
    - Characters: Microsoft Rocketbox (MIT) and Mixamo animations.
  - Android stays on the Medium/Low quality presets.
- **Gemini / ChatGPT (user offer 2026-12-08):** the user can generate flat images with their own Gemini Pro or ChatGPT Plus, such as fictional product labels, signs, posters, logos, icons and menu art. Claude writes the prompts (exact size, style, transparent background, no real brands, Kurdish/Arabic text added in-game, not baked into the image). The user drops the PNGs in `ArtSource/AI-Images/` (git-ignored), and Claude copies the used ones into `Assets/_Game/Art` and lists them in CREDITS.md. Claude cannot use the user's browser or accounts. ChatGPT Plus has no API access; the OpenAI image API is billed separately, so ask before using it.
- **LAN mode (user request 2026-12-08).**
  - The start menu gets "Local network" next to online play.
  - The host's game is saved on their own PC.
  - Players on the same Wi-Fi/LAN find the host through local-network discovery and connect directly with Unity Transport (no Relay, no Unity services needed).
  - AI chat still needs internet; without it, NPCs use the pre-written lines.
- **Online status in the home menu (user request 2026-12-08):**
  - When the online service (Unity Gaming Services) is unreachable or down, the online-play buttons are disabled and an "offline" note is shown. LAN play stays available.
  - When online, the home menu shows the number of players online.
- **Codex for images (user authorized 2026-12-08):** the user's Codex CLI is logged in on this PC, and Claude may use it for image generation: `codex exec -s workspace-write -C <dir> --skip-git-repo-check -o last.txt -` with the prompt on stdin. Raw results go to `ArtSource/AI-Images/` and the used ones are copied into `Assets/_Game/Art/UI` and listed in CREDITS.md. The UI follows the user's mockup: dark-green header bars, white card bodies, green primary buttons, yellow "order" button, city art in the main menu.
- **Voice (user decision 2026-12-08, for Phase 4):** free OS voices for English and Arabic (Windows SAPI/OneCore, Android TextToSpeech), each NPC with its own voice/pitch. Kurdish Sorani is text-only for now. Nothing paid.
- **Cloud Code module format:** `com.unity.services.cloudcode` 3.1.1 limits `.ccmu` modules to Unity 6000.7+, so the AI proxy is a legacy `.ccmr` .NET 8 solution in `CloudCode/KurdiMartAI/`, referenced by `Assets/_Game/CloudCode/KurdiMartAI.ccmr` and called with `CloudCodeService.Instance.CallModuleEndpointAsync`. Move it to `.ccmu` after an upgrade to Unity 6.7+.
- **AI provider = TokenRouter (user decision 2026-12-08), replacing OpenRouter as the main provider.**
  - Model: `deepseek/deepseek-v4.1-flash-1017-free` through TokenRouter's OpenAI-compatible API (`https://api.tokenrouter.com/v1/chat/completions`).
  - Key: Secret Manager `TOKENROUTER_API_KEY`. Optional `TOKENROUTER_MODELS` overrides the model list; only ids ending in "free" are ever used, because TokenRouter's model list has no prices.
  - Thinking is turned off with `thinking: {type: disabled}` plus `chat_template_kwargs: {thinking: false, enable_thinking: false}`. Without both, Sorani prompts sometimes spend all the tokens thinking.
  - The account balance is $0; the free DeepSeek costs nothing. The other "free" model there (Nemotron nano) refuses with "insufficient_user_quota".
  - OpenRouter stays as an optional backup (`OPENROUTER_API_KEY`, free models only, largest first) and is used only if that secret is set.
  - Speed: replies usually take 3–9 s, sometimes up to 17 s. TokenRouter now and then answers "overloaded" (HTTP 429); the server retries once after 1 s.
- **Testing tool:** the Unity CLI plus the `com.unity.pipeline` package is installed so Claude can run the build menu, Play mode and the Console itself (user approved 2026-12-08).
- The project spec lives in this file (CLAUDE.md) so every new Claude Code session loads it automatically.
- Commits: before each commit run `Tools/Track-LargeAssets.ps1` so any .asset over 10 MB goes to Git LFS.

## PROGRESS

(Update this section at the end of every phase.)

- Phase 1: done (2026-12-08).
  - All content is generated by code: menu **KurdiMart > Build Game Content** (scripts in `Assets/_Game/Scripts/Editor/KM*.cs`, about 4 minutes). It is safe to run again: assets keep their GUIDs, and the MainMenu and City scenes are regenerated, so manual edits to those two scenes are lost. The generated content is committed (from Phase 2 on), so a fresh clone plays without running it.
  - UI strings live in `Assets/_Game/Localization/Source/ui_strings.tsv` (key/en/ar/ckb) and are imported with **KurdiMart > Import UI Strings**. UXML uses `text="#key"`, and code uses `Loc.Get` / `Loc.Format`.
  - The City scene holds 10 supermarket plots. Plot 1 is the player's store; the other 9 show "free plot" signs. Houses on the north blocks have `DeliveryPoint_##` markers for Phase 5.
  - The Arabic and Kurdish translations need a review by a native speaker.
- Phase 2: done (2026-12-08). Tested in Play mode with the Unity CLI: stocking, customers, scan, cash change, overpricing reactions, ordering, day report, profile, leaderboards, signs.
  - **Products:** 214 products in 9 categories (53 electronics/digital), defined in `Assets/_Game/ScriptableObjects/Source/products.tsv` (names in en/ar/ckb). `Tools/Generate-ProductLabels.ps1` draws the fictional-brand labels (it only redraws when the script or data change). Fixtures: shelves, glass-door fridges, chest freezers (raised false floor so stock is visible).
  - **Networking:** every mode is a Netcode for GameObjects host. Solo = loopback, LAN = UDP discovery (`LanDiscovery`) + direct Unity Transport. In-scene NetworkObjects get their ids in `KMNetUtil`/`FinalizeNetworkScenes`. Host-authoritative: `StoreState` (money, prices, day, XP, save), `CashRegister`, `ShelfSection`, `DeliveryService`, `CustomerSpawner`.
  - **Customers:** NavMesh (baked at runtime on the host), shopping lists, price reactions (`Customer.cs`: >1.5x market = refuses and leaves angry), queueing, cash/card, short-change complaints. Bubble lines are pre-written (`bubble.*` keys); Phase 3 replaces/augments them with AI replies.
  - **Economy:** order on the office computer (category tabs), delivery boxes appear in the drop zone, daily bills, day/night lighting, OPEN/CLOSED sign, end-of-day report. A finished day saves as the start of the next day. Local saves: 3 slots in `persistentDataPath/saves`.
  - **Profile and leaderboards:** `PlayerProfile` (PlayerPrefs) holds market name + `StoreLogo` (packed int, drawn by `StoreLogoElement` with Painter2D). Shown on the 3D store sign (`StoreSign`, world-space UI Toolkit panel), the HUD brand chip and `LocalLeaderboard` (player saves vs 9 fictional AI rivals). Online leaderboards (UGS) come in Phase 6.
  - **World-space UI:** `KurdiMartSignPanelSettings` (renderMode WorldSpace) draws 100 panel pixels per meter. Use `WorldText` (localized key) or `StoreSign` instead of legacy TextMesh, which draws through other geometry in URP and cannot shape Sorani.
  - **README.md** with screenshots in `Docs/images` (made from Play-mode captures).
  - Known gaps: LAN co-op is not yet tested with two devices; art is still generated placeholder art (realistic pass is planned after Phase 2/3).
  - **Voice research (decided 2026-12-08: free OS voices for en/ar, Sorani text-only; see Decisions):** the user wants spoken AI reactions (prices, slow service, bad treatment) in ckb/ar/en with a different voice per NPC (male and female). Research result: en/ar can use free OS voices (Windows: David/Mark/Zira, Hoda/Naayf with the Arabic speech pack; Android Google TTS via `AndroidJavaObject`, per-NPC pitch/rate); Azure free tier (0.5M chars/month) has Iraqi Arabic voices. Sorani: no free voice licensed for commercial use (MMS-TTS has no ckb and is non-commercial; community ckb models are non-commercial); ElevenLabs Eleven v4 supports ckb but is paid (~$6/month Starter, commercial only on paid plans). Speech-to-text: Whisper has no Sorani; Meta Omnilingual ASR (Apache-2.0, ~350 MB ONNX via sherpa-onnx) lists ckb but accuracy is unverified. Ask the user before choosing a paid option.
- Phase 3: done in code (2026-12-08); live AI waits for the user to deploy the module and add the key (steps below).
  - **Server (Cloud Code module `KurdiMartAI`, `CloudCode/KurdiMartAI/`):**
    - Endpoints: `Chat` and `Status`. Secrets: `OPENROUTER_API_KEY` (required) and `OPENROUTER_MODELS` (optional, comma-separated priority list).
    - The server builds the system prompt with the hard safety rules, roast level, profanity note and language rules. It accepts only the clamped and whitelisted fields from the client (`PromptBuilder.Sanitize`).
    - It parses and validates the JSON reply (`ReplyParser`). It uses free models only, refreshes the free list every 30 min, and falls back on 429/5xx (`ModelRouter`).
    - Rate limit per player: 20/min, 800/day. A reply cache is used for requests without history.
    - Unit tests: `dotnet test CloudCode/KurdiMartAI/KurdiMartAI.sln`.
  - **Model test:** `Tools/Test-OpenRouterModels.ps1` sends the same NPC prompt in ckb/ar/en to the free models and writes `Logs/openrouter-model-test.md`. The key is read from `$env:OPENROUTER_API_KEY` or a hidden prompt, and is never saved.
  - **Client (`Assets/_Game/Scripts/Dialogue/`):**
    - `AiChatClient`: anonymous sign-in, 14 s timeout. After 3 failures the AI rests 90 s; on a permanent error (404 module, no key) it rests 6 min.
    - `NpcDialogueService`: host budget of 3 concurrent and 16/min.
    - `NpcProfile`: name, age, mood, budget and personality from the customer's seed. The personalities and names come from `npc_personalities.tsv` / `npc_names.tsv`, built with **KurdiMart > Build NPC Personalities**.
    - `FallbackLines`: pre-written lines in en/ar/ckb for each event and roast level. `LanguageDetector` and `ProfanityFilter`.
  - **Gameplay:** press E on a customer to open the chat panel (`NpcChatPanel`, right side). It has quick buttons, free typing, and rude actions (get out / push / rob).
    - Events that make customers react: overpricing, cheap prices, short or too much change, slow service (warning at 60% patience), giving up, no cashier, shove, robbery and insults.
    - AI actions: `leave_store`, `call_security` (police fine), `tip`, `complain` (bad review), plus a reputation delta.
    - The host runs the AI; lines are broadcast to all players by RPC. The chat feed (top left) shows the latest lines.
  - **UI restyle to the user's mockup:** main menu with city art (`Art/UI/menu_bg.png`), cart logo, dark-green icon buttons, green Play button and language pills. Light card theme for the price/order/payment/report panels (`StorePanels.uss` end) and the chat panel (`Chat.uss`).
  - Tested in Play mode: chat panel, Kurdish fallback replies, shove/rob (police fines), slow-service warning, overpriced lines per roast level, menu and panels screenshots. Not yet tested with the live AI (module not deployed when the phase ended).
- Phase 4: done (2026-12-08). Live AI is waiting for the user to add `TOKENROUTER_API_KEY` in the Dashboard (Secret Manager, production); Unity documents no CLI or admin API for secrets. After Phase 4 the main AI provider moved to TokenRouter (see Decisions); the notes below about the 550B OpenRouter model now describe the backup.
  - **AI everywhere (user request):** every NPC line asks the AI first; pre-written lines are only the fallback.
    - Model: pinned to `nvidia/nemotron-3-ultra-550b-a55b:free` (`ModelRouter.DefaultPriority`), then the other free models, largest first. Reasoning is turned off, `max_tokens` is 400.
    - Time limits: Cloud Code kills a call after 15 s, so the server has a 13 s budget (9 s for the first model) and the client waits 17 s.
    - Client budget: 4 concurrent requests, 17/min.
  - **Message structure (user request):** every NPC reply is FACT → JOKE → POINT, at most 22 words (`PromptBuilder.s_LineStructure`).
    - Each event has a "Your point" (what the line must get across). Overpricing adds "Nx the market price". The prompt has 3 shape-only examples and repeats the reply language in the user message.
    - `ReplyParser` strips \*actions\*, cuts at a sentence end over 28 words and rejects "as an AI" replies.
    - Tested live: 9–18 words per line, fresh jokes, the right language, the action matches the line.
  - **Language detection:** `LanguageDetector` tells Arabic from Sorani by letters only Arabic uses (ك ي ة ى أ إ ث ذ ض ظ and harakat).
    - Pre-written lines use the device language; AI lines carry the reply language (`NpcLineRpc` has a language parameter).
  - **NPC voices (`Scripts/Voice/`):** `NpcVoiceDirector` reads NPC lines aloud for NPCs within 14 m.
    - Each NPC gets its own voice, pitch and speed from its seed, gender, age, mood and anger. Kurdish is never spoken.
    - Windows: `WindowsSapiTts`, SAPI 5 through hand-written COM interop. It reads both OneCore and SAPI voice tokens and renders each line to a WAV on a worker thread, played by a 3D AudioSource on the NPC. Arabic needs the Windows Arabic speech pack.
    - Android: `AndroidTts` (TextToSpeech through JNI).
    - Setting **NPC voices** (on/off) in the Settings panel shows which languages have a voice.
  - **Voice input (decided: en+ar now, ckb later):** a mic button in the chat panel (tap, speak, tap again). `SpeechInput` picks the engine.
    - Windows: `WhisperSpeech` uses whisper.unity 1.4.0 (MIT, git package) on the CPU. The model `ggml-base-q8_0.bin` (78 MB) is downloaded on first use to `persistentDataPath/speech` and checked against its SHA-256, which comes from the HF API `lfs.oid`, not the CDN ETag. It is not in git or the build.
    - Android: `AndroidSpeech` uses SpeechRecognizer through JNI (ar-IQ, then ar on a language error). `KMAndroidManifestPatch` adds RECORD_AUDIO and the `<queries>` for TTS_SERVICE and RecognitionService.
    - Kurdish players see a "please type" note.
    - Tested in the Editor: model download (20 s); Whisper recognized two TTS-spoken English sentences word for word in 1.1–2.1 s; mic states (listening red, Kurdish grey + note).
  - **Not yet tested:** Android TTS/STT on a real phone (the code compiles), Arabic speech recognition (no Arabic voice installed to generate test audio), live AI replies in the game (no key yet).
- Phase 5: done (2026-12-08). Tested in Play mode with the Unity CLI: licenses, upgrades and back hall, staff, messes, tasks, a home delivery, local + cloud save.
  - **Data:** licenses, upgrades, staff jobs and the task pool are ScriptableObjects in `ScriptableObjects/Progression`, generated by `KMProgressionBuilder` (tables at the top of that file). `ProgressionCatalog` lists them; the network sends upgrade and task list indices, saves store ids.
  - **Licenses:** starters Drinks, Groceries, Snacks, Bakery; Household L2 30k, Dairy L3 45k, Frozen L4 70k, Electronics L6 200k, Digital L7 150k. `StoreState.IsProductUnlocked` = level + license (ordering and customers' shopping lists use it).
  - **Upgrades (`StoreUpgrades` on StoreManager):** aisle_b L2 35k, fridges L3 50k, freezers L4 60k, home_delivery L3 25k, back_hall L5 150k, hall_shelves L5 60k and hall_coolers L6 110k (both need back_hall). Store parts carry a `Buildable` (renderers, colliders and lights toggled, never SetActive, so in-scene NetworkObjects stay spawned); `DoorwayBlocker` is inverse. The host re-bakes the NavMesh after a purchase. Back hall = store-local z 12–17.4, doorway x 4.6–6.4.
  - **Save v2:** StoreSeed, licenses, upgrades, staff, tasks, task log. v1 saves get the starter licenses + licenses up to their level and the aisle_b/fridges/freezers upgrades. `CloudSaveStore` uploads every save to UGS Cloud Save (`store_slot_N`, player data) and on load picks the newer of local and cloud (`SavedAtUtc`). Anonymous sign-in, so the cloud copy belongs to this device's anonymous player until account linking comes (Phase 6).
  - **Staff (`Staff/`):** cashier 12k/day L3, restocker 10k L4, cleaner 6k L2. `StaffManager` spawns one `StaffMember` per hired job (customer body in green uniform + name tag, NavMeshAgent, host-run loops). Wages are charged at day end (report row "Staff wages"). Staff work does not count toward tasks.
  - **Tasks (`TaskBoard`):** 3 daily + 2 weekly from a pool of 22 (seeded by day/week and StoreSeed, filtered by level and required upgrade). `TaskBoard.Report(type, amount)` is called by sales, stocking, boxes, cleaning, deliveries, happy checkouts and day end. Rewards pay at once. Task board = Tab / touch "Tasks" button; tracker top right.
  - **Cleaning (`Cleaning/`):** `MessSpawner` drops spills/trash while open (40–90 s, max 6, also in the back hall); each mess costs rating per minute and at closing. E three times cleans (+XP, task progress).
  - **Home delivery (`Delivery/`):** with the home_delivery upgrade, neighbors order products that are on the shelves (computer page "Home delivery"). Accept takes the items off the shelves; carry them to the house's mailbox (`DeliveryHouse`, 12 houses on the north blocks, marker + HUD tracker). Late = order cancelled and −0.1 rating; fast = 10 % tip.
  - **Office computer** is now `ComputerPanel` with pages Order stock / Licenses / Upgrades / Staff / Home delivery.
  - **Fixed:** the checkout counter had sat in the store's doorway since Phase 2 (its prefab was still unsaved when the store was assembled, so its position override was lost); it is back at store (3.55, 2.6). EndDay no longer overwrites the day's fines.
  - **Not committed on purpose:** Unity added `com.unity.ai.assistant` + `com.unity.ai.inference` (and scripting defines, an app-ui config) by itself when the Editor opened; ask the user before keeping them.
  - Known gaps: staff/tasks/deliveries are host-run and only tested solo; the Arabic and Kurdish strings for Phase 5 need a native-speaker review.
- Phase 6: done (2026-12-08). Tested with two instances: Windows dev build + Editor in the same online store.
  - **Worlds (server, Cloud Code module `KurdiMartAI`, class `WorldDirectory`):** endpoints `ListWorlds`, `ListWorld`, `ClaimPlot`, `Heartbeat`. Plots live in Cloud Save custom data `kurdimart_world_{n}`, key `plot_{p}`, as a JSON string (owner, owner name, store, logo, slot, invite code, players, last seen). One plot per player per world; a returning owner gets the same plot and invite code.
    - The 7-day removal is lazy: any read of a world deletes stores not seen for 7 days, so no scheduled job is needed. "Online" = a heartbeat within 3 minutes; the host sends one every 60 s.
    - Rules in `WorldRules.cs` (tested in `WorldRulesTests.cs`, 24 tests pass). Deployed with `unity command services.deployment deploy_items --paths Assets/_Game/CloudCode/KurdiMartAI.ccmr`.
  - **Online co-op (client):** `GameNetwork.StartOnlineHostAsync` claims the plot, then creates a public Multiplayer Services session with Relay (`WithRelayNetwork`). The session's Netcode integration starts the host or client on our NetworkManager, so the rest of the game runs the same code as Solo/LAN. Session properties: `world` (String1), `invite` (String2, the store's code), `plot`.
    - `StartOnlineClientAsync(code)` finds the store by its invite code (Lobby filter on String2) and joins by id; if no store matches, it tries the code as a session code. Messages: store offline, full, wrong version.
    - Leaving: the host deletes the session and saves; clients return to the menu with "The host closed the store". Online hosts save like Solo/LAN hosts (`GameSession.IsLocalSave` = every host).
    - `OnlineServices`: sign-in (through `AiChatClient`), online status for the menu (a Lobby query that also counts players and open stores, cached 30 s), world directory calls. Lobby allows about 1 query per second per player, so lookups retry once.
  - **Menu:** Play shows "Online · N players in M stores" or "unreachable; LAN still works" and enables/disables the online button. World cards show plots taken/open; the world screen lists its stores (logo, owner, open/closed days). Build → slot list (online host) → claim + open.
  - **In game:** the HUD world chip shows "World · Plot N · Online · code XXXXXX"; the pause menu shows the invite code and the players. Team chat (Enter / Chat button) with 6 quick emotes; lines go through the host (rate-limited) to everyone, show in the chat feed and over the sender's head (profanity filter applies). Tasks: "Give to…" cycles the assignee (any player can assign; everyone's work still counts); the assignee gets a notice; tasks of a player who leaves are freed.
  - **Testing tip:** a dev Windows build can be driven by the Unity CLI if Project Settings > Pipeline > Runtime "Enable in Development builds" is on (it was turned on only for the test and turned off again). Builds go to `Builds/` (git-ignored).
  - Known gaps: when the **Editor** hosts, a built player could not connect (Relay connect timed out); the built player hosting and the Editor joining works. Probably the Editor's throttled loop, but test it with two builds or two PCs. After an online session, stopping Play mode logs 2 NullReferenceExceptions inside Netcode's `NetworkSceneManager.Dispose` (Editor only). Not built yet: visiting other players' stores as a shopper, stores run by NPC staff while the owner is offline, daily staff costs while offline, account linking (cloud saves still belong to the device's anonymous player). These need a design decision with the user.
  - **Not committed on purpose:** the auto-added AI packages (see Phase 5), and the changes the builds made by themselves (glass/PET material `_SrcBlend`, URP asset/global settings, Addressables profile data, GraphicsSettings, UnityConnectSettings, ScriptableBuildPipeline.json).
- Phase 7: done (2026-12-08). Tested in Play mode with the Unity CLI: realistic street, store and sunset; customers walking, queueing, talking; Kurdish outfits; cars; tutorial; sounds.
  - **Art pipeline:** `python Tools/prepare_realistic_art.py` (Poly Haven / ambientCG CC0 textures, 3 HDRI skies, leaf textures, 9 prop models) and `python Tools/prepare_characters.py` (13 Rocketbox avatars + 18 clips) copy the used files from the git-ignored `ArtSource/` into `Assets/_Game/Art/Realistic` and `Assets/_Game/Art/Characters`. A fresh clone uses the committed copies. `KMRealistic` loads them; `KMMaterials.Pbr` builds URP Lit PBR materials (mask map R metal, G AO, A smoothness; detail maps on facades).
  - **Sky and light:** `KMSkyBlend.shader` blends two HDRI cubemaps; `DayLighting.Apply(hour)` goes night → sunset → day → sunset → night with matching reflections, ambient and fog. Post-processing: ACES, bloom, slight warm white balance, vignette.
  - **Quality levels** (`KurdiMart > Setup Quality Levels`, part of the build): Medium (Android default), High (Windows default), Low; `GraphicsApplier` finds them by name.
  - **Props (`KMProps`):** leaf-card trees and bushes (3 + 2 variants, LOD cull) and Poly Haven models (bins, planters, crates, hand truck, trash bags, utility box, wet-floor sign, cardboard boxes) as prefabs in `Prefabs/Props`.
  - **Cars (`KMCars`):** generated, no brands: sedan, hatchback, SUV, pickup, taxi; lofted smooth body, tinted glass, pillars, alloy wheels, lights, plates; 10 regional paint colors. Real downloaded car models were not used: no CC0 realistic car can be downloaded without an account (Poly Haven has no vehicles). If the user downloads free models (Sketchfab / Asset Store), import them and swap them in `KMCars.Place`.
  - **NPCs (`KMCharacters`, `CharacterLibrary`, `CustomerLook`):** Rocketbox avatars with Humanoid clips (idle, walk, wait, talk, angry, laugh, shrug, nod, take). The clips copy the avatar of a real model (`CopyFromOther`): an avatar made from a clip's own first frame bent the men forward. `MoveScale` matches the step rate to the agent speed (male walk clip 1.0 m/s, female 1.16 m/s). Jaw blendshape talks, eyes blink. The builder reuses `NPC.controller` and re-imports the avatar prefabs at the end (stale null controller in the same Editor session otherwise).
  - **Kurdish outfits (`KMKurdish`):** 4 men (shal u shapik in one wool color, wide patterned sash, jamana turban fitted to the head skin) and 4 women (long bright dress with sequins, dark vest with gold trim, gold waist band), made by recoloring Rocketbox clothing per body region (triangles painted into UV space by skeleton weights; folds kept with a local-mean shading). They are mixed into the customer pool (10 male / 9 female bodies).
  - **Checkout queue:** customers line up one behind another and face the person in front (`CashRegister.QueueFacing`); the first one faces the counter.
  - **Audio:** `SoundLibrary` (`Resources/KM_SoundLibrary`) + `GameAudio` (pooled 3D sources, menu/store music crossfade, city ambience, UI clicks); host sounds go to everyone through `StoreState.SoundRpc`. Music and sound volume in Settings. All CC0 (see CREDITS.md).
  - **Tutorial:** `TutorialGuide`, 10 steps detected from the game state, shown once (`km.tutorialDone`), skippable.
  - **Docs:** CREDITS.md (all assets and licenses), BUILDING.md (Windows .exe, Android .apk/.aab, keystore), README updated.
  - Known gaps: not tested on a real Android phone; no release build was made in this session; the Kurdish/Arabic strings for the tutorial need a native-speaker review; men's trousers keep the Rocketbox jeans/trouser shape (traditional shal trousers are wider).
