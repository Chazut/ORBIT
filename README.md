<p align="center">
  <img src="branding/orbit-logo-1024.png" width="130" alt="ORBIT" />
</p>

<h1 align="center">ORBIT for SPT 4.1 and 5.0</h1>

<p align="center">
  <b>Objective-driven Raid Bot Intelligence Tactics</b><br/>
  Solo &amp; Fika
</p>

<p align="center">
  <img src="https://img.shields.io/github/stars/Chazut/ORBIT?style=flat-square&label=STARS&color=007ec6" alt="GitHub stars" />
  <img src="https://img.shields.io/github/issues/Chazut/ORBIT?style=flat-square&label=ISSUES&color=44cc11" alt="GitHub issues" />
  <img src="https://img.shields.io/github/downloads/Chazut/ORBIT/total?style=flat-square&label=DOWNLOADS&color=44cc11" alt="GitHub downloads" />
</p>

**[Download ORBIT 4.0.0 RC2](https://github.com/Chazut/ORBIT/releases/tag/4.0.0-rc2)** · [All releases](https://github.com/Chazut/ORBIT/releases) · [Changelog](CHANGELOG.md) · [Discord](https://discord.com/channels/875684761291599922/1509314495019745451) · [Report a bug](https://github.com/Chazut/ORBIT/issues)

ORBIT gives bots something to do between fights. PMCs visit quest locations, rush spawns, hunt bosses, loot, upgrade their gear and extract. Scavs patrol and loot. Ghost Mode keeps distant bots moving while reducing CPU load.

[Chazut](https://github.com/Chazut) and [Fums](https://github.com/MrFums) maintain both versions in this repository. Fums ported ORBIT to SPT 5 and tested the first release candidate.

> ⚠️ Built on Phobos's MIT-licensed foundation, with [Janky's](https://sp-mod.com/user/72916/jankytheclown) permission.

[Features](#features) · [Install & start](#install--start) · [Moving to SPT 5](#moving-from-41-to-50) · [Customize](#customize) · [Compatibility & Fika](#compatibility--fika) · [Help & FAQ](#help--faq) · [Contribute](#contributing) · [About ORBIT](#about-orbit) · [Credits & support](#credits--support)

**Player guides** · [SPT 4.1 wiki](https://github.com/Chazut/ORBIT/wiki) · [SPT 5 guide](docs/README.md)

## Features

### More to do in every raid

| Feature | What you can encounter |
|---|---|
| **Raid objectives** | PMCs and AI PlayerScavs loot, hunt and visit quest locations. Vanilla and modded quests enter the same draw when they have a reachable destination on the map. |
| **Rush objectives** | PMC squads rush spawn sectors, boss areas, marked rooms or custom destinations. |
| **Sniper positions** | A scoped PMC takes a firing position while squadmates guard nearby. |
| **Ambushes & extract camps** | Squads hold hotspots or wait near extracts, using cover and sightlines. |
| **Airdrops** | Squads approach falling crates and cover each other while looting. |
| **Multi-step operations** | Squads turn on power, operate switches and open doors to reach KIBA, ULTRA Medical, the Saferoom, D-2 and other destinations. |
| **Looting** | Bots search loose loot and containers, and visit eligible bodies by distance. When making room for valuables, they keep medical supplies, grenades, keys, dogtags and ammunition or magazines for their equipped weapons. |
| **Medical supplies** | Bots pick up cheap medicine until they can restore 400 HP and cover three uses of each treatment, including heavy and light bleeds, fractures, surgery and pain relief. Multi-purpose kits share their remaining charges across those needs. |
| **Full area search** | A loot objective has a 20% chance to become a full search. The squad checks every accessible loose item and container in the cell, across floors, with its usual pickup filters. It can pause for combat and resume. Adjust **Full area search chance** under **Main objectives**. |
| **Equipment upgrades** | Bots swap weapons, armour, rigs, bags and headsets, and strip useful attachments from weapons. |
| **Squads & personalities** | Squadmates share goals, cover each other while looting and regroup. With SAIN installed, personalities shape travel, risk and priorities. |
| **Extraction** | PMCs and AI PlayerScavs leave based on objectives, loot, time or injuries. Includes supported conditional exits and backpack drops. |

*Regular Scavs use separate roaming and looting behaviour. Special objectives vary by bot type, personality and settings.*

### What's different on SPT 5?

- Black Division and RUAF are part of the base game. You can adjust their roaming, looting and Ghost Mode settings or leave them on vanilla AI.
- Bots can shoot padlocks from the correct side and loot locked crates. On Labs, PMC squads can switch on power to use the elevators, gates or water collector.
- ORBIT stays off on Terminal, Icebreaker and the tutorial.

### Ghost Mode

Distant bots can keep moving, looting and investigating gunfire without running their full physical simulation. Supported bosses and factions can keep their own routines. Terrain, weather and visibility affect off-screen encounters.

Choose simulated fights with gunfire, wounds and lootable casualties, let bots wake up for real fights, or turn off Ghost combat. Bots also wake up when you get close or look through a scope. You can enable waking while spectating.

**Keep specific bots awake.** Under **Ghost Mode > Allow Ghost Mode by bot type**, turn off **Goons** to keep Knight, Big Pipe and Birdeye awake while ORBIT still controls them. A single excluded member keeps the whole squad awake, even above the limit. All types start enabled, including in older presets.

**Choose when bots sleep.** With **Sleep by default** on, eligible bots can sleep just beyond the wake distance and don't count towards **Minimum awake bots**. With it off, ORBIT-controlled bots use standard PMC distances and bots using their own AI stay awake. PMCs and AI PlayerScavs always use standard distances when allowed.

**Limit CPU use in crowded raids.** Set **Ghost Mode > Limiter > Maximum awake bots**. The default of **0** leaves the limit off. The nearest groups get priority, including eligible bots running their own AI. A squad of three uses three slots and stays together.

<details>
<summary>Why can the awake count go above the limit?</summary>

- Visible bots, ongoing actions such as combat and bots within 50 m of a player can temporarily push the count above the target. A shorter configured wake distance takes precedence.
- At capacity, proximity to another bot only triggers a wake within 25 m or the configured hostile wake distance, whichever is shorter.
- New off-screen fights in Real mode wait for enough slots for both groups. If the minimum exceeds the maximum, the maximum wins.

</details>

### Make it your raid

- **Web UI & presets** let you tune behaviour, Ghost Mode and faction control, save and share setups, and override supported settings per map.
- **Zone editor** lets you draw areas that attract or repel bots, filter by floor or bot type and adjust player convergence.
- **Door capture** creates custom room-rush points directly from an in-game door.
- **Diagnostics** include debug ZIP export and optional Raid Review data.

> **ORBIT handles activity between fights and Ghost simulation.** SAIN or the game's AI handles awake combat. Your spawn system handles spawns and starting gear.

<a id="installing"></a>

## Install & start

### Requirements

Choose the ZIP that matches your SPT version. Both builds come from the same codebase. Keep the ORBIT client and server on the same release.

| Your game | Required mods | Setup guide |
|---|---|---|
| **SPT 4.1.x** (Mono) | [BigBrain](https://sp-mod.com/mod/902/bigbrain), [Waypoints](https://sp-mod.com/mod/827/waypoints-expanded-navmesh) and [SAIN](https://sp-mod.com/mod/791/sain-solarints-ai-modifications-full-ai-combat-system-replacement) | [Installation](https://github.com/Chazut/ORBIT/wiki/Installation-and-updating) · [Quick start](https://github.com/Chazut/ORBIT/wiki/Quick-start) |
| **SPT 5.0.x** (IL2CPP) | [BigBrain 2.0.0](https://sp-mod.com/mod/902/bigbrain) and [Pathing Fixes](https://github.com/MrFums/PathingFixes-SPT5) | [Installation](docs/Installation-and-updating.md) · [Quick start](docs/Quick-start.md) |

**SAIN is optional on SPT 5.** Without it, bots fight with the game's own AI and PMC squads use the Average personality. If you use SAIN, [SAIN Personality Mixer](https://github.com/Chazut/SAIN-Personality-Mixer) lets you set PMC personality chances in F12 regardless of level or gear.

### Installation

1. Close the game and SPT server.
2. Install the dependencies for your version. Extract the **complete ORBIT ZIP** into the folder containing `EscapeFromTarkov.exe`. Merge the folders.
3. Start the server, launcher and game.
4. If you use SAIN, **turn SAIN extraction OFF** and save your SAIN preset so ORBIT handles extraction.
5. Open **F12 > ORBIT > Open web config UI**. Start with the **Default** preset, click **Save**, then play a raid.

With the server running, you can also open `https://127.0.0.1:6969/orbit` directly. Use your server's address if different.

Keep **Ghost Mode**, **Ghost movement** and **Vanilla / faction movement** ON for your first test.

### Updating

Close the game and server. Back up `SPT_Runtime/user/mods/ORBIT`, including `presets/library.json`, then extract the full update over your installation. You can update directly from Fums' SPT 5 RC1. Keep your presets and check the [release notes](CHANGELOG.md) for changes.

## Moving from 4.1 to 5.0

On SPT 4.1, go to **Presets > Export preset ZIP** and include both settings and zones. Extract that ZIP into your SPT 5 folder with the server closed. Start the server and select your preset.

Customs 1.3, Interchange Rework and Lighthouse Rework are the standard layouts on SPT 5. If you edited zones for both layouts on 4.1, ORBIT uses the reworked ones. If you only edited the original map, ORBIT keeps those edits. Check the result in the [zone editor](docs/Zones-and-map-settings.md) before your first raid.

<a id="settings"></a>

## Customize

Most changes apply next raid. **Restart the game after changing faction takeover or Vanilla switches.** To leave a faction entirely to its own AI, enable its **Vanilla** switch on the **Factions** page.

### Presets

Use **Presets > Save as new preset**. Apply or export behaviour settings, zones, or both. Editing Default or an addon creates a personal copy.

### Find the setting you need

| I want to... | Look here |
|---|---|
| Change objectives | Main objectives, Rush objectives, Ambush & camping, Multi-step operations |
| Change how PMCs travel or loot | SAIN personalities and Looting |
| Keep squads in the raid longer | Adjust loot, objective completion and time triggers under Extraction |
| Reduce simulated Ghost deaths | Set fight frequency to Rare and lower lethality under Ghost Mode |
| Keep a faction's original routines | Leave takeover off or enable its Vanilla option under Factions |
| Change where bots travel | Zone editor, Zones & convergence and Map settings |
| Share my setup | Presets > Export preset ZIP |

### Shape the map

Draw attraction/avoidance zones, set their radius, filter by floor or bot type, and edit rush destinations. Zones affect ORBIT-controlled bots.

**SPT 4.1 only.** With [Fums' Customs 1.3 backport](https://sp-mod.com/mod/3434/fums-13-customs-backport), choose **Customs 1.3 (Fums)** in the editor. On first startup, each existing preset gets a separate copy of its Customs zones and rush points, including custom and sniper points. After that you can tune either layout independently. The editor uses the classic Customs map as a reference.

[See the visual zone editor](https://imgur.com/8zGYnfK.png)

### How do I attract bots to my quest area?

When a squad rolls a quest objective, it favors quests near its leader's level. Under **Main objectives > Quest selection**, **Include modded quests** and **Favor active player quests** are both on by default. A quest with a reachable step that a human player still needs gets **4 times its usual weight**. You can change the multiplier or turn off the bonus to use the regular level weighting. A quest with several markers still gets one entry in the draw. Bots can visit the location of a spawned quest item and leave the item for you.

By default, nearby regular scav patrols favor areas where you still need kills for tasks like **Rite of Passage**, **Long Road** and **Safe Corridor**. ORBIT checks progress every 30 seconds using the player quest data available to the host. To turn this off or adjust the default 700 m range, open **Zones and convergence → Active quest zones**, save your changes and start a raid.

You can also set up a hotspot manually.

1. Open **Zone editor** and select your map/layout.
2. Double-click the quest location to create a zone, or select an existing one.
3. Choose the targets you need under **Bot types** and set **Zone floor** if relevant.
4. Keep **Force min/max** positive for attraction. **Radius min/max** controls how far the attraction reaches along nearby routes.
5. Enable **Kill-main anchor** if you also want PMCs and AI PlayerScavs to choose this area as a hunting objective.
6. Click **Save** and test in a new raid. Increase force for a stronger pull, or radius to reach farther.

Only **ORBIT-controlled bots** follow zones. For regular Scavs, increase **Scavs area roaming** if you want them to leave their usual areas. Results depend on their routes and other objectives.

### Community setups

[Baseline Zones by FoxHead](https://sp-mod.com/addon/124/baseline-zones) · [Live Like by TomiNyxer](https://sp-mod.com/addon/135/live-like-orbit-full-config-routes). Check version compatibility before importing.

**SPT 4.1** · [Configuration guide](https://github.com/Chazut/ORBIT/wiki/Configuration-guide) · [Presets & addons](https://github.com/Chazut/ORBIT/wiki/Presets-and-addons) · [Zone editor guide](https://github.com/Chazut/ORBIT/wiki/Zones-and-map-settings)

**SPT 5.0** · [Configuration guide](docs/Configuration-guide.md) · [Presets & addons](docs/Presets-and-addons.md) · [Zone editor guide](docs/Zones-and-map-settings.md)

## Compatibility & Fika

### Other mods

Check that each mod supports your version of SPT. See the [SPT 4.1 compatibility notes](https://github.com/Chazut/ORBIT/wiki/Compatibility) or the [SPT 5 compatibility guide](docs/Compatibility.md).

| Mod or system | What to know |
|---|---|
| **SAIN** | Required on 4.1 and optional on 5.0. Let only one mod handle extraction. |
| **Spawn & loadout mods** | ORBIT takes over after bots spawn. On 4.1, [ABPS](https://sp-mod.com/mod/2097/abps-acids-bot-placement-system) and [APBS](https://sp-mod.com/mod/1594/apbs-acids-progressive-bot-system) can handle spawns and starting gear. |
| **[Raid Review](https://sp-mod.com/mod/1479/raid-review)** | Replay routes, objectives, looting and Ghost activity on 4.1. The integration is untested on 5.0. |
| **Faction mods** | On 4.1, configure supported factions individually. SPT 5 supports native factions such as Black Division and RUAF. Mods that add new factions are unsupported on 5.0. |
| **Bot Healing Fixes** | ORBIT pauses the supported medicine routine during native Ghost Mode. Awake bots keep the mod's healing behaviour. |
| **PiP Disabler** | ORBIT can wake bots in your scope, including supported remote views with Fika. |
| **Questing Bots, Looting Bots & Phobos** | Incompatible. These mods can try to direct the same bots. |
| **Other AI limiters and culling mods** | Avoid running multiple systems that put the same bots to sleep. |
| **Smoothie** | Players have reported movement and animation issues. |

### Playing with Fika

Both RC2 ZIPs include Fika support in `ORBIT.dll`. Remove any old standalone `Orbit.Fika.dll`. Install the server component on the SPT server and matching client builds and dependencies on the host, joining players and any headless client. The Fika component stays inactive in solo games.

The integration synchronises Ghost gunfire, supported doors and switches, remote scope views, car extraction state and each bot's final position before death. Configuration comes from the SPT server.

**Multiplayer testing is still pending.** If you're building from source, build with a matching Fika installation to embed the integration. A solo build leaves it out.

[SPT 4.1 Fika setup](https://github.com/Chazut/ORBIT/wiki/Fika) · [SPT 5 Fika setup](docs/Fika.md)

## Help & FAQ

### ORBIT or Questing Bots + Looting Bots?

Give each setup a few raids on its own and see which feels better to you 😅 They handle movement outside combat differently. Running them together can give a bot conflicting objectives.

### Why isn't a bot using an ORBIT objective?

PMCs and AI PlayerScavs use the main objectives. Regular Scavs roam and loot separately. Some bosses and factions keep their own routines even when Ghost Mode is active.

### Will Ghost Mode improve my FPS?

It can help when your CPU is busy running bots. Gains depend on the map, bot count, mod list and your hardware. Simulated Ghost fights cost less than real fights. Start with [Maximum awake bots](#ghost-mode) if crowded raids run slowly.

<a id="something-looks-wrong"></a>

### Reporting a bug

Check your versions and overlapping mods, then try the Default preset. If you can reproduce the problem, a debug ZIP helps us track down the cause.

1. In F12, turn **Quiet logging OFF** and enable **all log levels** before reproducing the issue.
2. For performance problems, also enable **Performance logging** before the raid.
3. Note the map, bot's name and approximate raid time. Click **Create debug ZIP**, then **Open debug folder**.
4. Attach the ZIP to an [ORBIT issue](https://github.com/Chazut/ORBIT/issues) with your SPT and ORBIT versions and a short description of what happened. Both versions use the same tracker. You can also ask for help on [Discord](https://discord.com/channels/875684761291599922/1509314495019745451).

Reports include available diagnostics and supported Raid Review data. Difficult navigation and unsupported native actions can still cause problems.

**F12 > ORBIT > Diagnostics storage** keeps 20 recent raids and archives older logs within a 5 GB budget, with no age limit. [Storage settings and protected comparisons](DIAGNOSTIC_STORAGE.md).

**SPT 4.1** · [Troubleshooting](https://github.com/Chazut/ORBIT/wiki/Troubleshooting) · [Performance guide](https://github.com/Chazut/ORBIT/wiki/Performance) · [Debug reports](https://github.com/Chazut/ORBIT/wiki/Debug-reports-and-Raid-Review)

**SPT 5.0** · [Troubleshooting](docs/Troubleshooting.md) · [Performance guide](docs/Performance.md) · [Debug reports](docs/Debug-reports-and-Raid-Review.md)

## Contributing

Want to help improve ORBIT? See [how to contribute](contribution-rules.md) and the [repository rules](repo-rules.md). New community PRs go to `contributors`.

ORBIT shares one codebase across both SPT versions. The [build and test guide](TESTING.md) covers both targets, test harnesses and in-raid checks. If you can, include results from both builds and a short example from a raid. See the [roadmap](ROADMAP.md) for future plans.

## About ORBIT

### AI usage

**I'm a C# developer with over 10 years of experience, and I use AI to generate ORBIT's code.** Fums also used AI for the SPT 5 port.

**In my opinion, writing code is only a small part of creating a mod on this scale.** Most of my time goes into test raids, reproducing bugs, analysing logs and Raid Review recordings, building diagnostic dashboards, tuning performance and checking for regressions.

AI lets me spend less time writing the implementation and more time on that work. I still have to question its output, test it against what actually happens in-game, and keep iterating until the result feels right. The design choices and responsibility for what I release remain mine.

**I'm proud of ORBIT's stability, reliability and quality today.** They reflect that ongoing work and the feedback of people testing it. I hope you'll judge the mod by how it plays and how it is maintained.

### Origins & lessons learned

ORBIT started as a personal fork of **Phobos**, with looting code from **Looting Bots**. It grew from there into the mod you see today.

**I made a mistake when I first shared it.** I published on the Forge without asking either author for permission first. I wrongly assumed the MIT licenses were all I needed, without checking the Forge's additional permission requirements. Looking back, I feel bad about how I handled it, and I understand why the authors were upset.

I took the mod down and contacted them. **Janky gave permission to continue using Phobos. Arch did not give permission to reuse Looting Bots' code**, so I removed that implementation and rebuilt the looting system from scratch before republishing.

Phobos remains part of ORBIT's foundation. Looting Bots was part of its beginnings, and Questing Bots inspired the quest-routing concept without any code being reused. Those contributions deserve clear credit, however much ORBIT has changed since.

**ORBIT wouldn't exist without AI, or without the work modders did long before these tools existed.** AI learns from human-created material, including publicly available code. I don't know which specific mod repositories were in its training data, but I want to acknowledge the people who built and shared the knowledge these tools draw on.

For ORBIT's new systems, I've taken care not to copy code from other mod repositories. The reused Phobos foundation and credited contributions remain openly acknowledged.

That experience changed how I share my work. I check permissions first, explain what comes from other projects and own my mistakes. The credits are part of that history.

By ORBIT 3.0, I'd rebuilt everything except Phobos's advection system. I hope you'll judge ORBIT by how it plays today.

<a id="credits"></a>

## Credits & support

- **[Fums](https://sp-mod.com/user/70223/fums)** ported ORBIT to SPT 5, tested RC1 and now maintains ORBIT with me.
- **[Phobos](https://discord.com/channels/875684761291599922/1337131427803955200) by [Janky](https://sp-mod.com/user/72916/jankytheclown)** — ORBIT's advection-field cell-routing foundation, MIT-licensed and used with explicit permission.
- **[Questing Bots](https://sp-mod.com/mod/1109/questing-bots) by [danW](https://sp-mod.com/user/27632/danw)** — inspiration for quest routing. No code reused.
- **[Looting Bots](https://sp-mod.com/mod/812/looting-bots) by [Skwizzy](https://sp-mod.com/user/28069/skwizzy) and [ArchangelWTF](https://sp-mod.com/user/52282/archangelwtf)** — ORBIT began as a Phobos + Looting Bots merge. Its loot layer has since been rewritten from scratch.
- **[SAIN](https://sp-mod.com/mod/791/sain-solarints-ai-modifications-full-ai-combat-system-replacement) by [Solarint](https://sp-mod.com/user/27463/solarint), [ArchangelWTF](https://sp-mod.com/user/52282/archangelwtf) and [DrakiaXYZ](https://sp-mod.com/user/27605/drakiaxyz)** — combat AI and the personality system ORBIT uses.
- **[BigBrain](https://sp-mod.com/mod/902/bigbrain) by [DrakiaXYZ](https://sp-mod.com/user/27605/drakiaxyz).**
- **[Andrewgdewar](https://github.com/Andrewgdewar)** — per-faction area-roaming percentages (community PR).
- **[tarkov.dev](https://tarkov.dev)** — map renders used by the zone editor.
- **The SPT team, testers, addon authors and community** — feedback, reports, ideas and patience through all those betas.

[View Janky's Phobos authorization](https://i.imgur.com/ifGx54S.png)

Enjoying ORBIT? [Buy me a coffee](https://ko-fi.com/chazut). Thank you!

[Source code](https://github.com/Chazut/ORBIT) · [MIT license](LICENSE) · [SPT 4.1 wiki](https://github.com/Chazut/ORBIT/wiki) · [SPT 5 guide](docs/README.md) · [Join the discussion](https://discord.com/channels/875684761291599922/1509314495019745451)
