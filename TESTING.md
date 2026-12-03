# Testing ORBIT and checking an SPT port

Start with ghost inventory and native pickup. Those tests describe what ORBIT expects when a bot sleeps, wakes up or loses ownership of a loot operation. They are a useful baseline when the target version of Tarkov handles looting differently.

## Run the portable tests

Use the **.NET 10 SDK** and **Python 3.10+**. Both `dotnet` and `python` must be on PATH because several projects generate C# from the ORBIT sources during the build. Use a checkout of `main` that contains this guide. The original 3.5.0 tag predates publication of the full test sources.

```sh
git clone https://github.com/Chazut/ORBIT.git
cd ORBIT
python tests/run-port-checks.py
```

The runner builds 22 console projects and executes 27 cases. It stops at the first failure and prints the project and flags to rerun. You can run the entire suite from a public clone with the SDK, Python and access to NuGet on the first restore. No SPT installation, private files or raid capture are required.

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

To rerun one case from the repository root:

```sh
dotnet run --project tests/GhostInventoryHarness -c Release
dotnet run --project tests/LootLifecycleHarness -c Release -- --full-search
dotnet run --project tests/LootDispatchHarness -c Release -- --corpse-escort
```

## Use the suite on a different SPT version

1. Run the suite in an unchanged 4.1 checkout. Record `git rev-parse HEAD` alongside the result.
2. Run the same case in the **port's checkout**. Projects link ORBIT files or use `prepare.py` to extract methods from that checkout. If a method moved, update the project link or generator to read the ported implementation. Keep the expected outcome and use it to compare both versions.
3. If an engine API changed, update the **test double** to reflect its new contract. Then exercise the same transition in a raid. A double can deliver a pickup callback on demand. Only the game can show whether that callback really fires on an inactive body.

### First in-raid checks for the 5.0 loot rewrite

| Scenario | Evidence to collect |
| --- | --- |
| A distant ghost bot searches a container, then wakes up | Record the bot and item IDs. Confirm the item leaves the container once, appears once in the bot inventory and survives the wake. Count completed transfers as well as errors. |
| A pickup is interrupted by combat or a change of hands | Verify that the interrupted operation releases its claim, the bot can use its weapon, and a late callback cannot move the same item again. |
| A bot loots a loose item and a corpse, then searches a second target | Watch the bot reach each target and check the final inventories. For a corpse killed outside the squad, also check whether the bot could see it before the assignment. |
| A squad finishes looting and extracts | Follow one member through the final interaction and departure. Verify that pending work does not keep the body asleep, strand a teammate or complete an untouched target. |
| Testing with Fika | Compare the same item IDs on the authority and a connected client after a transfer and after wake-up. Record host type, mod versions and timestamps if their inventories diverge. |

## Results on the 4.1 baseline

Tested on **3 December 2026** using ORBIT 3.5.0, test revision `729a455`, Windows, .NET SDK 10.0.400 and Python 3.12.4. We ran the same revision in two separate checkouts. One contained public files only. The other included matching SPT 4.1 integration inputs. Each project used its normal entry point and any required source generators. Rows overlap.

| Check | Public checkout alone | With integration inputs |
| --- | ---: | ---: |
| Portable runner | 27/27 cases passed | Same 27 cases |
| All .NET projects under `tests/` | 57/83 succeeded | **83/83 succeeded** |
| Python diagnostics and raid checks | 1/47 passed | **47/47 passed** |
| Windows managed handoff script | Requires installed assemblies | Passed with ORBIT and BigBrain |

The standalone Python check is `python tests/BotExclusionHarness/check_wiring.py`. The other 46 read optional integration inputs described below.

Of the 83 projects, 81 ran as tests, one is a build-only fixture (`EmbeddedFikaHarness/Fixture`), and one is a web preview (`PresetReviewUiHarness`). We also started the preview and verified the ORBIT page at `GET /orbit` (HTTP 200). The Fika extraction check used Fika 2.4.2.

All **75 additional command-line scenarios** across 13 projects passed. We also ran the sniper fallback with SAIN absent and confirmed that the raid 217 harness detects the original failure on the historical revision. Some scenarios overlap with the portable runner. The audit covers the 4.1 harnesses. A live 5.0 raid and Fika host/client replication still need in-game testing.

### What the repaired tests established

- **Death cleanup (`ClearBot`).** Older SAIN registered `SAINEnableClass.ClearBot` for player death or despawn. The installed build registers `RaidBotEligibility.Forget(IPlayer)`. ORBIT already inspects live event subscribers, but its explicit warmup list only knew the old name. It now prepares either callback when present. The harness reads the event subscription in the installed SAIN assembly and checks that warmup prepares both supported forms without executing their cleanup code (87 assertions).
- **Ghost hearing.** The Python check used to reject unrelated changes elsewhere in `DormancySystem` since an old Git revision. It now checks the hearing diagnostic block itself, dashboard output with and without events, and 28 client/server/UI settings.
- **Ghost weapon visuals.** A waking bot clears stale renderer culling so the held weapon is visible. Returning it to the prefab pool restores the captured renderer state. The original light state is preserved in both cases.
- **Doors and waypoint selection.** The marked-door regression covers both a live interaction and a stale last-player reference after the interaction ends. The loading harness compares 900 waypoint cases with the historical implementation. Cache-specific checks run when the checkout actually includes that implementation.
- **Repeatable runs.** The belt harness generates the current production loot queue during its own build. Running the raid 215 Python check no longer rewrites tracked C# sources. Route, door and sniper harnesses create their diagnostic output directories on first use.

### Inputs for the 26 additional .NET projects

| Projects | What to provide |
| --- | --- |
| `DebugArchiveHarness`, `FactionTakeoverHarness`, `GhostSpectatorHarness`, `IcebreakerNativeFloorHarness`, `LoggingSettingsHarness`, `PreparedExtractionHarness`, `RushHarness`, `StorageHarness` | Matching SPT assemblies, including Newtonsoft.Json or BepInEx as referenced by each project. |
| `DeathPreparationHarness`, `DoorRecoveryHarness` | Installed game and mod assemblies. Death preparation inspects the installed SAIN event subscription. Door recovery also compares the 4.1 reference assembly. |
| `DebugRelayHarness`, `DebugRelayLoggingHarness`, `QuestSelectionRegression` | Matching SPT server source or assemblies used by each project. |
| `FikaExfilRegression`, `FikaWireHarness`, `GhostAudioWireHarness`, `EmbeddedFikaHarness` | Fika, game assemblies, or the built ORBIT client and embedded integration DLLs, depending on the project. |
| `GhostSpectatorUiHarness`, `OtherRushUiHarness`, `PresetReviewUiHarness`, `Raid267UiHarness` | Built ORBIT server and matching SPT web/server assemblies. The running preview also uses installed web assets and the addon directory. |
| `GhostHearingHarness`, `LootPatrolHarness` | The Raid Review client source and the EFT source containing `PatrollingData.cs`, respectively. |
| `GhostSniperHarness`, `NativeGhostHarness`, `SanitarPatrolHarness` | Historical EFT/SAIN source extracts, native ghost fixtures or the two native Sanitar patrol fixtures, depending on the project. |

## What "local inputs" means

Only the integration or historical check that reads a missing input is affected. For example, to run the public loot and ghost tests you need none of the files below. To exercise a specific installed Fika version, you need its actual assembly. To parse a saved raid, you need that check's fixture.

| Input | Where the harness expects it |
| --- | --- |
| Installed game and SPT | Set `SPT_ROOT` to an SPT 4.1 installation containing `EscapeFromTarkov_Data/Managed`, `BepInEx` and `SPT_Runtime`. Some comparisons also open the 4.1 reference copy under `refs/4.1`. |
| Built mod assemblies | Set `FIKA_DLL` or `ORBIT_SERVER_DLL` for projects using those overrides. Other projects reference `Orbit.Server/bin/Release/net10.0/Orbit.Server.dll` or accept ORBIT client and integration DLLs on the command line. |
| Matching source trees | `SPT_SERVER_SOURCE` contains `SPTarkov.Server/Middleware/SptLoggerMiddleware.cs`. `EFT_SOURCE` points to the local Assembly-CSharp source directory. `RAID_REVIEW_SOURCE` points to a checkout containing `Client/`. |
| Native test fixtures | For example, the Sanitar harness expects locally prepared `DropItemAndHealReservWay.cs` and `UseSurgeKitReservWay.cs` beside its project. Historical native ghost cases also use adapted `*.Decompiled.cs` fixtures. The public repo does not distribute extracted game source. |
| ORBIT developer dashboard and recorded inputs | Most Python checks import `dashboard/parse_log.py` and `dashboard/performance_journal.py`. Put `dashboard` on `PYTHONPATH` for these checks. Some also read a specific file under `work/` or accept a harness log argument. They do not require a complete raid archive. |

Use a full Git checkout for historical comparisons. Run the default C# harness before a dashboard check that reads its output. For example, the default sniper harness writes the log used by its Python check.

Examples from the repository root in PowerShell, after setting the relevant paths:

```powershell
dotnet run --project tests/DeathPreparationHarness -c Release
$env:PYTHONPATH = (Resolve-Path dashboard).Path
python tests/GhostHearingHarness/check_integration.py
dotnet run --project tests/GhostSniperHarness -c Release
python tests/GhostSniperHarness/check_dashboard.py
dotnet run --project tests/FikaExfilRegression -c Release -f net48 -- "$env:SPT_ROOT" "<path-to-ORBIT.dll>" "$env:FIKA_DLL" 2.4.2
dotnet run --project tests/EmbeddedFikaHarness -c Release -- "<path-to-ORBIT.dll>" "<path-to-ORBIT.Fika.Integration.dll>"
.\tests\ManagedHandoffRegression\run.ps1 -SptRoot $env:SPT_ROOT
```

For `GhostSniperHarness --native-only`, build with a different assembly name. The default assembly is named `SAIN` to exercise plugin discovery. Use `dotnet run --project tests/GhostSniperHarness -c Release -p:AssemblyName=SniperHarnessWithoutSain -p:OutputPath=bin/native-only -- --native-only` to exercise fallback without it.
