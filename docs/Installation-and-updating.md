# Installation and updating

## Requirements

For **SPT 4.1**, install BigBrain, Waypoints and SAIN. See the [4.1 guide](../README-4.1.md) for details.

For **SPT 5.0.x**, install both of these mods.

- [BigBrain](https://sp-mod.com/mod/902/bigbrain) 2.0.0, the official release
- [Pathing Fixes](https://github.com/MrFums/PathingFixes-SPT5)

[SAIN](https://sp-mod.com/mod/791/sain-solarints-ai-modifications-full-ai-combat-system-replacement) is **optional** on 5.0. Without it, bots fight with the game's own AI and every PMC squad uses the Average personality.

BigBrain and Pathing Fixes are hard client dependencies. ORBIT also needs its own **server mod** for the web UI, saved presets and matching client configuration. Waypoints is only required on SPT 4.1. Fika, Satellite, ABPS, APBS and DoorDash are optional.

## Install

1. Close the game and stop your SPT server normally.
2. Install the dependencies for your SPT version.
3. Download the ZIP for your SPT version from [ORBIT releases](https://github.com/Chazut/ORBIT/releases).
4. Extract the complete package into the **game root**, where `EscapeFromTarkov.exe` is located. Merge its folders with the existing ones.
5. Start the SPT server, then the launcher and game.
6. In F12, open **ORBIT > Open web config UI**. The usual local address is `https://127.0.0.1:6969/orbit`; use your actual server address if it differs.
7. Follow [Quick start](Quick-start.md) before your first test.

The normal 5.0 layout contains:

```text
<game root>/
  BepInEx/plugins/ORBIT/ORBIT.dll
  SPT_Runtime/user/mods/ORBIT/Orbit.Server.dll
```

Do not extract a folder such as `ORBIT-1.0.0` into the game and leave the real `BepInEx` folder one level too deep. Do not install two copies of `ORBIT.dll` in different plugin folders.

For a remote server, put the server part on that machine and the client part on each relevant game installation. [Fika](Fika.md) explains the additional multiplayer setup.

## SAIN setup, if you use it

Turn **SAIN Extract Behavior OFF** so it does not compete with ORBIT's extraction. In the SAIN web UI this is under **Global Settings > General > Extract**. Save the selected SAIN preset.

SAIN chooses personalities; ORBIT reads them. You can keep your preferred SAIN combat difficulty and personality distribution. A preset that assigns only a few personality types will naturally produce less variety in ORBIT. Changing ORBIT's personality values does not change SAIN's aiming or reaction times.

## Coming from SPT 4.1

Your ORBIT settings, presets and zones carry over. Before you start the 5.0 server, copy `config.json`, `presets`, `zones` and `addon` from the old server `ORBIT` folder into the new one. A preset ZIP exported on 4.1 works too.

- **Customs, Interchange and Lighthouse map mods.** Those layouts are now the normal maps. If you had separate settings for one of those map variants, they become your settings for that map. When you edited both, the variant's version wins.
- **Preset library backup.** The old library is copied to `presets/library.json.before-map-merge.bak` before it is converted.
- **PMC spawn sectors.** Built-in Rush sectors that no longer match a 5.0 spawn are replaced. Points you moved, disabled, deleted or added yourself are left alone.
- **Your own zones stay exactly where you put them.** Look at them once in the [Zone editor](Zones-and-map-settings.md), mainly on those three maps.

## Update without losing presets

1. Export any presets you want to share or keep separately from the web UI.
2. Close the game and server.
3. Back up the existing ORBIT plugin folder, the **whole** server `ORBIT` folder and `BepInEx/config/com.chazut.orbit.cfg` if present.
4. Replace the client and server binaries **together** using the new package's folder structure. Keep your configuration, presets, zones and addon folders.
5. Start the server and check the active preset. Start the game and check the startup log for the expected release version.

The preset library is `SPT_Runtime/user/mods/ORBIT/presets/library.json`. The server also writes `config.json` and `zones/` mirrors. Backing up only `config.json` is not a full preset backup. See [Presets and addons](Presets-and-addons.md).

Existing saved values are retained; an update does not silently turn every old preset into the new defaults. Newly missing fields are filled from the current schema. Use a fresh Default-derived preset when comparing default behaviour.

## Remove or roll back

With game and server closed, remove the ORBIT client plugin and server mod folders, or restore their matching backup versions. Keep the backup outside active plugin/mod directories. Dependencies may be needed by your other mods, so do not remove them automatically.

For a rollback, restore the matching preset/config backup too. A newer preset schema is not guaranteed to load in an older build. No profile reset is required by this installation procedure.

## Technical deep dive

The BepInEx entry declares two hard dependencies, BigBrain and Pathing Fixes, and treats SAIN and Fika as optional. It registers the client patches and BigBrain layer. `OrbitServerMetadata` declares the SPT range `~5.0.0-0` and the `/orbit` web entry. The client fetches server configuration at startup and again at raid start. Vanilla opt-outs are registered during client startup, which is why those changes need a game restart.

Fallback defaults allow the client to remain defensive after a failed request. They are not a substitute for installing the server mod: a client using fallback settings may run without using the preset you intended.

## Source references

These are the files behind this page.

- [Orbit/Plugin.cs](../Orbit/Plugin.cs)
- [Orbit.Server/ModMetadata.cs](../Orbit.Server/ModMetadata.cs)
- [Orbit.Server/Presets/PresetService.cs](../Orbit.Server/Presets/PresetService.cs)

---

[Guide home](README.md) | [Settings](Settings-reference.md) | [Troubleshooting](Troubleshooting.md) | [Report a problem](Debug-reports-and-Raid-Review.md) | [About ORBIT](About-ORBIT.md)
