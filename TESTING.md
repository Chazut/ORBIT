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

The audit used Windows, .NET SDK 10.0.400 and ORBIT test revision `df0b866`. Each project was tried at its default entry point, with its source generator where applicable. A second checkout supplied local integration inputs. The project rows below overlap with the portable suite.

| What ran | Public checkout alone | With local integration inputs |
| --- | ---: | ---: |
| Portable suite | 27/27 cases passed | Local inputs unnecessary |
| All .NET projects under `tests/` | 47/83 succeeded | 63/83 succeeded |
| Python diagnostic and raid checks, excluding generators and the portable runner | 1/47 passed | 46/47 passed |
| Windows managed handoff script | Needs game and mod assemblies | Passed with BigBrain and ORBIT |

The 83 projects include one build-only fixture (`EmbeddedFikaHarness/Fixture`) and one web preview (`PresetReviewUiHarness`). For the preview, the local run also started the server and checked that `GET /orbit` returned HTTP 200 with the ORBIT page. The Fika extraction case ran against 2.4.2. A 5.0 raid and a multiplayer session remain separate validation steps.

All 33 additional command-line scenarios selected across eight projects passed with their required inputs. These include the raid 165 floor and wake regression, the airdrop approach around an obstruction, and native sniper detection with SAIN absent. Some of these scenarios are also in the portable runner.

The previously failing ghost weapon assertion expected a renderer hidden before sleep to stay hidden after wake. ORBIT deliberately clears `forceRenderingOff` on wake so a stale culling flag cannot leave a held weapon invisible. On return to the prefab pool it restores the captured renderer state. Both paths preserve the original light state. `GhostWeaponVisualHarness` now checks all three outcomes against the production implementation.

### Projects that pass when their local inputs are supplied

| Checks | Inputs used in the audit |
| --- | --- |
| `DebugArchiveHarness`, `LoggingSettingsHarness`, `StorageHarness` | Matching SPT assemblies, including Newtonsoft.Json or BepInEx as referenced by the project. |
| `DebugRelayLoggingHarness`, `QuestSelectionRegression` | Matching server sources or assemblies respectively. |
| `FikaExfilRegression`, `FikaWireHarness`, `GhostAudioWireHarness`, `EmbeddedFikaHarness` | Fika, the game assemblies, or the built ORBIT and integration DLLs, depending on the project. |
| `GhostSpectatorUiHarness`, `OtherRushUiHarness`, `PresetReviewUiHarness`, `Raid267UiHarness` | Built ORBIT server, SPT server and web assemblies. The running preview also needs the installed web assets and addon directory. |
| `DoorRecoveryHarness`, `GhostSniperHarness`, `SanitarPatrolHarness` | Game assembly reference and installed assembly for door recovery; historical EFT/SAIN source extracts for the sniper tests; two local native patrol fixtures for Sanitar. |

### Remaining failures on 4.1

These are reproducible before the 5.0 port. Recording the failing stage helps distinguish a broken fixture from a change in game behavior.

| Project(s) | First observed blocker with local inputs |
| --- | --- |
| `AmbushHarness`, `VerticalOperationHarness` | Route and quest-pool doubles need the current vector API or constructor. |
| `BeltHarness`, `FactionTakeoverHarness`, `IcebreakerNativeFloorHarness` | Missing Comfort types, bot brain members or the current waypoint-config constructor. |
| `DebugRelayHarness`, `GhostAudioHarness` | Missing diagnostic dependency or duplicate `Random` alias. |
| `GhostHearingHarness`, `GhostSpectatorHarness`, `NativeGhostHarness` | Missing configuration, loot-hands or quest types in the harness builds. |
| `LootPatrolHarness`, `MovementRecoveryHarness` | Missing `HasLiveOwner` or the expected movement recovery type. |
| `PreparedExtractionHarness`, `Raid217Harness`, `Raid231Harness` | Missing operation interaction or main-objective definitions. |
| `RushHarness`, `StutterHarness`, `ZoneScopeHarness` | Missing unlocked-door, door-refusal or server-config definitions. |
| `LoadingHarness` | Its Python generator fails to locate the expected source fragment. |
| `DeathPreparationHarness` | Builds and runs, then fails the installed SAIN callback assertion for `SAIN.SAINEnableClass.ClearBot`. Check the SAIN build when reproducing. |

The remaining Python failure is `tests/GhostHearingHarness/check_integration.py`. With its dependencies present, its comparison to Git revision `1126368` still reports changes outside hearing logs. This is a separate check from the C# build failure above.

## What "local inputs" means

Only the integration or historical check that reads a missing input is affected. For example, to run the public loot and ghost tests you need none of the files below. To exercise a specific installed Fika version, you need its actual assembly. To parse a saved raid, you need that check's fixture.

| Input | Where the harness expects it |
| --- | --- |
| Installed game and SPT | Set `SPT_ROOT` to an SPT 4.1 installation containing `EscapeFromTarkov_Data/Managed`, `BepInEx` and `SPT_Runtime`. Some comparisons also open the 4.1 reference copy under `refs/4.1`. |
| Built mod assemblies | Set `FIKA_DLL` or `ORBIT_SERVER_DLL` for projects using those overrides. Other projects reference `Orbit.Server/bin/Release/net10.0/Orbit.Server.dll` or accept ORBIT client and integration DLLs on the command line. |
| Matching source trees | `SPT_SERVER_SOURCE` contains `SPTarkov.Server/Middleware/SptLoggerMiddleware.cs`. `EFT_SOURCE` points to the local Assembly-CSharp source directory. `RAID_REVIEW_SOURCE` points to a checkout containing `Client/`. |
| Native test fixtures | For example, the Sanitar harness expects locally prepared `DropItemAndHealReservWay.cs` and `UseSurgeKitReservWay.cs` beside its project. Historical native ghost cases also use adapted `*.Decompiled.cs` fixtures. The public repo does not distribute extracted game source. |
| ORBIT developer dashboard and recorded inputs | Most Python checks import `dashboard/parse_log.py` and `dashboard/performance_journal.py`. Put `dashboard` on `PYTHONPATH` for these checks. Some also read a specific file under `work/` or accept a harness log argument. They do not require a complete raid archive. |

Examples from the repository root in PowerShell, after setting the relevant paths:

```powershell
dotnet run --project tests/FikaExfilRegression -c Release -f net48 -- "$env:SPT_ROOT" "<path-to-ORBIT.dll>" "$env:FIKA_DLL" 2.4.2
dotnet run --project tests/EmbeddedFikaHarness -c Release -- "<path-to-ORBIT.dll>" "<path-to-ORBIT.Fika.Integration.dll>"
.\tests\ManagedHandoffRegression\run.ps1 -SptRoot $env:SPT_ROOT
```

For `GhostSniperHarness --native-only`, build with a different assembly name. The default assembly is named `SAIN` to exercise plugin discovery. Use `dotnet run --project tests/GhostSniperHarness -c Release -p:AssemblyName=SniperHarnessWithoutSain -p:OutputPath=bin/native-only -- --native-only` to exercise fallback without it.
