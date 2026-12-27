# Testing ORBIT and checking an SPT port

Start with ghost inventory and native pickup. Those tests describe what ORBIT expects when a bot sleeps, wakes up or loses ownership of a loot operation. They are a useful baseline when the target version of Tarkov handles looting differently.

## Run the portable tests

Use the **.NET 10 SDK** and **Python 3.10+**. Both `dotnet` and `python` must be on PATH because several projects generate C# from the ORBIT sources during the build.

```sh
python tests/run-port-checks.py
```

The runner builds 23 console projects and executes 28 cases per version. It runs both targets by default and stops at the first failure. Harnesses that extract methods from source receive a temporary copy with only the selected SPT branches active. The portable suite needs NuGet access on the first restore. It runs without a game installation or private raid captures.

| What changed in the port? | Start here | What to look for |
| --- | --- | --- |
| Ghost looting or body activation | `GhostInventoryHarness` | Pending inventory and hands operations prevent sleep. Losing ownership invalidates the old session. |
| Native pickup callbacks or weapon handling | `NativeLootPickupHarness`, `LootHandsHarness` | An interrupted pickup can retry. A late callback cannot complete a replacement operation. |
| Container searches or squad handoff | `LootLifecycleHarness`, `LootDispatchHarness` | Run the inventory, full-search, corpse-escort and member-door cases. An interruption must release unfinished work so the squad can resume. |
| Gear selection or item replacement | `BackpackLootHarness`, `MagazineCompatibilityHarness` | Verify what the bot keeps, what it may drop and which magazines fit. |
| Corpses, locked rooms or filing cabinets | `LootRoutingRegression`, `CorpseBeltRegression` | Check corpse visibility and ordering, unlocked-room searches, and the side from which an interaction is reachable. |
| Pathing or extraction | `WoodsInteractionRegression`, `ExtractionHarness` | Compare reachable approaches, departure conditions and recovery when the direct path fails. |
| Spawn, sleep or bot ownership | `BotExclusionHarness`, `GhostDetectionHarness`, `GhostEncounterHarness`, `GhostWeaponVisualHarness`, `SpawnContactHarness` | Check detection per observer, first activation, combat handoff, sleep and visual restoration. |
| Walls, doors or a wake near two floors | `DoorSelectionHarness`, `DoorNavMeshCleanupHarness`, `GroundPlacementHarness`, `MemberAccessHarness`, `NavigationHarness` | Check the approach before looting, the retry delay, removal of scene references and same-floor wake placement. |
| A stalled or interrupted transfer | `LootProgressHarness` | Check the inactivity watchdog against successful, failed, cancelled and superseded inventory operations. |

Run one platform or one harness from the same checkout.

```sh
python tests/run-port-checks.py --spt-version 4.1
python tests/run-port-checks.py --spt-version 5.0 --harness LootLifecycleHarness
```

## Compare targets

1. Run the same case for each target with the portable runner. Keep the expected gameplay outcome the same when the engine permits it.
2. Keep shared fixes in one place. Limit `#if SPT5` to differences such as inventory APIs, interop types, native map layouts and available factions. MSBuild selects the symbol and isolates intermediate files for each version.
3. If an engine API changed, update the **test double** to reflect its new contract. Then exercise the same transition in a raid. A double can deliver a pickup callback on demand. Only the game can show whether that callback really fires on an inactive body.

### First in-raid checks for the 5.0 loot rewrite

| Scenario | Evidence to collect |
| --- | --- |
| A distant ghost bot searches a container, then wakes up | Record the bot and item IDs. Confirm the item leaves the container once, appears once in the bot inventory and survives the wake. Count completed transfers as well as errors. |
| A pickup is interrupted by combat or a change of hands | Verify that the interrupted operation releases its claim, the bot can use its weapon, and a late callback cannot move the same item again. |
| A bot loots a loose item and a corpse, then searches a second target | Watch the bot reach each target and check the final inventories. For a corpse killed outside the squad, also check whether the bot could see it before the assignment. |
| A squad finishes looting and extracts | Follow one member through the final interaction and departure. Verify that pending work does not keep the body asleep, strand a teammate or complete an untouched target. |
| Testing with Fika | Compare the same item IDs on the authority and a connected client after a transfer and after wake-up. Record host type, mod versions and timestamps if their inventories diverge. |

## Build both versions

Use the .NET 10 SDK. Replace the sample paths with the corresponding installations, including BigBrain. For SPT 5, install Pathing Fixes and start the game once to populate BepInEx interop assemblies.

```powershell
dotnet build Orbit.sln -c Release -p:SPTVersion=4.1 -p:SPTPath='D:\Games\SPT-4.1'
dotnet build Orbit.sln -c Release -p:SPTVersion=5.0 -p:SPTPath='D:\Games\SPT5'
```

The build defaults to 4.1 and stages packages in `Build/4.1/Release/` and `Build/5.0/Release/`. It leaves both installations untouched. Building the embedded Fika bridge for 4.1 requires a matching Fika.Core.dll. Install it in the game's Fika plugin folder, build the sibling Fika-Plugin checkout, or supply `-p:FikaRef=<path-to-Fika.Core.dll>`. SPT 5 builds for solo play when no Fika reference is present.

## Check the embedded Fika bridge

After building both packages with matching Fika references, run the bridge checks against the staged client DLLs. The harness checks optional loading, startup order and the actual embedded bytes. Test live co-op separately.

```powershell
foreach ($v in '4.1', '5.0') {
    $env:SPT_ROOT = if ($v -eq '4.1') { 'D:\Games\SPT-4.1' } else { 'D:\Games\SPT5' }
    $client = "Build/$v/Release/BepInEx/plugins/ORBIT/ORBIT.dll"
    $bridge = "Orbit.Fika/bin/$v/Release/ORBIT.Fika.Integration.dll"
    dotnet run -c Release --project tests/EmbeddedFikaHarness -p:SPTVersion=$v -- $client $bridge
    if ($LASTEXITCODE) { throw "Fika checks failed on SPT $v" }
}
```

## Server settings and UI on both versions

After building the Release packages, run these checks with the corresponding server DLL and game references. The 4.1 tests exercise the separate reworked maps. The 5.0 tests use the native layouts and faction controls.

```powershell
foreach ($v in '4.1', '5.0') {
    $env:SPT_ROOT = if ($v -eq '4.1') { 'D:\Games\SPT-4.1' } else { 'D:\Games\SPT5' }
    $env:ORBIT_SERVER_DLL = (Resolve-Path "Build/$v/Release/SPT_Runtime/user/mods/ORBIT/Orbit.Server.dll").Path
    foreach ($fixture in 'GhostSpectatorUi', 'Preset', 'ZoneScope', 'LoggingSettings', 'OtherRushUi', 'Raid267Ui') {
        dotnet run -c Release --project "tests/${fixture}Harness" -p:SPTVersion=$v
        if ($LASTEXITCODE) { throw "$fixture failed on SPT $v" }
    }
}
```

## Additional SPT 5 checks

These standalone fixtures default to 5.0. Set the runtime and the server DLL before running them.

```powershell
$env:SPT_ROOT = 'D:\Games\SPT5'
$env:SPTPath = $env:SPT_ROOT
$env:ORBIT_SERVER_DLL = (Resolve-Path 'Build/5.0/Release/SPT_Runtime/user/mods/ORBIT/Orbit.Server.dll').Path
dotnet run -c Release --project tests/QuestScavAttractionRegression -- "$env:SPT_ROOT\SPT_Runtime\SPT_Data\database\templates\quests.json"
dotnet run -c Release --project tests/LootPatrolHarness
dotnet run -c Release --project tests/SanitarPatrolHarness
dotnet run -c Release --project tests/ManagedHandoffRegression/Layer
dotnet run -c Release --project tests/ManagedHandoffRegression
```

- The last two projects check BigBrain handoff and SAIN sniper decisions. The sniper checks read the installed SAIN DLL and exercise an alternate argument list in memory. DeathPreparationHarness also reads the installed SAIN DLL.
- LootPatrolHarness and SanitarPatrolHarness inspect SPT 5 interop signatures. These checks cover contracts and simulated outcomes. Confirm actual hand animations and inventory transfers during a raid.
- Set RAID_REVIEW_SOURCE to a matching Raid Review source checkout to run GhostHearingHarness. The Python dashboard checks need a separate developer dashboard. LoadingHarness and the historical scope comparison require Git history.
- Some map and navigation scenarios use recorded geometry under work/. NativeGhostHarness and GhostSniperHarness still need historical 4.1 game extracts. Keep those separate from the SPT 5 results.
- See [Fika exfil checks](tests/FikaExfilRegression/README.md) for the matching plugin and assembly requirements. DebugRelayHarness supports --runtime-local for a solo export. Exercise network replication on a real host and client before shipping a co-op build.
