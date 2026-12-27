<p align="center"><img src="../branding/orbit-5.0-logo.webp" width="130" alt="ORBIT for SPT 5"></p>

# ORBIT for SPT 5

**Objective-driven Raid Bot Intelligence Tactics** gives bots plans for their raid: travel as a squad, search useful places, loot, upgrade equipment and leave through an extract. Ghost Mode keeps distant activity running while reducing the cost of the bots' physical simulation.

This guide covers **SPT 5**. For **SPT 4.1**, see the [ORBIT wiki](https://github.com/Chazut/ORBIT/wiki). Both versions share [one repository](https://github.com/Chazut/ORBIT) and [one issue tracker](https://github.com/Chazut/ORBIT/issues).

## Start here

| I want to... | Read this |
|---|---|
| Install or update ORBIT, or come from 4.1 | [Installation and updating](Installation-and-updating.md) |
| Set up my first raid | [Quick start](Quick-start.md) |
| Understand the web UI and F12 | [Configuration guide](Configuration-guide.md) |
| Find a setting and its default | [Settings reference](Settings-reference.md) |
| Check another mod | [Compatibility](Compatibility.md) |
| Fix a problem or send a report | [Troubleshooting](Troubleshooting.md) and [Debug reports](Debug-reports-and-Raid-Review.md) |
| Make and share a preset | [Presets and addons](Presets-and-addons.md) |
| Add a room for bots to rush | [Door capture](Door-capture.md) |
| Find built-in Rush candidates | [Map and Rush catalogue](Map-and-rush-catalogue.md) |
| Understand the implementation | [Technical architecture](Technical-architecture.md) and the deep dive on each feature page |
| Learn about the developer, AI usage and ORBIT's origins | [About ORBIT](About-ORBIT.md) |

## Feature guide

| System | What it does |
|---|---|
| [Bot control and factions](Bot-control-and-factions.md) | Decide which bots ORBIT directs and which keep their original behaviour. |
| [Personalities](Personalities.md) | Use SAIN personalities, when SAIN is installed, to vary goals, looting, travel and extraction. |
| [Objectives](Objectives.md) | Choose quest visits, kill hotspots, loot areas and special objectives. |
| [Squads and travel](Squads-and-travel.md) | Split nearby tasks, cover a looter, rally to danger and choose travel styles. |
| [Looting](Looting.md) | Search containers, collect loose loot and loot bodies with value and capacity rules. |
| [Equipment upgrades](Equipment-upgrades.md) | Compare and equip useful weapons, armour and carrying equipment. |
| [Extraction](Extraction.md) | Leave for loot, time, completed goals or a wounded emergency. |
| [Rush objectives](Rush-objectives.md) | Rush spawn sectors, boss sites, rooms or custom destinations. |
| [Sniper objectives](Sniper-objectives.md) | Send a suitable scoped PMC to a firing post while squadmates cover. |
| [Ambush and camping](Ambush-and-camping.md) | Hold kill hotspots or camp an extract after other goals. |
| [Airdrops](Airdrops.md) | Approach a falling crate, cover it, loot it and resume the raid. |
| [Multi-step operations](Multi-step-operations.md) | Use power, switches, doors and readers to reach special loot or exits. |
| [Ghost Mode](Ghost-mode.md) | Sleep distant bodies, keep supported activity running and wake safely. |
| [Native Ghost behaviour](Native-ghost-behaviour.md) | Keep bots ORBIT does not control moving while asleep. |
| [Ghost combat and vision](Ghost-combat-and-vision.md) | Resolve distant encounters with visibility, equipment, wounds and casualties. |
| [Ghost hearing](Ghost-hearing.md) | Let eligible groups investigate real and simulated gunfire. |
| [Zones and map settings](Zones-and-map-settings.md) | Tune attraction, repulsion, floors, bot filters and map overrides. |
| [Doors and navigation](Doors-and-navigation.md) | Route through doors and padlocks, and recover from failed or interrupted movement. |
| [Fika](Fika.md) | Synchronize supported Ghost audio, door and switch operations across clients. |
| [Performance](Performance.md) | Understand CPU savings and measure frame-time problems. |

## What ORBIT does not do

ORBIT does not spawn bots, choose their initial loadouts, change spawn waves or complete the human player's quests. SAIN or the native AI still handles awake aiming, shooting and ordinary combat decisions. ORBIT's simulated Ghost fights are a separate system. The sniper feature has a limited post-retention integration, explained on its page.

There is no promise of a fixed FPS gain or universal compatibility with every mod. The [compatibility page](Compatibility.md) separates direct integrations, ordinary coexistence and overlapping systems.

## What is different from the 4.1 version

- SAIN is optional. BigBrain 2.0.0 and Pathing Fixes are required.
- Black Division and RUAF are supported as [base-game factions](Bot-control-and-factions.md).
- Bots can shoot off [padlocks](Doors-and-navigation.md).
- PMC squads can power and use the [Labs exits](Extraction.md), and sometimes [turn the lights off](Multi-step-operations.md).
- [Freecam](Fika.md) wakes the bots around it on the PC hosting the raid.
- There is one entry per map. 4.1 settings, presets and zones [carry over](Installation-and-updating.md#coming-from-spt-41).
- ORBIT stays off on Icebreaker, Terminal and the tutorial.

The full list is in the [changelog](../CHANGELOG.md).

## Project links

- [ORBIT downloads for SPT 4.1 and 5.0](https://github.com/Chazut/ORBIT/releases)
- [Report a bug](https://github.com/Chazut/ORBIT/issues) · [How to collect a debug ZIP](Debug-reports-and-Raid-Review.md)
- [ORBIT on Discord](https://discord.com/channels/875684761291599922/1509314495019745451)
- [Contribute to ORBIT](../contribution-rules.md)
- [Pathing Fixes](https://github.com/MrFums/PathingFixes-SPT5)
- [About ORBIT, project history and credits](About-ORBIT.md)
- [License](../LICENSE)

## Terms used here

**Awake** means the physical bot is active. **Ghost** means ORBIT has put its body to sleep. **Native** or **Vanilla** means the game's own AI chooses its behaviour. That is separate from sleeping: a native bot can still be in Ghost.

**Main objective** is a squad's larger goal. **Point of interest (POI)** is a smaller destination such as a container or a patrol point. **PlayerScav** in settings means an AI bot marked as a simulated player scav, not the human playing a scav raid.

## Source references

These are the files behind this page.

- [Orbit/Plugin.cs](../Orbit/Plugin.cs)
- [Orbit.Server/ModMetadata.cs](../Orbit.Server/ModMetadata.cs)
- [Orbit/Core/OrbitManager.cs](../Orbit/Core/OrbitManager.cs)

---

[Guide home](README.md) | [Settings](Settings-reference.md) | [Troubleshooting](Troubleshooting.md) | [Report a problem](Debug-reports-and-Raid-Review.md) | [About ORBIT](About-ORBIT.md)
