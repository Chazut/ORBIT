# Debug reports and replays

ORBIT can create a ZIP containing its diagnostics and available context for the current or retained raid. You do not need any other mod for a report.

## Create a report

1. In **F12 -> ORBIT**, set **Quiet logging OFF** and tick **all Log levels** before reproducing a behaviour bug.
2. For frame-time problems, also turn **Performance logging ON** before the raid. It works even with Quiet ON for a performance-only test.
3. Reproduce the problem and note the bot name, map and approximate raid time.
4. Press **Create debug ZIP** in F12. Wait for the status to finish, then use **Open debug folder**.
5. Attach the ZIP to an [ORBIT issue](https://github.com/Chazut/ORBIT/issues). Use the same tracker for SPT 4.1 and 5.0. Include what happened and which versions of SPT, ORBIT and any related mods you used.

Reports are written under `BepInEx/ORBIT/debug`. Performance journals and captures live under `BepInEx/ORBIT/diagnostics`. Export promptly: the local retained-raid mechanism is not an unlimited history browser.

ORBIT keeps the diagnostics of the **20** most recent raids within **5 GB** by default, and compresses older ones. Change this under **Diagnostics storage** in F12.

## What is collected

The exporter gathers available ORBIT configuration/context, client logs, diagnostics and the selected raid's records. A report manifest describes which sections were collected, missing, cached or failed. The exact contents depend on what was recorded and which integrations are installed.

Server startup and spawn errors may need the SPT server log as well. Do not assume a client ZIP contains every log from a separate machine. Logs and replays can contain player/bot names and local paths; check them before posting a report publicly.

## Watching a raid with Satellite

[Satellite](https://sp-mod.com/mod/3373/satellite) shows a live map of the raid in your browser and keeps a history of past raids. It is the easiest way to see where squads went. ORBIT works without it.

## Raid Review integration

This support comes from the 4.1 version and is still in the code. It has **not been tested on 5.0**, and is only used if a compatible Raid Review (RR) build is installed.

ORBIT uses RR's read-only HTTP API rather than opening its SQLite database from the game. It matches the raid using available identity, profile, map and time information. It refuses to silently choose an ambiguous unrelated raid.

Depending on the installed RR version, the report can include positions, loot, objectives, switches, airdrops, Ghost wake/hearing/fight records and other available data. **The portable `raid-export.zip` is requested only when RR exposes that export feature.** It is not a new mandatory dependency and older clients are not assumed to support it.

A finished raid may have a cached snapshot. An in-progress snapshot is provisional and can be refreshed. Slow or unavailable endpoints are recorded as partial results so useful local evidence is still available.

### Reading a replay correctly

An ORBIT main objective, an immediate behaviour and an awake/Ghost flag describe different layers. A bot can travel for a larger goal, interrupt it to fight, then resume. Native bots do not gain ORBIT main goals merely because Ghost Mode moves them. Conversely, a missing display label can be a display problem rather than a missing runtime action. Check versions and logs before deciding which.

## Co-op and host evidence

The joining player's report can ask the server relay for the matching bot owner's report. Local evidence remains separate from the host section. This relay is separate from the Fika audio and door synchronization.

The relay uses bounded chunks of **128 KiB**, paced to about **1 MiB/s per direction**, with a **256 MiB** compressed transfer limit. Server cache retention is bounded by **24 hours**, **32 raids** and **1 GiB**. A cache entry still needs to match the raid identity. Older sessions without shared identity can remain local-only.

If the host is unavailable and no matching cached report exists, the exporter reports the missing section. The UI can cancel a host transfer while keeping the local ZIP. It does not promise retrieval of any arbitrarily old raid.

## Technical deep dive

ZIP creation, file reads and RR HTTP downloads run through background export work rather than blocking a Unity frame with a full archive operation. Downloads have header, inactivity and total deadlines, size limits and cancellation. Returned archive/raid identities are checked before inclusion.

ORBIT's public telemetry supplies read-only snapshots and bounded event queues for consumers such as RR. Queue drains consume their entries, so addon authors must coordinate consumers instead of assuming unlimited replay. The API is described in [Technical architecture](Technical-architecture.md).

Logging is also bounded. Verbose Info/Debug messages are queued for background writing, while warnings and errors remain immediate. Sustained overload can drop verbose messages and reports that fact. Turning on every level helps reproduce a behaviour issue, but cannot guarantee every message survives unlimited logging pressure.

## Source references

These are the files behind this page.

- [Orbit/Helpers/DebugExport.cs](../Orbit/Helpers/DebugExport.cs)
- [Orbit/Helpers/DebugArchive.cs](../Orbit/Helpers/DebugArchive.cs)
- [Orbit/Helpers/RaidReviewDebug.cs](../Orbit/Helpers/RaidReviewDebug.cs)
- [Orbit/Helpers/DebugRelayTransfer.cs](../Orbit/Helpers/DebugRelayTransfer.cs)
- [Orbit.Server/Debugging/DebugRelayStore.cs](../Orbit.Server/Debugging/DebugRelayStore.cs)
- [Shared/DebugRelayProtocol.cs](../Shared/DebugRelayProtocol.cs)
- [Orbit/Api/OrbitTelemetry.cs](../Orbit/Api/OrbitTelemetry.cs)

---

[Guide home](README.md) | [Settings](Settings-reference.md) | [Troubleshooting](Troubleshooting.md) | [Report a problem](Debug-reports-and-Raid-Review.md) | [About ORBIT](About-ORBIT.md)
