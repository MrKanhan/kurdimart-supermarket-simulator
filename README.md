<div align="center">

<img src="Docs/images/hero.jpg" alt="A KurdiMart supermarket with its Kurdish sign on a sunny city street" width="100%">

# KurdiMart Supermarket Simulator

**کوردی مارت · سیمولەیتەری سوپەرمارکێت** &nbsp;·&nbsp; **كوردي مارت · محاكي السوبرماركت**

Run your own corner supermarket in a Kurdish city: order stock, fill the shelves, set fair prices,<br>
count the change right, and keep customers who have *opinions* coming back.

![Unity](https://img.shields.io/badge/Unity-6.6-222c37?logo=unity&logoColor=white)
![Render pipeline](https://img.shields.io/badge/Render-URP-1e8c4e)
![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android-1c6fb8)
![Languages](https://img.shields.io/badge/Languages-English%20%7C%20عربي%20%7C%20کوردی-f2b705)
![Status](https://img.shields.io/badge/Status-All%207%20phases%20done-2b8a3e)

[Features](#features) · [Screenshots](#screenshots) · [Roadmap](#roadmap) · [Getting started](#getting-started) · [Controls](#controls) · [Under the hood](#under-the-hood)

</div>

---

## Features

<table>
<tr>
<td width="50%" valign="top">

### 🛒 Run the store
- **214 products** in 9 categories: groceries, drinks, dairy, frozen food, snacks, household goods, plus **53 electronics and digital items** (phones, earbuds, PC parts, game codes)
- Every product has its own **fictional local brand**, label and price, inspired by what Kurdistan's shops sell. No real brands or logos are used.
- Shelves, glass-door fridges and chest freezers: each product goes where it belongs
- Order stock on the office computer. Delivery boxes land on the forecourt; carry them in, open them and stock the shelves.

</td>
<td width="50%" valign="top">

### 💸 Money and customers
- Set your own prices. Customers compare them to the market price and **react**: overcharge and they complain, leave and your rating drops.
- Run the register: scan every item, then count out **cash change in Iraqi dinars** or type the amount on the card terminal
- A day/night cycle with an open/close sign, daily bills and an **end-of-day report**
- XP and levels: higher levels unlock more products to sell

</td>
</tr>
<tr>
<td valign="top">

### 📈 Grow the business
- **Licenses** for new product categories (household, dairy, frozen food, electronics, digital)
- **Store upgrades:** a second aisle, fridges, freezers and a whole **back hall** with its own shelves and coolers
- **Hire staff:** a cashier, a restocker and a cleaner, each with a daily wage
- **Daily and weekly tasks** (Tab) with money and XP rewards, a task log and an on-screen tracker
- **Spills and trash** to clean before customers notice, and **home deliveries** to mailboxes at houses in the neighborhood
- Progress is saved on your device and in the **cloud**

</td>
<td valign="top">

### 🏷️ Your brand
- Name your market and design its **logo**: 12 emblems, 4 badge shapes, 12 colors
- Your name and logo appear on the **store sign**, in the HUD and on the leaderboards
- **Leaderboards** for money, level, customers, items sold, deliveries, best day and days played, against rival stores in the city

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### 🌍 Made for Kurdistan
- Full **English, Arabic and Kurdish Sorani** UI, with correctly joined letters (ڕ ڵ ۆ ێ ە پ چ ژ گ ڤ)
- One font for all three scripts: IBM Plex Sans Arabic
- Play **solo** (saved on your device), with friends on the **same Wi-Fi**, or **online**: open your store on a plot in one of 10 city worlds and invite up to 3 friends with a 6-character code
- **Team chat and quick emotes** (Enter), and tasks you can give to a teammate
- Built for **PC (keyboard and mouse) and Android (touch controls)**

</td>
</tr>
</table>

> **Coming next:** realistic visuals, sound, a tutorial and Windows/Android builds. See the [roadmap](#roadmap).

## Screenshots

<table>
<tr>
<td width="50%"><img src="Docs/images/interior.jpg" alt="Store interior with shelves, fridges and the checkout"><br><sub><b>Your store:</b> shelves, fridges, freezers and the checkout counter</sub></td>
<td width="50%"><img src="Docs/images/aisle.jpg" alt="A customer shopping next to a full shelf"><br><sub><b>Customers</b> pick items from their shopping list and queue to pay</sub></td>
</tr>
<tr>
<td><img src="Docs/images/checkout.jpg" alt="Cash payment panel with banknote buttons"><br><sub><b>Cash register:</b> count the change in dinar banknotes</sub></td>
<td><img src="Docs/images/queue.jpg" alt="A customer complaining that the queue is too long"><br><sub>Make them wait and they let you know: <i>"This queue is longer than the one at the passport office. Bye."</i></sub></td>
</tr>
<tr>
<td><img src="Docs/images/order.jpg" alt="Ordering stock on the computer by category"><br><sub><b>Order stock</b> by category on the office computer</sub></td>
<td><img src="Docs/images/price.jpg" alt="Setting a product price"><br><sub><b>Set prices</b> against cost and market price</sub></td>
</tr>
<tr>
<td><img src="Docs/images/report.jpg" alt="End of day report"><br><sub><b>End-of-day report:</b> sales, costs, rating and profit</sub></td>
<td><img src="Docs/images/freezers.jpg" alt="Chest freezers with frozen food"><br><sub><b>Frozen food</b> in chest freezers, fresh drinks and dairy in the fridges</sub></td>
</tr>
<tr>
<td><img src="Docs/images/profile.jpg" alt="Profile screen with logo designer"><br><sub><b>Profile:</b> market name, logo designer and career stats</sub></td>
<td><img src="Docs/images/leaderboard.jpg" alt="Leaderboard against rival stores"><br><sub><b>Leaderboards</b> against the city's rival supermarkets</sub></td>
</tr>
<tr>
<td><img src="Docs/images/menu.jpg" alt="Main menu in Kurdish"><br><sub><b>Main menu</b> (shown in Kurdish Sorani)</sub></td>
<td><img src="Docs/images/open-sign.jpg" alt="Open sign in Kurdish at the shop window"><br><sub>Signs follow your language setting</sub></td>
</tr>
<tr>
<td><img src="Docs/images/online-invite-code.png" alt="Pause menu with the store's invite code and the players"><br><sub><b>Online store:</b> share the invite code, up to 4 players</sub></td>
<td><img src="Docs/images/coop-team-chat.png" alt="Team chat with quick emotes and a mixed Kurdish and English line"><br><sub><b>Team chat</b> (Enter) and quick emotes</sub></td>
</tr>
</table>

<details>
<summary><b>All 214 product labels</b>: every one is generated, with a fictional brand (click to open)</summary>
<br>
<img src="Docs/images/labels.jpg" alt="A sheet of generated product labels in Kurdish, Arabic and English">
</details>

## Roadmap

| Phase | What it adds | Status |
|---|---|---|
| 1 · Foundation | First-person controls (PC and touch), store room, shelves and boxes, checkout counter, city with 10 plots, main menu and settings, 3 languages | ✅ Done |
| 2 · Customers and economy | 214 products, NavMesh customers, prices and reactions, cash and card checkout, ordering and delivery, day/night, end-of-day report, profile and logo, leaderboards, solo and local-network play | ✅ Done |
| 3 · AI NPC chat | AI personalities through a secure server proxy (Unity Cloud Code + OpenRouter free models), chat panel with quick-chat and free typing, reactions to prices, wrong change, slow service, shoving and robbery (police fines, tips, bad reviews), roast-level setting, pre-written lines in 3 languages when offline, restyled menu and panels | ✅ Done |
| 4 · Languages and voice | Complete translations, language auto-detect, NPCs speak their lines aloud with a different voice per NPC (free system voices: English and Arabic; Kurdish text-only), mic button to talk to NPCs (English and Arabic: offline Whisper on Windows, the phone's recognizer on Android), short funny AI replies (free DeepSeek V4.1 Flash through TokenRouter) | ✅ Done |
| 5 · Progression | Product licenses, store upgrades and a back hall, staff (cashier, restocker, cleaner), daily and weekly tasks with a task board and tracker, spills and trash, home deliveries to mailboxes, cloud save | ✅ Done |
| 6 · Online co-op | Unity Gaming Services: 10 city worlds with 10 plots each, open your store online (Lobby + Relay) and invite up to 3 friends with a code, online status and players online in the menu, team chat and emotes, give tasks to teammates, stores closed for 7 days leave the map | ✅ Done |
| 7 · Visuals and polish | Realistic PBR textures (CC0), HDRI skies blending from day to sunset to night, post-processing, realistic trees and street props, realistic NPCs (Microsoft Rocketbox) that walk, wait, talk with lip movement, blink and show emotions, sound effects and music, a first-time tutorial, Low/Medium/High quality levels, Windows and Android build guide | ✅ Done |

> How to make a Windows `.exe` or an Android `.apk`/`.aab`: see [BUILDING.md](BUILDING.md).

## Getting started

**You need:**
- **Unity 6.6** (6000.6.12f1) with the Android and Windows build modules
- **Git LFS**, because images and models are stored with LFS

```powershell
git lfs install
git clone https://github.com/MrKanhan/kurdimart-supermarket-simulator.git
```

1. Open the folder in Unity Hub (**Add → Add project from disk**). The first import takes a few minutes.
2. Open `Assets/_Game/Scenes/MainMenu.unity` and press **Play**.
3. Choose **Play → a world → Build a supermarket → Play solo**.

All content (city, store, products, labels and scenes) is generated by editor scripts. To rebuild it after changing a generator, run **KurdiMart → Build Game Content** (about 4 minutes). Edit translations in `Assets/_Game/Localization/Source/ui_strings.tsv`, then run **KurdiMart → Import UI Strings**.

## Controls

| Action | PC | Android |
|---|---|---|
| Move / look | `W A S D` + mouse | Left joystick / drag on the right side |
| Run | `Shift` | Run button |
| Use: pick up, scan, talk to a customer, open sign | `E` | Use button |
| Place a product from the box | Left click | Place button |
| Take a product back | Right click | Take button |
| Open a box / put a box down | `R` / `G` | Open / Drop buttons |
| Set price | `T` while looking at a shelf | Price button |
| Task board | `Tab` | Tasks button |
| Team chat and emotes | `Enter` | Chat button |
| Clean a spill / pick up trash, hand over a parcel | `E` | Use button |
| Talk by voice (English, Arabic) | 🎤 in the chat panel: tap, speak, tap again | 🎤 in the chat panel |
| Pause menu | `Esc` | ☰ |

## Under the hood

- **Engine:** Unity 6.6, URP, new Input System
- **UI:** UI Toolkit everywhere, including world-space panels for the store signs. Unity's text engine shapes Arabic and Kurdish text correctly, which TextMeshPro could not do for Sorani.
- **Netcode:** Netcode for GameObjects 2.14. Every game runs as a host: solo uses a loopback connection, local-network play uses UDP discovery, and online stores use a Unity Multiplayer Services session (Lobby + Relay). Money, stock, prices and customers are always decided by the host.
- **AI navigation:** the store's NavMesh is baked at runtime on the host
- **Data:** products are defined in one table (`ScriptableObjects/Source/products.tsv`, with names in 3 languages). `Tools/Generate-ProductLabels.ps1` draws their labels.
- **Backend:** Unity Gaming Services: Authentication, Cloud Code (AI proxy with the API key in Secret Manager, and the world directory of plots and invite codes), Cloud Save, Lobby and Relay. No API key ever ships in the game or this repository.

<details>
<summary><b>Project layout</b></summary>

```text
Assets/_Game/
├── Scripts/          C# by system: Player, Inventory, Shelves, Checkout, Customers,
│                     Economy, Net, Save, Store, UI, World, Localization, Progression,
│                     Staff, Cleaning, Delivery, Dialogue, Voice, Editor (generators)
├── Prefabs/          Store fixtures, products and boxes, player, customer, network root
├── ScriptableObjects/Products, licenses, upgrades, staff jobs, tasks, worlds
├── Scenes/           MainMenu, City
├── UI/               UXML screens, USS styles, fonts, panel settings
├── Art/              Generated materials and labels, Realistic (CC0 textures, skies,
│                     props), Characters (Rocketbox avatars and animations)
├── Audio/            Sound effects, music, ambience (CC0)
└── Localization/     String tables (en, ar, ckb) and their TSV source
Tools/                Label generator, art and character preparation, Git LFS helper
Docs/images/          README screenshots
```

</details>

## Credits

Fonts, packages and every third-party asset with its license are listed in [CREDITS.md](CREDITS.md). All product brands in the game are fictional.

## License

This is a private project. No open-source license has been granted yet; all rights are reserved by the project owner.
