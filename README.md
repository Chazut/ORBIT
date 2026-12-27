<p align="center">
  <img src="branding/orbit-5.0-logo.webp" width="130" alt="ORBIT for SPT 5" />
</p>

<h1 align="center">ORBIT for SPT 4.1 and 5.0</h1>

ORBIT gives the bots something to do. PMCs go after quests, loot, rush spawns and bosses, camp extracts, hunt airdrops and leave when they've got what they came for. Scavs roam and loot. Ghost Mode puts bots that are far away from you into a much cheaper simulation, so the raid carries on around you without eating your fps.

[Chazut](https://github.com/Chazut) and [Fums](https://github.com/MrFums) maintain both versions in this repository. Fums ported ORBIT to SPT 5 and tested the first release candidate.

[Downloads](https://github.com/Chazut/ORBIT/releases) · [Changelog](CHANGELOG.md) · [ORBIT on Discord](https://discord.com/channels/875684761291599922/1509314495019745451) · [Build and test guide](TESTING.md)

Want to help improve ORBIT? See [how to contribute](contribution-rules.md) and the [repository rules](repo-rules.md). New community PRs go to `contributors`.

## Installing

Choose the package for your SPT installation. Keep the client and server on the same build.

- **SPT 4.1** requires BigBrain, Waypoints and SAIN. See the [4.1 installation and compatibility notes](README-4.1.md).
- **SPT 5.0** uses the IL2CPP client. Install [BigBrain](https://sp-mod.com/mod/902/bigbrain) 2.0.0 and [Pathing Fixes](https://github.com/MrFums/PathingFixes-SPT5).

Extract the matching ORBIT package into your SPT folder with the game and server closed.

On SPT 5, SAIN is optional. Without it, bots fight with the game's own AI. On either version, turn off extraction in SAIN so ORBIT can handle it.

For Fika, build with a matching Fika installation so ORBIT can embed its integration. A solo build leaves it out. Use the same Fika-enabled build on all clients and the headless host. Remove any standalone Orbit.Fika.dll from an older setup. Co-op testing is still pending.

Don't run it with Questing Bots, Looting Bots, Phobos, or any other mod that limits or sleeps bots.

## Moving from 4.1 to 5.0

Your settings, presets and zones carry over. If you had a Customs, Interchange or Lighthouse map mod on 4.1, the zones you made for it are now used for the normal map, since that's the same layout. Have a quick look at your own zones in the zone editor before you play.

## Settings

For version-specific settings, see the [SPT 4.1 wiki](https://github.com/Chazut/ORBIT/wiki) or the [SPT 5 guide](docs/README.md).

Everything is in the web page at `https://127.0.0.1:6969/orbit` while the server is running, or press F12 in game and click **Open web config UI**. Most changes apply next raid. The vanilla switches on the Factions page need a game restart.

To send bots somewhere, like a quest spot you're stuck on, open the zone editor, pick the map and double-click where you want them. Force is how hard it pulls, radius is how far away it reaches.

To keep a type awake at any distance, go to **Ghost Mode > Allow Ghost Mode by bot type** and switch it off. This also keeps its squad awake. Existing presets allow all types until you change them.

If you don't want ORBIT touching a faction at all, turn on its Vanilla switch on the Factions page.

## Reporting a bug

Use the [ORBIT issue tracker](https://github.com/Chazut/ORBIT/issues) for both SPT versions. Include your SPT and ORBIT versions, the map, the bot's name and roughly when it happened. The [debug report guide](docs/Debug-reports-and-Raid-Review.md) explains how to capture a raid and attach the ZIP.

## Credits

ORBIT is made by [Chazut](https://github.com/Chazut), who also wrote about [how it came about and how AI was used to write it](README-4.1.md#about-orbit). This port was made with AI as well.

It's built on [Phobos](https://sp-mod.com/user/72916/jankytheclown) by Janky, MIT licensed and used with their [permission](https://i.imgur.com/ifGx54S.png). Quest routing was inspired by [Questing Bots](https://sp-mod.com/mod/1109/questing-bots) by danW. ORBIT started out using [Looting Bots](https://sp-mod.com/mod/812/looting-bots) by Skwizzy and ArchangelWTF, and that part has since been rewritten from scratch. The area roaming sliders are by [Andrewgdewar](https://github.com/Andrewgdewar), BigBrain is by DrakiaXYZ, SAIN is by Solarint, ArchangelWTF and DrakiaXYZ, and the maps in the editor come from [tarkov.dev](https://tarkov.dev).

If you like ORBIT, [buy Chazut a coffee](https://ko-fi.com/chazut).

MIT license.
