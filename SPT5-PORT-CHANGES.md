# ORBIT on SPT 5.0: changes beyond the port

> These notes document Fums' original SPT 5 port. Since ORBIT 4.0.0 RC2, both versions share [one repository](https://github.com/Chazut/ORBIT). See the [SPT 5 guide](docs/README.md) for current instructions and the [ORBIT issue tracker](https://github.com/Chazut/ORBIT/issues) for support.

The SPT 5.0 port (IL2CPP, BepInEx 6, game 1.3.5) keeps ORBIT's behaviour. These are the changes that go beyond
making it build and run. Each one is marked `SPT 5.0 port` in the source.

## Shootable padlocks (game 1.3)

Since 1.3, some keyless doors and loot crates are shut with a padlock that a player shoots off. Customs has the
most. Vanilla bot code has no handling for them.

ExpandedNavmesh owns the rules (`ExpandedNavmesh.PadlockApi`), so they hold for every bot brain (vanilla, SAIN,
COMET, ORBIT):
- A padlocked doorway stays open in the navmesh. Before, it was carved shut like any locked door, so a popped padlock
  left a doorway nobody could path through (Customs Old Gas to the train).
- A bot that reaches the door from the padlock side unlocks it. This stands in for shooting the lock. The padlock
  drops, and a shot sounds.
- The far side never opens. A bot that reaches it there is refused, and the doorway is carved shut for 90 seconds so
  it routes round instead of running on the spot.

ORBIT's part (`Orbit/Helpers/PadlockBridge.cs`, found by name, so ORBIT runs the same without ExpandedNavmesh):
- **No force-unlock of padlocked doors.** `MultiStepAccess.CanForceUnlock`, the live unlock in `MovementSystem` and
  `GhostUnlockDoor` skip padlocked doors. Unlocking one directly would open it from either side.
- **Padlocked crates are lootable.** `LootContainerAction` and `OrbitLootHandler` used to skip every locked container.
  A padlocked crate is now opened when the bot gets to it, the same way as the Shoreline cottage safe:
  unlock, then open. The log line is `PADLOCK LOOT`.

## Old Gas rail gate links use the map's agent type

`OldGasRailGate` adds runtime navmesh links. A link made for agent type 0 is valid but never joins the Customs
navmesh, whose agent type is 1479372276. `Orbit/Helpers/NavAgent.cs` takes the agent type from ExpandedNavmesh
(`PadlockApi.NavAgentType`) when it is installed, else from the map's largest `NavMeshData`, cached per raid. With
ExpandedNavmesh's patched mesh the emptied stock mesh is just as large and reports type 0, so the largest-mesh guess
alone could pick wrong.

Padlocked gate (2026-12-08). `OldGasRailGate.Approach` returned `Detour` for any gate neither open nor operable,
which includes a padlocked one. The route through Pathing Fixes' one-way padlock link was refused on every repath,
so PMCs spawning behind the gate stood still until the idle-island rescue teleported them over the fence (Customs
raid: three PMCs at (290, 2, -167), no padlock event all raid). A padlocked, locked gate is now `Walk`: the bot walks
up, Pathing Fixes pops the padlock and opens the gate. Proven in the next raid: `Saryn reached it from the padlock
side, unlocking` / `padlock removed, shot sound from Saryn's gun`. Saryn then stood in the open gateway, because the
shot gate fell back to ORBIT's own link logic. While Pathing Fixes has its link through the doorway
(`PadlockBridge.HasThroughLink`, `PadlockApi.ThroughLink` by reflection, two-way once open), an open gate is `Walk` too.

Hinge-side jam (2026-12-08). The gateway is 1 m wide and the open leaf (130 degrees) sits on the hinge side. The
navmesh route's corner through it, (284.25, 3.74, -171.81), is 0.25 m off the middle toward the hinge. Two bots that
walked the open gate jammed on the leaf and frame (`Outside_Door_Metal_20_R_210-100_COLLIDER` /
`_BALLISTIC_metalthin`, 0.1-0.4 m) for about 10 s; one was hopped 2 m back by the idle rescue and got through on its
second try. Within 3 m of the open gate `Approach` now returns `Steer` with the route re-laid through the middle
(`TrySteer`: 0.8 m out on each side along the gate normal, a 0.30 m capsule clear across, then the rest of the route).
`MovementSystem.HoldAtRailGate` follows it (`RAIL GATE STEER:` log). A route already through the middle is left alone.
A bot already jammed in the gateway backs out to the near point first. Not proven yet: in the next raid every steer
was refused `middle blocked` (a 0.25 m capsule along the middle hits something), so bots still jammed and got through
late, one after a 2 m rescue hop through the gateway. A refusal now logs the collider it hit
(`RAIL GATE STEER refused: ... hit= root= leaf= point= bounds=`), throttled to one line per 5 s, for the next raid.

## PMCs treated as bot scavs (2026-12-08)

PMC bots report `Side` Savage on 5.0 (porting guide). Every 4.1 check of the form `Side == Savage &&
!WillBeAPlayerScav()` counted PMCs as bot scavs:
- the loot gate (`OrbitLootHandler.IsBotScav`, `LootContainerAction.IsBotScavProfile`): PMCs rolled
  `scav_loot_chance_pct` per item instead of using the value bar, so they left good loot at random (Customs: a 35,850
  Tech manual left in a jacket; a PMC took 0 of 5 items from a supply box);
- the five gear swappers (weapon, armour, rig, backpack, headset): PMCs only equipped into empty slots, never upgraded;
- the exfil spawn-entry filter (`WaypointSystem.MatchesBotSpawnEntry`): PMCs could pick any exfil;
- Ghost encounter hostility fallback (`DormancySystem` `IsSavage`): sleeping PMC and scav squads counted as friendly.

`BotTypeUtils.IsScavSide` (Side Savage and role not pmcUSEC/pmcBEAR) and `IsBotScav` (also not a player scav) now
decide. PMC bodies: a body with a dogtag counts as a PMC (the body's Side is Savage too), so PMC melee stays on the body.
Before/after on Customs: raid 12, 304 items seen, 115 taken (38%), 168 lost to the dice. Raid 13, PMCs: 107 seen, 62
taken, 0 dice.

## Smaller loot fixes from the same raids (2026-12-08)

- **Locked slots.** A soft armour insert sits in a locked slot and never comes out. The drain tried it, the move failed
  and it counted as "no room" (an Aramid insert with 34 cells free). `CollectImmediateChildren` skips locked slots.
- **Next crate while the inventory settles.** A sweep starts the next container a few frames after the last one
  closed. The busy inventory aborted the stop as `inventory-pending` and the retry cost several seconds (13 of 81 stops
  in one raid). `WaitInventoryAvailableAsync` waits up to 1.5 s first.

## Other port fixes

- Container and loose loot are indexed after the loot spawn. On 5.0 the built-in gather ran before any loot existed,
  so bots had no loot waypoints.
- Containers with no `ItemOwner` are skipped. SPT 5.0 fills containers by group, and only filled ones get an owner,
  so looting the others failed every time. Airdrops are kept. Inactive (culled) containers are not opened.
- Raid-end `CleanUp` no longer throws after a bot extracts: despawned players are dropped from the game's player
  dictionaries (`Patches/DespawnedPlayerCleanupPatch.cs`, same as SAIN's).
- Handbook prices: items with no handbook node (the equipment root, pockets) are priced 0 from the server cache
  instead of asking the game, which logged an error per id.
- `PatrollingData.Unpause` threw on bots with no patrol point. `LootPatrolResumePatch` restores the patrol status
  in C#; the wake recipe calls `Unpause` only when there is a patrol point.
- `GameField.Find` looks members up without HarmonyX's warning per miss (ORBIT probes for members 1.3.5 removed).

## Official BigBrain 2.0.0 (2026-12-21)

- Builds and runs against DrakiaXYZ's official BigBrain 2.0.0 for SPT 5.0, and still against the old 1.5.0 port.
  BigBrain 2.0 no longer replaces `AICoreAgent.Update` or `AICoreStrategy.Update`; it only patches
  `StandartBotBrain.Activate` and listens to `OnLayerChangedTo` for layer start/stop.
- `DormantBrainThrottleDirectPatch` (new): the ghost/dormant brain throttle now prefixes `AICoreAgent<BotLogicDecision>.Update`
  itself when BigBrain has no `BotAgentUpdatePatch`. The old `DormantBrainThrottlePatch` (on BigBrain's prefix) is used
  only with the 1.5.0 port.
- `ManagedLayerSelectionDirectPatch` (new): with BigBrain 2.0 there is no BigBrain prefix to transpile, so for the bots
  ORBIT manages it prefixes `AICoreStrategy.Update` with the same priority walk plus ORBIT's layer filter; other bots
  run the game's code.
- A brain exception thrown inside a BigBrain custom logic now happens inside native code, so the finalizer may not see
  it and a ghost may not fall back to awake on that error (unproven).
- Rebuilt ORBIT, SAIN and COMET reference BigBrain 2.0.0.0 and need it installed.
- Raids 2026-12-21 (test headless + viewer): Factory, RaidCheck 12/12 PASS; Customs, PASS (up to 8 bots dormant, 38 sleeps, 34 wakes, no brain failures), so the direct ghost throttle works.
- 2026-12-23: the public BigBrain 2.0.0 zip is a newer build than the one tested on 12-21, same version number. Decompiled diff: the only
  code change is a load check that the game is build 48982. No ORBIT change needed. Not raid-tested here yet; no SAIN + BigBrain 2.0 is also untested.
- `dist/ORBIT-1.0.0.zip` (12-18) was built against the 1.5.0 port and lacks the two direct patches: rebuild it before any release.

## Hooks moved, and known degradations on 1.3.5

- Moved to live targets: `OrbitTickPatch` is ticked from `OrbitRunner.Update` (`AICoreController.Update` is
  inlined); `ManualFixedUpdateSkipPatch` → `BotMover.MovePlayer`; `SniperContactRangePatch` → a prefix on
  `EnemyPartVision.CalculatePartVisibility`; `GhostSpawnActivationPatch` → `BotOwner.Activate()` postfix;
  `AirdropReleasedPatch` → `ProcessFlyToAirdrop`; door collision reset runs on a timer after
  `IgnoreInteractionCollision(false)`.
- `Helpers/NativeShare.cs` skips any patch target whose native body is shared with other methods, and unpatches
  any that slips through (`NativeShare.Audit`).
- Not working on 1.3.5:
  - native ghost looting: 1.3.5 rewrote the game's looting, so bots that loot stay awake;
  - `NativeGhostReachDistancePatch` (`SetReachDist` is inlined);
  - death and extraction diagnostics (diagnostics only).
- Fika bridge: see "Fika 3.0.0 (2026-12-05)" below.

## Navmesh snap-back on stairs (2026-12-06)

- Game 1.3.5 changed `BotMover.SetPlayerToNavMesh`: it now also teleports the bot (`BotMover.Teleport` →
  `Player.Teleport`) when the link result is `extraConnect`. On 4.1 only `superFail` teleported. ORBIT steers its own
  bots (`ManualFixedUpdateSkipPatch`), so a bot slightly off the navmesh on stairs or a ramp was pulled back about 2 m
  and walked the same stretch again (50 jumps in one 8 min Factory raid, RaidTest snap probe).
- `Patches/NavMeshLinkTeleportPatch.cs`: for bots ORBIT is steering, the teleport inside `SetPlayerToNavMesh` is held
  back and done only on `superFail`, as on 4.1. Bots in a mover handoff (`OrbitMoverHandoff*`) and every other
  teleport are unchanged. Same fix as SAIN's (`FixPatches.cs`).
- Proven: next Factory raid 18 jumps, none from `extraConnect`. What's left: ORBIT idle bots standing about 0.6 m
  above the navmesh get set onto it by `SetPlayerToNavMesh=complete` and pop back up the next frame (vertical only;
  same call as 4.1).

## Empty guns after a fight (2026-12-06)

- ORBIT's `IdleAction` replaces the game's patrol logic, and nothing else calls `BotReload` while ORBIT owns the bot. A
  bot that left a fight with a low or empty gun kept it (seen: a PMC idled 7 minutes with an empty magazine in the gun
  and a full 20-round magazine in its rig). `Brain/PatrolReload.cs`, called from `IdleAction` every 10 s: a bot with
  free hands and no enemy reloads with the game's own `BotReload` when its gun is at or below 70% loaded, as SAIN does
  at peace. Only a fuller magazine is swapped in. Proven: Factory RaidTest raid, a PMC under ORBIT idle went from 21 to
  31 rounds through `BotReload.ReloadMagazine`.
- The game's `BotWeaponSelector.ManualUpdate` puts a bot back on its main gun once it has no enemy (or none seen for
  30 s), even when that gun is empty and nothing in the bot's gear fits it. A PMC that finished a fight on its second
  gun (18 rounds) was switched back to its empty AK each time ORBIT took over, three times in one raid, and met the next
  enemy with the empty gun. Raid 9 also had bots with two empty guns switching between them every 2 s. Same game code
  as 4.1. `Patches/EmptyMainWeaponPatch.cs` holds that switch only while the main gun has no rounds and no spare
  magazine with rounds (outside a gun) or loose rounds of its caliber are carried. Every other case runs the game's
  code. Only bots ORBIT is steering (`BotRoster.IsOrbitActive`, as the stairs patch); the first version touched every
  bot, which ORBIT should not do to other brains. Limits: it covers only `ManualUpdate`'s switch, not the game's
  `CanReloadPreCheck` switch to main (`CHANGE_TO_MAIN_WHEN_SUPPORT_NO_AMMO`); it skips the whole `ManualUpdate` call
  while it holds (4.1's body does nothing else of note; the 1.3.5 body can't be read). Logs `EMPTY MAIN GUN` once per
  bot at Warning (ORBIT's quiet log mode hides Info). Not yet seen holding in a raid: the case did not come up in the
  test raids after it was added. The first version (commit 467121e) did nothing: it read the guns with
  `ContainedItem as Weapon`, which is null in game because the slot types the item as `Item`. It now uses
  `TryCast<Weapon>()` (and `TryCast<Magazine>()` / `TryCast<Ammo>()` for the gear scan). COMET and SAIN now refuse a
  switch back to a main gun that holds fewer rounds (with spares) than the gun in hand, which covers this case too.
- Found with RaidTest's magazine probe: what looked like magazines swapping in the gun with no reload was the bot
  switching guns.

## Loot-session unfreeze at raid end (2026-12-06)

- When the raid ends, the game cancels running loot sessions while it tears the bots down, and the native
  `BotOwner.SetPose` in `OrbitLootHandler.UnfreezeBotAfterLootSession` threw a NullReferenceException (caught, logged
  as a warning). Seen twice (Interchange, Factory), both in the frames between the raid stopping and raid end.
  The unfreeze now returns at once when `AbstractGame.Status` is `Stopping` or `Stopped` (same check as
  `DespawnedPlayerCleanupPatch`). Not yet seen in a raid after the fix (the case comes up in about 1 raid in 7).

## Stuck rescue ignored the bot's own failed edges (2026-12-06)

Seen on Customs: a PMC heading for `ex_customs_scav_rail_port` waded through swamp into a ditch pocket at
(-50, -16, 84). The NavMesh's only way out crossed an edge at (-52.7, -15.6, 81.4) the body could not walk
through. ORBIT marked that edge abandoned (6 failed routes, then "no detour exists, route refused"), but the bot
stood there about 85 s, until the raid ended. Stock 1.3.5 has no navmesh in that ditch; the ExpandedNavmesh rebake
adds it.

- Cause: the idle rescue and the local escape accept a landing when the NavMesh path from it to the objective
  (or to a reference) is complete. Every landing inside the pocket passed, because the NavMesh joins the pocket to
  the map through the abandoned edge. So the rescue had nowhere better to go.
- Fix (`MovementSystem.IsPathCompleteForAgent`): a landing counts as connected only when its path does not cross
  one of this bot's avoided places (`AvoidPoints`: abandoned edges and refused ledges, 180 s each). Used by
  `RescueTeleportToConnectedPoint` and the local escape search (`TryNearbyEscape`).
- ORBIT's own logging was quiet (`effective=[Warning, Error]`) in that raid, so Info lines such as
  "idle-island rescue: teleported" were not written. Raid self-tests that check stuck bots need quiet logging off.

## Ledge gate tripped on door thresholds (2026-12-07)

Customs, Abandoned Plant: `LEDGE GATE: no step reason=unsafe-drop probe=(101.94, 1.29, -62.82)` with the bot at
(101.63, 1.29, -63.14), the same height. The gate's single ray fell through a narrow seam between floor colliders at
a doorway and hit something more than 0.45 m lower. The doorway became an avoided place, every route out of the
room crossed it, and the PMC stood there re-planning its airdrop leg every 3 s ("route crosses abandoned edge ...
no detour exists") for over a minute. That spot was the third-worst stuck spot on Customs in earlier reports
(34 re-plans).

- Fix (`BotGroundPlacement.IsLedgeAt`): before calling a step a ledge, a 0.2 m sphere is cast down from the same
  origin. If it finds floor within the 0.45 m step, the seam is one the body's capsule walks over, and the step is
  allowed. A real ledge has no floor under the sphere either.

## Airdrop leg refused forever (2026-12-08)

Same raid: the PMC's airdrop leg to (122.12, 0.40, -59.14) was handed out again every ~3 s for over a minute
(`AIRDROP ROUTE ... stage=leg`, never `stage=retry`).

- Cause: an airdrop leg is a Synthetic waypoint, so when the movement refused its route,
  `GotoObjectiveAction` called `WaypointSystem.DeferRefusedLoot`, which clears the objective. `AirdropApproach`
  then read "assignment changed", the airdrop was paused, and on resume a new `AirdropApproach` was built with
  its failure count back at 0. It found the same leg and the loop began again.
- Fix (`DeferRefusedLoot`): it leaves an order the squad's `AirdropApproach` owns alone. The objective fails as a
  leg, `AirdropApproach.Retry` counts it and remembers the spot, and after three failures the airdrop is
  abandoned (`stage=failed`, added to the squad's visited airdrops).
- Not yet seen in a raid: it needs an airdrop leg whose route crosses an avoided place.

## KIBA outer door never unlocked (2026-12-08)

Interchange: squads on the KIBA operation stopped at the outer grill door (`Shopping_Mall_DesignStuff_00050`,
(-9.89, 28.24, -33.77)) and the operation ended with `no advancing route`. Two checks refused every standing spot;
the `heightGap=1.15m` in the route line was not the cause.

- Standing point (`OperationStep.Evaluate`, `MultiStepCatalog.cs`): the nearest floor a bot can reach is 2.25 m
  from the door's native interaction position on both sides, and the old limit was 2 m, so all 17 complete local
  routes were refused. The limit is now 2.5 m (`AccessStandingRadius`). The reach check after it still applies:
  within 4 m of the door surface, the correct side, a clear line.
- Line of sight (`OperationSwitchReach.CheckSegment`): the grill's bars (`Inside_Door_Metal_08_R_210-110`, HighPoly
  layer) are not under the door's `Door` component, so the ray to the door surface hit the door's own bars and read
  `obstructed`. For a plain `Door`, a blocker whose bounds overlap the door surface's bounds (grown 0.5 m each way,
  plain float maths) now counts as the door's own geometry (`reason=door-own-geometry`). Keycard readers are
  unchanged. A real obstruction now logs `obstructed hitGap=<m>`.
- No navmesh change.
- Raid-proven (Interchange, forced KIBA preset, 2026-12-08): squad 3 passed the outer door (`door-own-geometry`,
  unlocked then opened) and the inner door (`target-collider`). The squad was dormant (ghost interactions).
- Awake raid (same day, AI limiter off): squad 0 unlocked and opened both doors with `ghost=False`.
- Open: no bot loots inside KIBA. The store has no navmesh: the 2026-12-03 NavReach sweep puts the KIBA items 5.9 m
  from the nearest navmesh, and in both raids the bots stood outside the doorway (x ≈ -9). `UNLOCK LOOT` logged
  `entry unavailable` then `finished=0 inaccessible=8`, and `Loot area` ends with nothing to take.
  Decision (2026-12-08): no off-mesh walk. KIBA loot comes from a navmesh mod that covers the store; ORBIT needs no
  change for that, since it routes on whatever navmesh is loaded (README, "Navmesh mods").

## Awake operators walk up before an interaction (2026-12-08)

An awake operator could start an unlock from up to about 4 m away (KIBA: 2.76 m while walking past the door), which
a watching player sees as a door unlocking by itself. Interactions run the door's own unlock and open routines; the
bot does not teleport and has no hand animation.

- `OperationPlan.TryNearbyInteraction`: for an awake operator (not `IsDormant`), "passing within reach" waits until
  the bot is within 1.5 m flat (`AwakeReach`) of the interaction surface. At "local reach" a farther bot first plans
  one route (`_closerTried`) with `OperationStep.MaxFlatReach = 1.5` (`CanStand` rejects farther standing points as
  `awake-reach`). The limit is set before each route search from the current operator, and cleared on a new step, so
  a ghost or replacement operator never inherits it. Every fallback (no route, failed arrival, arrival at the planned stop) still interacts from where
  the bot stands, so a bot that cannot get closer still finishes. Ghosts are unchanged.
- Awake raid: lever 2.14 m (about 1.2 m flat; it is 1.8 m up), inner door 1.66 m (about 1.3 m flat). The outer
  door went through the `arrival failed` fallback at 2.41 m (about 2.2 m flat): the bot stopped 1 m short of the
  planned spot at the doorway.

## Fika 3.0.0 (2026-12-05)

The Fika bridge (`Orbit.Fika`) is built again for Fika 3.0.0 (the IL2CPP build) and embedded in `ORBIT.dll`, as in
4.1. It is built only when `BepInEx/plugins/Fika/Fika.Core.dll` is in the SPT folder from `spt-path.txt`; without
Fika, `ORBIT.dll` has no bridge and logs that it is missing only when Fika is loaded.

- `Orbit.Fika.csproj`: net10.0 against Fika.Core 3.0.0 and the interop; the 4.1 project is `Orbit.Fika.csproj.41`.
- `WorldInteractiveObject.ForceLocalInteraction` is gone in 1.3.5. The 4.1 bridge skipped local-only doors and
  switches; now every door and switch is synced.
- `GameWorld.GetAlivePlayerBridgeByProfileID` is gone: the bridge finds the player, then its bridge by raid id.
- `Singleton<IFikaGame>` (managed T) is replaced by `FikaGlobals.FikaGame` for the raid clock.
- Door state apply sets `_interaction.Break`/`ResultState` through the interop properties (4.1 used reflection on
  a field, which finds nothing on IL2CPP and turned door sync off).
- `as`/`is` on game types (`Door`, `Switch`, `LootableContainer`, `Weapon`, `ObservedPlayer`, `FikaBot`) use
  `TryCast`.
- Fika 3.0.0 reads exit countdown times as Single (2.4 read Int32). The bridge's repair pass now re-applies the same
  value; the wire layout is unchanged.
- The bridge version (`ReleaseVersion` 1.3.0) and the packet protocol are unchanged.

## Multi-step operations: 1.3.5 scene names (2026-12-04)

Three operations dropped out on 1.3.5 with "required scene object missing". `MultiStepCatalog.cs` now:
- Finds exits by their 1.3.5 names as well as the old ones: Saferoom `ex_interchange_pmc_saferoom` (was
  `Saferoom Exfil`); ZB-013 `ex_customs_pmc_zb1013` (was `EXFIL_ZB013`). All Customs exits are `ex_customs_pmc_*`
  on 1.3.5; Reserve kept its `EXFIL_*` names.
- KIBA: the inner door is `door_Shopping_Mall_DesignMain_00000` (a `DoorSwitch`, a `Door` that fires a linked
  switch when opened; was `Shopping_Mall_DesignStuff_00049`). KIBA has its own alarm on 1.3.5 (`..._00057`
  `Node_Alarm_Kiba`) and console (`..._00059` `Node_Alarm_Kiba_Console`); the optional alarm step uses that console.
  The old IDs stay as fallbacks.
- When an operation still can't be built, the warning names the missing IDs and lists every interactive object
  within 40 m (`MULTISTEP: object near ...`), so a later game update's renames can be found from one raid.
- Proven in game (2026-12-04): a Customs bot chose ZB-013, pulled the warehouse power and set off for the Factory
  door; an Interchange bot chose Saferoom extraction; a KIBA bot turned the mall power on and reached the outer door.

## An Updates page (2026-12-05)

- Version 4.0.0 (was 3.5.0): the SPT 5.0 port is a full rewrite, so a major bump. `Plugin.cs` `OrbitVersion`/`ReleaseVersion`, `Orbit.Server` `ModMetadata` and csproj.
- New web UI page `/orbit/updates` (`Web/Pages/Updates.razor`, nav link "Updates"), with the notes in
  `Web/UpdateNotes.cs`. They ship in the DLL, so they show offline. Add an entry there for each new version.
- 2026-12-09 (user's request): the 4.0.0 notes list only what changed for players since 3.5.0, not things the port
  broke and then fixed, and say "Ported to SPT 5.0 by Fums". Chazut's releases 1.0.0-3.5.0 are added below it,
  shortened from his GitHub release notes and CHANGELOG.md, with their release dates.

## Zones on 1.3.5 (2026-12-08)

Checked against the SPT 5.0 location database (the 4.1 database matched ORBIT's tables exactly, so every difference
below is a game change).

- Built-in zones resolve their position from the live map each raid (`BotZone.CenterOfSpawnPoints`), so moved
  zones follow on their own. No shipped zone preset names a removed zone.
- `BuiltinZonePositions.cs` (the web editor's list and map markers) regenerated from the 5.0 `base.json` files. It
  was missing the new zones (Interchange `ZoneBearCamp`/`ZoneTagilla`, three Labs zones, two Ground Zero zones,
  Shoreline's two gate towers, Lighthouse `Zone_OldHouse`), still listed four removed Lighthouse zones
  (`Zone_RoofBeach`, `Zone_RoofContainers`, `Zone_RoofRocks`, `Zone_SniperPeak`), and drew moved zones up to 239 m
  off (Shoreline `ZoneForestTruck`). The editor could not edit the new zones at all.
- Interchange: game 1.3.5 ships the 1.0 layout, which ORBIT only knew as the `Interchange@rework` variant (for 4.1
  rework mods). The stock `Interchange` key now uses that data: zone file (adds `ZoneBearCamp` and two camp zones),
  client fallback zones, and grid bounds (-433,-442 to 598,426). Lighthouse's plain and rework files were already
  identical.

## Loot pricing and armour class (4.1 bugs, 2026-12-08)

- **Items priced with their contents.** `ItemPriceLookup.GetPricePerSlot` priced the template alone, so a 120-round
  5.45 BT ammo box counted 500 roubles a cell and 30-round boxes 1,000: bots skipped them as junk. It now prices the
  whole stack and everything inside or attached (`GetContentsPrice`: rounds in a box, every round of a loose stack,
  mods on a loose weapon), as the backpack planner's `CargoValue` already did.
- **Armour class came from the wrong item (since game 0.14).** The class and durability sit on the plates and soft
  inserts in an armour's slots; the carrier or helmet shell reports class 0 (1.3.5 data: 6B23, Zhuk-6a, Altyn all
  `armorClass=0, MaxDurability=0`). `ArmorScorer` read the shell, so every armour scored about the same and swaps came
  down to price. `ArmorScorer.EffectiveClass` takes the best class among the item and its slot children (plates,
  inserts, helmet parts; not cargo in rig pockets), and the durability ratio of the weakest best-class part. Scoring
  weights are unchanged. `RigScorer` uses it for armoured rigs.

Player-style looting (fill-scaled value bar, room clear, loot reach, inventory tetris, magazine unpacking, looted rigs
as containers, condition rules, `LOOT SUMMARY`) is kept on the `spt5-loot` branch, off this port: the upstream author
wants ORBIT's looting pace unchanged.

## Item casts on interop wrappers (2026-12-08)

The porting guide records that C# `is` / `as` on game items can miss in game on 1.3.5 (`slot.ContainedItem as
Weapon` gave null for real guns). ORBIT still had 106 such casts on items, grids, slots, item addresses and
inventory operation results, including the gates of the backpack planner, magazine reserve, weapon swapper
current-gun reads, corpse gear routing (`is Armor` / `Headwear` / `Vest` / `Backpack` / `Headphones`) and the armour
plate walk. Every one now uses `TryCast<T>()`, which gives the same answer wherever `is` works, so
no working site changes. Two `switch` type patterns (`RaidLootPlacement.GoesIntoSecureSlot`,
`MagazineReserve.Describe`) became `TryCast` chains. Unity components (`LootItem`, `Corpse`, `Door`) and hands
controllers were left alone: raids prove those casts work. Harness doubles get a plain `as` shim
(`tests/PortDoubles/TryCastShim.cs`). Expect code that never ran on 5.0 to run now: weapon swaps that read the
current gun, magazine reserve and corpse gear routing.

## Bots stuck on doors (2026-12-08)

`STUCK PROBE` (one Info line per stall: next corners, what a body-sized capsule hits toward the next corner, doors
within 4 m) showed every stall of one Customs raid was a door leaf. Two causes, two fixes in
`MovementSystem.StuckProbe.cs`, tried in order before the old repath (`MoveRetry`):

1. **Shut door in the way** (`TryOpenBlockingDoor`). The bot pressed against a shut leaf (Abandoned Plant
   `door_custom_Abandoned_Plant_00005`) until the stuck rescue moved it 6 m. It now opens the door, as for an
   objective door. Log: `STUCK DOOR OPEN`.
2. **Open leaf across the walkway** (`TryLeafDetour`). Padlocked doorways that were rebaked (Customs
   `Tamozhnya_00004`, Dorms `Obshezhitie_00010`) swing open across the path; the bot walked into its own opened leaf
   and the rescue's 2-8 m move led it back. When the blocker is within 0.8 m (a 0.3 m body cast, then a 0.45 m one
   for a leaf the path passes half a metre from) and an open door is within 2 m, the bot walks round it: corners
   and edge midpoints of the blocker's bounds, pushed out 0.45 m, on the navmesh, with a body-sized capsule clear to
   the point and on to the next corner; the shortest goes in front of the remaining path. Blockers over 3 m across
   (walls) are left to the router. Log: `LEAF DETOUR`.

3. **Ladder in the path** (`TryAvoidClimb`, tried first). A path whose next corner is 1.5 m+ above and under 1 m
   across is a ladder or link a bot cannot climb (Customs Abandoned Plant power-station ladder: the bot stood at
   its foot until the idle-island rescue moved it). The foot becomes an avoided place, as the ledge gate does, and
   the route is asked again; if the climb was the only way, the walk fails and the objective picks another
   destination. Log: `CLIMB AVOIDED`.

4. **Solid blocker that is not a door** (`TryAvoidBlocker`, tried last). The navmesh can run through a fence
   (Customs `Fence_concrete_01_COLLIDER`): a plain repath gave the same path into it. When a body cast hits a
   near-vertical surface (chest-high ray, normal within 0.3 of flat) within 0.4 m, with no door within 2 m and the
   spot on the navmesh, the spot becomes an avoided place and the route is asked again; a repeat fails the walk.
   Stairs, ramps and doorways are never marked. Log: `BLOCKER AVOIDED`.

Every stuck rescue (idle island, spawn island, hard stuck, a ghost's invalid paths) now logs a `STUCK PROBE` with
`source=` first, so a stuck spot can always be explained from the log.

Raycasts only, once per stall. No navmesh change.

## Rubber-banding at doors: jump log (2026-12-08)

Testers saw awake bots pulled back a step or two at doors and walk the same stretch again. The 1.3.5 navmesh
link teleport (`NavMeshLinkScopePatch`, see "Navmesh snap-back on stairs") is already held back for ORBIT bots,
and BSG's soft and hard rescue teleports go through `BotMover.Teleport` / `CastFromPos`, which ORBIT bots do not
tick (`ManualFixedUpdateSkipPatch`). To find what else moves them, `MovementSystem.JumpWatch.cs` logs any awake
ORBIT bot that moves further in one tick than it can walk (0.6 m, or 8 m/s times the tick, flat distance):
`BOT JUMP` with from/to, height change, the nearest door within 3 m and its state, movement status and the stuck,
escape and door-recovery flags. At most one line a second per bot and 200 a raid. One subtraction per awake bot
per tick otherwise. Diagnostic only: it changes no behaviour.

## Bots looting "with their minds" after waking (2026-12-08)

A loot session that starts while the bot is a ghost runs data-only: no kneel, no pauses, items move at once. When
the bot woke mid-session, the session kept running that way in front of the player. `LootContainerAction.Tick`
now stops such a session when the bot is awake and starts the same target again as an awake session 0.5 s later
(kneel, look, normal pace). The cancelled session cannot touch the new one (`OwnsSession`). Log: `LOOT WAKE`.
Each session start also logs `LOOT MODE` (animated or data-only), so raid logs show which kind ran.

Also applies to 4.1: the same code path is in 3.5.0.

## Old Gas gate: the doorway stays shut after the gate opens (finding, 2026-12-08)

Customs raid 18 (`BOT JUMP` and `RAIL GATE STEER refused` lines): with `door_custom_AZS_old_00003` Open at 130, the
middle of the gateway is blocked by `Outside_Door_Metal_20_R_210-100_COLLIDER` and `..._BALLISTIC_metalthin` (root
`SBG_Custom_DesignStuff`), bounds 0.2 x 2.1 x 1.0 m centred on the threshold: the shape and place of the shut leaf.
They are not under the `Door`. The only gap left is at the hinge, which is the hinge jam. Both bot "jumps" at the gate
were ORBIT's own local-escape rescue (2 m back, then 6 m through to the far side). `OldGasRailGate.Probe.cs` logs every
collider in the doorway once a raid, the first time the gate is open (`RAIL GATE PROBE`), to find out what that
collider is before anything is changed.

Probe result (server headless raid, 2026-12-08): the two blockers are direct children of the gate's parent object
`Outside_Door_Metal_20_R_210-100`, siblings of the leaf `..._door` that carries the `Door`. The leaf's own colliders
swing with it (open: centre (285.93, -171.40)); the two siblings stay where the shut leaf was (285.41, -172.05). It is a
second, static copy of the shut leaf in the 1.3.5 prefab, so the open gate stays shut in its middle.

Fix (`OldGasRailGate.StaticLeaf.cs`): once a second, with the rest of the gate, the static copy is turned off while the
gate is open and back on when it shuts. Only direct children of the leaf's parent named `*_COLLIDER` / `*_BALLISTIC*`,
not triggers, centred within 0.5 m of the threshold, 1.5–2.6 m high and at most 1.4 m wide are touched. Logged once per
change: `RAIL GATE: static shut-leaf colliders off (gate open) count=2`. It is also checked when a bot comes up to the gate, since the gate can open between two once-a-second updates (raid 2: one steer refused 42 frames before the switch). Proven in the server headless Customs raid of 2026-12-09: the colliders went off, then a bot steered through the middle (`RAIL GATE STEER ... through the middle`), the first success in any raid. Runs where ORBIT runs (the raid host), so a
Fika client player still meets the static copy on their own machine.

## ZB-013: the operator stands at the exit and never extracts (2026-12-09)

Server test headless Customs raid (raid 4): a PMC ran the ZB-013 operation. It turned the warehouse power on, unlocked
the factory door, and the exit went `UncompleteRequirements -> RegularMode`. It then walked to the exit and stood
there for about 6 minutes (`extract watchdog: deferred ... keeping approach and exit requirements`, 49
`MULTISTEP FALLBACK ... operator route failed`) until it was killed.

Cause: on 1.3.5 there is no NavMesh inside the ZB-013 trigger (`EXFIL NAV: ex_customs_pmc_zb1013 no interior NavMesh
point`), so its waypoint is the nearest reachable point outside the trigger. Multi-step (conditional) exits, unlike
ordinary ones, need `ExfilArrival.IsInside` before the foot extract and before the watchdog's forced despawn, and the
bot could never be inside.

Fix: `ExfilArrival.IsInside` also counts standing within 1.5 m of the approach point, only for a conditional exit
(`MultiStepAccess.IsConditional`) whose waypoint has no interior point. The usual foot extract then runs (the exit's own
8 s). Power, door and exit-status checks are unchanged.

## Rush to an unreachable site cycles legs until the travel timeout (2026-12-09)

Server test headless Customs raid (raid 3): two PMC squads on a Boss rush to `ZoneGasStation 1` (target
420.47, 1.15, 22.55) never got there. Every route from the south side was partial (`samples=21 partial=21`).
ORBIT walked a partial leg, arrived 35-54 m from the target, searched again (`attempt=1/3`, `2/3`), took another
partial leg, and so on. The squads milled round x 400-446, z -10 to -31 for about 10 minutes, until
`skipped: travel timeout`, with an idle-island rescue every few legs. A third squad started the same rush later.

Cause (4.1 code too): `RushPlan` resets `_retries` to 0 whenever the actor arrives at a partial leg, even
when that leg got no closer to the target. So the `unreachable` skip after 3 failed searches could never be
reached while the third search kept finding some leg.

Fix: arriving at a plain partial leg (not a door leg, not a recorded route) resets the retries only when the
bot ends at least 2 m closer to the target than its best so far for that target. After 3 such legs in a row
the site is skipped as `unreachable`, which moves the rush on to its next site. Log: `RUSH LEG STALL: ... best=
current= legs=`. Why the gas station point is unreachable on 1.3.5 is not known (navmesh or point placement).

## Bot boxed in by its own avoided place gets no rescue (2026-12-10)

Server test headless Streets sweep raid (`sweep-tarkovstreets-20261210-1757.log`): scav Никита Затвор ran into
`Sniper_defence_tarps_02_BALLISTIC_fabric` at (82.71, 3.15, 389.44). The NavMesh runs under the tarp but the bot
can't walk through it. Soft-stuck, the vault failed, `BLOCKER AVOIDED` made the tarp an avoided place, and from then
on every route started 0.6 m from it: `route crosses abandoned edge ... no detour exists, route refused` x18 and
loot routes rejected, from frame 58083 to the raid end at 64524 (about 3 min). No rescue fired.

Causes:
- Each refusal sets movement Failed, which fails the objective at once. The idle-island rescue only arms while a
  walk is in progress (objective Moving) or the squad's dispatch fails, so it never armed.
- Had it armed, `OriginReachesFarWaypoint` (the raid 36 "not stranded" guard) would have skipped it: it used plain
  `IsPathComplete`, and the NavMesh under the tarp reaches far waypoints.

Fix (`MovementSystem.Avoid.cs`, `MovementSystem.GhostDoorCarve.cs`):
- A searched refusal (no detour) with the bot within 2 m (horizontal) of the avoided place arms the same paced,
  supported-landing idle rescue a failed route arms (`TravelProgress`). Log: `AVOID PINNED: ... idle rescue armed`.
- `OriginReachesFarWaypoint` uses `IsPathCompleteForAgent`: a far route through the bot's own avoided places is not
  a way out (the rule the rescue landings have used since 2026-12-06).
Bots with no active avoided place are unaffected. ExtractionHarness `AvoidPinnedTests` (+5 checks). Not raid-proven.

## Weapon promoted after a ghost loot leaves the bot without hands (2026-12-08)

Server headless Customs raid: nidhoeggr took Bot12's primary off its corpse while asleep (ghost loot). ORBIT parked it in
primary2 (`ghost parked`). After waking, the next awake loot session promoted it (`promoting ... (parked there while
asleep)`). The game's draw then threw in `ObjectsFactory.CreateItem` (from `FirearmController.CreateController`), Fika's
`BotFirearmControllerHandler.SendPacket` threw with it, and ORBIT's swap timed out (`tx TIMEOUT after 3000ms,
fast-forwarding hands controller`). The bot was left with no working hands controller. At the next door it stuck in
`DoorInteraction`: `DoorInteractState.ManualAnimatorMoveUpdate` threw a NullReferenceException in
`MovementContext.SetInteractInHands` every frame for the last 2.5 minutes of the raid (5,836 errors). First time this
path ran in any log (0 in all earlier local raids).

The promotion came 0.5 s after the wake: the "loot wake" fix above restarts the loot at once, and
`WeaponSwapper.PromotePendingAsync` swapped the gun in hands with no check that the wake had settled. The wake's own
hands recovery (`GhostHandsRecovery`) waits for the body transition, a ready weapon selector and no running inventory
operation, and had not run yet (`GhostHandsResync` still set). The exact native cause in `CreateItem` is not proven.

Fixes:
- `PromotePendingAsync` now promotes only once the wake has settled: wake redraw confirmed (`GhostHandsResync` clear),
  a hands controller present, body not busy (`GhostBodyTransition.Busy`), weapon selector ready and not changing, no
  inventory operation running. Otherwise the note stays and a later awake loot session promotes it.
- `LootHandsRecovery` also redraws when the bot has no hands controller at all (it only handled knife and empty hands),
  and doesn't wait for the selector's ready flags in that case, since they can't clear without a controller.
- A swap that times out now logs the hands controller and item left after the fast-forward, to confirm the state
  if it happens again.

**Not fixed (raid 13, 2026-12-09).** The settle gate did not stop it. FriedEngineer was awake for 1.5 s, the gate
passed (hands ready, no inventory operation), and the promotion still failed the same way: Fika `SendPacket` NRE,
`CreateItem` NRE, swap timeout, `hands=none`. The bot then failed every loot retry with `inventory-pending`. The
timeout logging worked; `LootHandsRecovery` did not redraw. The cause is not timing. Investigation continues below.

**Cause and fix (2026-12-09, raids 14-15 with ORBIT dormancy off as a control).** The bot being asleep had nothing to
do with it. Two awake bots failed the same way: nektoNick (body active, gun model on its back loaded, firearm in
hands) and a scav, Юра Непатриот, who was left holding a knife. The failing step is the atomic slot 1 / slot 2
`ItemManipulator.Swap` when one of the two guns is in hands. On a Fika host the game's hide-and-draw for that swap
fails (`BotFirearmControllerHandler.SendPacket` and `ObjectsFactory.CreateItem` NREs) and the transaction never
completes. No awake promotion succeeded in any 5.0 log.

- `WeaponSwapper.ClearHandsForSwapAsync` (called from `SwapInPlaceAsync`): when one of the two guns is in hands, the
  bot first draws another of its guns (pistol first) through the normal weapon change and waits until it is in hands,
  ready, and the inventory is idle. Only then does the swap run, so it never moves the gun in hands.
  `FinalizeWeaponSwapAsync` then draws the main weapon as before. If there is no other gun, or the draw is refused or
  unconfirmed in 5 s, the swap is skipped. The candidate stays as the secondary, which every caller already
  handles. Log lines: `... drawn so the swap does not move the gun in hands`, `swap skipped, ...`.
- The promotion of a gun parked while asleep now always calls Finalize, so a pistol drawn for a refused swap is put
  away again.
- `LootHandsRecovery`: after the failed swap, the stuck inventory event blocked the redraw on every tick for the rest
  of the raid. If the hands hold no firearm, it now waits at most 5 s for a pending inventory event, then redraws
  (`LOOT HANDS: ... redrawing anyway`). It also logs why it is waiting, and each redraw request at Info.
- Harnesses: WeaponHandsHarness 18/18 (7 new checks for the hands clearing), LootHandsHarness 46/46 (4 new checks for
  the bounded wait; they caught the first version restarting the 5 s on every tick).
- Raid 18 (forced with the RaidTest swap probe, `RaidTest.swaptest.txt`): two awake bots without a pistol got a corpse
  gun in slot 2 and the swap was skipped; both kept their gun in hands, ready, no pending inventory event at +10 s.
- Raids 19 and 21 (probe, bots with a pistol): the pistol was drawn and the slot exchange went through cleanly (no
  pending event, bot ready). But drawing the exchanged gun afterwards hung for good: `RemoveFromHandsEventArgs` of the
  pistol stuck at `Begin`, inventory blocked, bot left with the pistol. Big Pipe's new main gun was its own spawn
  secondary, so this is about the exchange, not corpse guns. **So on 5.0 the bot's own slot 1 / slot 2 guns are never
  exchanged** (`SwapInPlaceAsync`, log `slot 1 / slot 2 exchange skipped`): a better corpse gun stays the secondary.
  Swaps with a corpse item (holster, primary 2) still run, with the hands cleared first if needed. Raid 22 tests
  whether a gun moved into slot 2 can be drawn at all (SAIN draws the secondary when the main is empty).
- Diagnostic: `WeaponSwap(...): promotion state ...` (template, slot view, model, body, hands) before every
  promotion. Item names are empty on the headless.

**Hung draw after an inventory operation: cause still unknown (2026-12-09, raids 22-25).** The probe drew a gun moved
into slot 2 from a corpse the normal way (`TryChangeToSlot`, no swap). With ORBIT's `WeaponPrefab.Parent` /
`ReturnToPool` Harmony patches installed (raid 22), the draw hung like the exchange did: the current gun's
`RemoveFromHandsEventArgs` stuck at `Begin`, inventory blocked. Built without those two patches (raid 23), both
corpse-gun draws finished. But raid 25, also without the patches, hung on a draw of the bot's own unmoved pistol right
after a corpse gun was moved into slot 2. So the patches are not proven to be the cause. They stay, and the change
that removed them was reverted. Every hang so far came right after an inventory operation on that bot; about half
of the forced draws hang.

- Kept: `ClearHandsForSwapAsync` (raid 24: swapping with the gun in hands fails without the patches too, the bot is
  left holding its knife and never recovers) and the slot 1 / slot 2 exchange skip.
- `LootHandsRecovery`: the early exits (asleep, another layer owns the bot, bot replaced, not active, body inactive)
  now log their reason once (`recovery waiting: ...`), so a bot whose recovery never runs shows in the log.
- Raids 26-27 (probe logs every weapon selector call on the probe bot, with its ORBIT/SAIN caller): no second hands
  change was in flight in any hang; the only call between the inventory going idle and the hang was the draw itself.
  `Player.FastForwardCurrentOperations()` on a hung bot completes the stuck change (the gun arrives in hands), but
  the bot's next change hangs the same way. Corpse-gun draws with the patches on: 3 finished, 3 hung; with them off:
  2 finished, 0 hung. So the patches don't explain it. Three of the four hung bots were scavs woken once, shortly
  before (unproven pattern). **Open.** Natural cases may exist (raid 12 Extrenz, raid 13 FriedEngineer:
  `inventory-pending` repeats after a corpse-gun equip).

**Hung draw: cause found, a sleeping body (2026-12-09, raid 38).** The probe now logs each animator and whether the
body is active. In raid 38 the one hung draw was on a bot whose body ORBIT had put to sleep (`active=False`): its
arms animator never plays the "put away", so `RemoveFromHandsEventArgs` stays at `Begin`. The two draws on awake
bodies finished. Raids 19-27 checked again against the squad sleep log: all 5 hung bots with a known squad had their
squad put to sleep just before the draw; all 6 bots with an awake squad finished. A fast-forward completes one step but
the next one hangs again because the body is still asleep, which is what raids 26-27 saw.

- `WeaponSwapper.BodyAsleep`: the swap's hands-clearing draw and the finalize redraw are not started on a body that is
  asleep (`GameObject` inactive). The bot is marked for the wake redraw (`GhostHandsResync`) instead. Log:
  `WeaponSwap(...): ... draw not started, the body is asleep; redrawn on wake`.
- `GhostHandsRecovery.FinishStuckChange`: with the body awake, a hands change whose same event stays at the same step
  for 6 s (a live draw takes about 1 s) is pushed through with `FastForwardCurrentOperations`. It runs at most 3 times
  per episode. Never during a heal, reload, throw or body transition. Logs: `WAKE HANDS: ... pushed through`, then
  `WAKE HANDS: ... weapon change finished`.
- **The slot 1 / slot 2 exchange runs again, as on 4.1** (the user asked for 4.1 behaviour). The skip is removed.
- Harnesses: WeaponHandsHarness 20/20 (2 new: no draw on an asleep body, wake redraw asked), LootHandsHarness 46/46,
  ExtractionHarness 1936, MemberAccessHarness 178.
- Raid 39 (probe, swap mode, Customs): no bot qualified for the probe; no hangs, no ORBIT errors.
- Raid 40 (probe, swap mode, Customs 25 min): 6 forced corpse-gun swaps, no hang. Two awake bots: the slot 1 / slot 2
  exchange went through and the new main gun ended in hands, ready, inventory free (as on 4.1). Three bots asleep:
  `swap draw not started, the body is asleep`, nothing hung, inventory free. One bot exchanged awake and fell asleep
  before the finalize draw: `main weapon return draw not started`, left holding its pistol, ready, inventory free; its
  draw on waking wasn't visible in the log (GHOST HANDS is debug-level). Bot mix normal (20 scavs, 17 PMCs, Knight's
  Goons), no ORBIT error. Raid 41: the probe now reports every wake/sleep and hands change for 15 minutes after a swap,
  to see that wake redraw.

## Bots stranded next to doors they opened while asleep (2026-12-09)

Labs, Interchange, Customs, Reserve and Woods raids (28-34): every raid had bots hopped 2-6 m again and again by the
idle-island rescue, never getting an objective (visible step teleports). 41 of 86 of those rescues had an open door
within 3 m.

Cause (proven in raid with RaidTest's PathProbe, Labs): an open door cuts the NavMesh around its leaf
(`NavMeshDoorLink.Carver_Opened` carves once the door is Open). A sleeping bot that opened a door and stands in that
area is left on a sliver: every route from it is partial. It then rejects every loot route, and the rejections are
kept until it is 5 m from where they were taken. A squad's shared reachability verdicts are taken from the leader's
spot, so a stranded leader marks the squad's loot unreachable too. The rescue landing only had to reach another bot,
which can be on a cut-off patch itself.

Fixes (the user asked for all three, "as long as there is no visible drawback"):

- **Ghost door step-out** (`MovementSystem.GhostDoorCarve.cs`): one second after a door a sleeping bot opened has
  settled, ORBIT checks whether that bot (still asleep, within 4 m) can still reach its walk target or the two nearest
  waypoints. If not, it steps the bot up to 4 m forward along its own path (or a short ring around it) to the nearest
  connected spot. Same safety as every rescue: no human within 10 m or in sight of the bot, a hidden landing, no wall
  crossed. Logs `GHOST DOOR STEP-OUT` or `GHOST DOOR CUT-OFF`.
- **Route blocks cleared after a rescue** (`MemberWaypointRejections.ClearAfterRescue`, called from
  `ResetAfterRescue`): route, edge and loot-route rejections taken from the old spot are dropped; door and temporary
  (claim, inventory) refusals are kept. A rescued squad leader also clears the squad's unreachable verdicts. Logs
  `RESCUE ROUTES: cleared N`.
- **Rescue landing must reach a real place** (`MovementSystem.LocalEscape.cs`): the local escape now also references
  the two nearest waypoints (15-60 m, same floor). A landing that reaches the objective or one of those wins. One that
  reaches only another bot or a human is used only when no better one exists in the whole search. Logs
  `RESCUE LANDING: reaches a waypoint` or `RESCUE LANDING: weak`.
- Diagnostic: a failed rescue verification now logs the squad's dispatch state (`RESCUE VERIFY: squad state`).

- **Far references (raid 36, Interchange):** two scav squads spawned in a walled pocket of the parking garage
  (zone 9). The two nearest waypoints were inside the same pocket, so 2 m hops "reached" them and the squads stayed
  walled in. The rescue's waypoint references are now the nearest waypoints 40-150 m away (15-60 m only when none).
- **No hop when not stranded (raid 36):** a PMC squad that had run out of objectives (8 dispatch failures in a row)
  was hopped 2 m five times for nothing. The idle-island rescue now first checks whether the bot's own spot reaches a
  waypoint 40-150 m away; if it does, no hop (logs `IDLE RESCUE: skipped ... not stranded` once).
- Door checks log every result (`GHOST DOOR CHECK: ... ok / skipped`).

Harnesses: MemberAccess 178 (new rescue-clear checks), Extraction 1936, Navigation 222, LootDispatch 198,
GrenadeDetour 40.

Raids: 35 Labs: 2 hops, both confirmed at once, no repeat loops (raid 28: hop loops). 36 Interchange (before the
far-reference and not-stranded changes): 18 hops, 12 of them from the pocket squads and the idle PMC squad.
Raid 37 Interchange (all changes, Debug logging): 3 hops in the whole raid (raid 36: 18). The idle-island guard
skipped 4 bots that were not stranded. One spawn-island hop was wrong: a scav leader whose own spot reached a waypoint
41 m away (his squad had simply run out of objectives) was hopped 1.6 m, because the spawn-island check takes another
bot as its far reference, and that bot can be cut off itself; the hop then failed its check.

- **Spawn-island guard (2026-12-09):** the spawn-island rescue now runs the same check as the idle-island one before
  any hop: a spot that reaches a waypoint 40-150 m away is not an island (no hop; the bot is marked as connected).

## Door rubber-banding: static-collider lead disproven (2026-12-09)

The remaining door "rubber-banding" (about one a raid: raids 35, 40, 41) is ORBIT's own local-escape rescue: an awake bot
stuck at an open door is hopped 2 m past it. The stuck probe named a collider like `Inside_Door_Wood_22_R_210-100_COLLIDER`
as the blocker, so a static copy of the shut leaf (as on the Old Gas gate) was suspected. RaidTest `DoorLeafProbe`
(Labs raid 42, Customs raid 43) found such static colliders on 72 and 60 doors, but every one is the door frame: a ray
through the doorway's middle passes it (0/3 hits). Not a bug in the prefab; nothing changed. The bots are pinned against
the jamb. The rescue only fires with no human within 10 m or in sight of the bot, so players should not see these hops.
Raids 42 (Labs) and 43 (Customs, so far): 0 rescue hops.

## Vanilla bots loot asleep again (2026-12-09)

On 1.3.5 a vanilla bot ORBIT doesn't drive was kept awake to loot ("native-loot-active"), and one that had looted once
stayed awake for the rest of the raid: the game keeps `PatrolLootPointsData._lootingTokenSource` after a loot ends, and
the port read that as "looting".

- A bot arriving at a loot point while asleep now loots asleep (`NativeGhostLoot.Defer`, an `AsleepLoot` session):
  unless an item there would be equipped (equipping needs a hands change, which never finishes on an inactive body:
  then it wakes as before, "native-loot-arrival:<why>"). A session ends when the run ends ("done"), when the bot wakes,
  or after 60 s ("timeout", wakes it). Logged as `NATIVE GHOST LOOT:` / `NATIVE GHOST LOOT END: <bot> <how>, items A -> B`.
- "Looting" is now the bot's own `StartLooting` run, followed from its async state machine
  (`PatrolLootPointsData._StartLooting_d__47.MoveNext` postfix, `NativeGhostBodyPatches.LootStepPostfix`; state -2 =
  over). `StartLooting` itself is inlined into `ComeToLootPoint`, so a patch on it never ran.
- A run that makes no progress for 30 s (same await, same place, same item count) counts as stalled, and its bot may
  sleep: 1.3.5 leaves some runs going for good, with the bot standing at the point awake (Customs loose points 825 and
  1385, 10 to 17 min, raids 47-48; cause not found).
- A bot parked at such a point comes back to it every few seconds; its repeat sessions there are not logged.

Customs self-tests, vanilla scavs on: raid 47 (run tracking only) 69 wake refusals for looting; raid 48 (no-step stall)
35; raid 49 (progress stall) 11, at most 4 for one bot, 0 timeouts, 0 errors; asleep loots took items (46 -> 53,
39 -> 42, 51 -> 52).

## SAIN is optional (2026-12-12)

4.1 requires SAIN; 5.0 does not, so ORBIT can ship first. Without it, awake bots fight with the game's own AI and PMC squads
are Average. Nothing changes when SAIN is installed. Every change and the steps to undo it: `SAIN-OPTIONAL.md`.

## Scavs' native loot layer (2026-12-12)

`Plugin.cs` strips the native `LootPatrol` layer through BigBrain by name. On 1.3.5 the scav brain's copy is called
`LootPatrolExtended`, so scavs kept it (PMC brains still use the old name). `LootPatrolBypassPatch` now keeps it off for
bots ORBIT controls. Bots ORBIT does not control keep the layer.

## Test results: no SAIN, and first ORBIT profile (2026-12-12)

Headless raids with no player, build of 2026-12-12.

- No SAIN, every bot awake: Reserve (14 deaths), Lighthouse (10), Interchange (6), Woods (3). Every bot with an enemy was in a native fight
  layer in all but one sample (that one was avoiding danger), rogues and the Goons included. No raiders spawned on Reserve, so raiders are untested.
- No SAIN, Ghost Mode on: Woods. Every PMC and scav sample in ORBIT's layer, no sleeping bot handed to a native layer.
- ORBIT's own time, Customs with SAIN, median 16 bots, profiler overhead included: 1.3 and 1.4 ms/frame with every bot awake (two raids),
  1.6 ms/frame with Ghost Mode on. Ghost Mode saves the game's and SAIN's time, not ORBIT's: p95 frame time 24.5 and 35.1 ms awake, 19.4 ms with it on.
- Most expensive: `MovementSystem.UpdateMovement` (awake, 0.45 ms), `MovementSystem.Update` (0.16 to 0.24), `GhostWeaponVisuals.Tick`
  (Ghost Mode, 0.21), `NativeGhostDecisionPatch` (awake, 0.10), the `WaypointSystem` cell search (about 2 ms when it runs).

## Exits lost at raid start (2026-12-14)

Lighthouse sweep (2026-12-10): squad 1 (PMC, North spawn) finished its objectives and logged `ExtractRequested but no
eligible exfil found` x24 to raid end. Every saved 5.0 log shows exits dropped while gathering
(`EXFIL NAV: ... approach=unavailable`): Lighthouse Coastal South Road and Path to Shoreline (PMC and scav), Interchange
Emercom, Railway and Scav Camp (PMC and scav), Customs Trailer Park, Woods The Boat. Lighthouse's PMC exits are
restricted by entry point: North spawns may use Alpinist (bots can't meet its conditions), Coastal South Road and
Path to Shoreline, so a North squad had none. Labs, Labyrinth and Interchange squads logged the same warning.

Causes (log bounds, test headless raids `exfil1-5`):
- Many 1.3.5 exit triggers are tall boxes sunk into the ground. `TryInteriorPoint` probed 3 levels near the bottom
  (Interchange Emercom: floor about 5.5 m above the box's bottom) and `TryApproachPoint` probed 0.5 m above the bottom
  with a 2.5 m height window (Path to Shoreline is 155 x 49 x 143 m).
- The bot navmesh stops about 20 m short of Interchange Emercom and Railway. The approach fallback reached 15 m.
- Lighthouse Coastal South Road has no navmesh within 80 m of its trigger. Bots can't use it; that needs a navmesh mod,
  like the KIBA store.

Fix (`ExfilNavigation.cs`):
- `TryInteriorPoint`: triggers over 3 m tall get extra levels every 1.5 m up to the top (max 16), still bottom-up, so the
  lowest surface inside the trigger wins (a bunker floor before its roof).
- `TryApproachPoint`: triggers over 3 m tall get up to 12 more levels 3 m apart; the scan stops at the first level with a
  hit (short triggers keep 25 probes). Reach 15 m -> 25 m: the bot walks to the mesh edge and the existing 15 s
  outside-trigger fallback in `GotoObjectiveAction` extracts it there.
- A lost exit's `EXFIL NAV` line now ends with the trigger bounds and the nearest navmesh point.

Raid-proven at load (test headless): Lighthouse finds Path to Shoreline (PMC + scav); Interchange finds all 7 exits in
the scene. Lighthouse still lists Coastal South Road (both), the grotto scav exit (navmesh 27 m away) and `secretExit`
as lost. Not yet seen: a squad extracting at Emercom, Railway or Path to Shoreline. ExtractionHarness +8 checks,
Raid231Harness approach checks unchanged.

## Scav squad pinned to a used-up cell (2026-12-14)

Reserve sweep (2026-12-10, R1): scav squad 7 (asleep) heard a ghost fight at F43741 and its noise investigation picked
supply box 390 in the basement. From the RLS block the box has no complete path (raid-start probe: PathPartial, 7.4 m
short, doors closed or open). The leader refused the route, the squad asked for a new target, and dispatch failed every
5 s for the rest of the raid (failures 92 -> 170), with three rescue teleports in between.

Not a navmesh island and not the doors: `RaidTest.pathprobe` (`r1-reserve-doorprobe.log`) shows complete paths from all
three of its spots to the Alpinist exit and scav exit 4, before and after opening `RLS_Block_00003` and
`basement_transition_00000` (their open-leaf carvers are 0.4 m).

Cause: `IsSquadIslanded` pins a scav squad to its own cell after 3 failed dispatches, and only a success lifts it. The
squad's cell had nothing left (its toolbox looted, the box refused), so every search returned nothing and the pin held.
A sleeping squad never drifts out.

Fix (`WaypointDispatch.SearchNear`): the pin still searches its own cell first; when that cell gives no pick, the search
falls through to the normal neighbour scan (unreachable picks there are cached per squad). Debug log: `pinned to cell
... widening to the neighbour scan`. Raid231Harness +3 checks (fails on the old code). Not raid-proven: the case is rare.
Raid231Harness was out of the suite and broken (stale doubles); its doubles are fixed and it is back in
`run-port-checks.py` (28 cases).

## Raiders without SAIN (2026-12-14)

Test headless Reserve, SAIN, COMET and the Mixer off, 3 raiders force-spawned 60 s in (`RaidTest.forcespawn.txt`, new):
raiders keep the game's brain (ORBIT excludes them), patrol, loot asleep through native ghost loot and won a ghost
skirmish against a PMC squad. 14 scavs, 12 PMCs, Glukhar + 2, 0 ORBIT errors (`r1-reserve-nosain-raiders.log`).

## Off on scripted maps (2026-12-14)

ORBIT used to run on every map, so its layer could take bots on scripted maps off the game's own scripted behaviour.
It now stays off on scripted maps: `Icebreaker`,
`Terminal`, `Terminal_ui` and the tutorial `Sandbox_start` (`Helpers/ScriptedMaps.cs`). `OrbitInitPatch` makes no
runtime there and logs `ORBIT is off on <map>: scripted map, every bot keeps the game's AI`; `OrbitBrainLayer` sees no
runtime and marks every bot excluded, so the layer never activates. Proven on Icebreaker (test headless, 3 min): the
line logged, 6 exUsec all `excluded=True`, 0 ORBIT errors. Not raid-tested: Terminal (disabled in SPT 5.0's database;
`Terminal_ui` is a locked placeholder whose start fails in the server's loot generator) and the tutorial (Fika
Headless can't start it, ISSUES-LOG 44). Left as is: PMC brains lose the native `LootPatrol` layer at plugin load
(`Plugin.cs`), on these maps too.

## Performance pass and leak check (2026-12-14/15)

Changes (no behaviour change):
- Diagnostic-only hooks are installed only when their output is on (`Plugin.RefreshDiagnosticPatches`): rotation
  diagnostics (`Player.Rotate` prefix + postfix, `BotOwner.UpdateManual` postfix) at Debug level, ghost activation timing
  (`BotOwner.UpdateManual` prefix + finalizer) with Performance logging. They used to run for every bot every frame with
  their output off (the default: Quiet logging on). Turning the output on from F12 installs them then; nothing is unhooked.
- `GhostWeaponVisuals.Mask` keeps each renderer's and light's Transform from the scan and the root's, so a visit is one
  `IsChildOf` per component instead of three new interop wrappers and two native calls (`IsChildOf` is also true for the
  root itself). 203 -> 133 us per call.
- `NativeGhostOrders.Clear` empties its table instead of replacing it: every replaced `GameTable` stayed registered in
  `GameTables` for the session (16 -> 22 registrations over two chained raids).

Measured on the test headless (Customs, 15 min raids, quiet logging, Fika Headless 60 Hz cap). RaidTest `PerfProbe`
(new; `RaidTest.perfprobe.txt`, chained raids in one process with `RaidTest.chain.txt`, GC fix `RaidTest.gcfix.txt`):

| 3 raids each | ORBIT on | ORBIT off |
|---|---|---|
| fps | 55-58 | 18-36 |
| frame p50 | 16.7-16.9 ms | 25.6-54.7 ms |
| frames over 20 ms | 2.2-11.9 % | 75-94 % |
| process CPU (one core = 100 %) | 95-153 % | 155-193 % |

- ORBIT's own time (profiler, deep on Movement/Dormancy/Waypoint, overhead included): 1.67 ms/frame with these changes,
  2.09 ms/frame before (one raid each). Ghost Mode saves far more of the game's and SAIN's time than ORBIT costs.
- Leaks: after each raid (full GC of both heaps) 0 players and 0 BotOwners live; static collections in ORBIT, Pathing
  Fixes, SAIN and COMET flat (about 152,000 entries, 141,366 of them `NativeShare._counts`, built once at load). The
  process does grow from raid to raid (IL2CPP heap about +1 GB and +15,000 GameObjects over three raids) by the same amount
  with ORBIT off, so that growth is the game's, Fika's or another mod's.
- Found on the way: Fika Headless leaves Unity's GC disabled in raid after its first RAM clean (ISSUES-LOG 46): heap
  1.3 -> 3.8 GB in 3 min without a fix. Not ORBIT; the measurements above re-enable the GC.
- Logs: `perfA-20261215-0022.log`, `perfB-20261215-0118.log`, `perfA1-fika-gc-off-20261214-2325.log`;
  profiles `orbitprofile-20261215-013736.txt` (new), `orbitprofile-20261215-015704.txt` (old).

## Exit reach 30 m, and the exits bots still can't reach (2026-12-15)

`ExfilNavigation.ApproachReach` 25 m -> 30 m (user's call). It brings back two exits whose navmesh ends just outside the
trigger: Interchange car exit `ex_interchange_pmc_auto` (26 m; only some raids have it) and Lighthouse grotto scav exit
`EXFIL_SCAV_Hideout_at_the_grotto` (27 m). A bot there walks to the mesh edge and the 15 s outside-trigger fallback
extracts it, up to 30 m from the exit. ExtractionHarness: 26 m accepted, 35 m lost.

Still unreachable after the two-pass sweep (13 maps x2, 2026-12-14). ORBIT skips them and picks another exit; nothing
breaks. None can be fixed inside ORBIT's exit code without bots leaving from far away:

| Map | Exit (trigger object) | Nearest bot navmesh | What it would take |
|---|---|---|---|
| Shoreline | `exit_trigger` at about (-543, -18, -378) | 32 m outside | navmesh link or patch from the mesh edge into the trigger (Pathing Fixes) |
| Shoreline | `secretExit` | 35 m outside | same |
| Woods | `wood_Sniper_exit` | 44 m outside | same |
| Streets | `exit_trigger` at about (-150, 3, 500) | 47 m outside | same |
| Lighthouse | Coastal South Road (PMC and scav) | none within 80 m | new navmesh baked for that road (a navmesh fill bundle in Pathing Fixes) |
| Lighthouse | `secretExit` | none within 80 m | same |
| Shoreline | Lighthouse Road (`exit_var2_LIGHTHOUSE_ROAD`) | none within 80 m | same |

Raising the reach again would cover the 32-47 m rows, but bots would vanish 30-47 m from the exit. A navmesh link
(an off-mesh connection from the mesh edge to a point inside the trigger) is the clean fix for those; the "none within
80 m" rows need new walkable navmesh, which only a baked navmesh bundle gives.

## Labs: power-gated exits once the power is on (2026-12-15)

`WaypointSystem.HasBotUnreachableRequirement` refused every exit with a `WorldEvent` requirement, whatever its live
status. On Labs that is every elevator and the gate exits (power on), so after a player turned the power on, bots
still saw no exit except the vent (needs an empty bag). Now a `WorldEvent` requirement is skipped once the game itself
shows the exit open (`RegularMode` or `Countdown`); any other requirement on the same exit still blocks it, and the
earlier `UncompleteRequirements` check still keeps the exit closed while the power is off.

Evidence (test headless, Labs, 20 min, ORBIT Debug, 2026-12-15): one PMC squad logged "no eligible exfil" 13 times;
its list showed the elevators and `Exit_trigger` as `UncompleteRequirements` + `WorldEvent`, the vent as
`RegularMode` + `Empty`, and the scav elevators `Pending`. With no player nobody turns the power on, so in a playerless
raid this squad still has no exit (it falls back to normal roaming); the change helps once a player powers Labs up.
Not raid-proven with the power on (that needs a player). `tests/ExfilEligibilityHarness` checks it: closed while off,
open in `RegularMode` and `Countdown`, still closed with an extra item or co-op requirement (480 checks pass; the
harness also got the `BotTypeUtils.IsScavSide` stand-in it needed to build again).

## Labs: bots power and call the elevators to extract (2026-12-15, new feature approved by the maintainer)

Switch survey (RaidTest `switches`, test headless, Labs, 2026-12-15): Labs on 1.3.5 has no map-wide power. Each
exit has its own chain, with the power buttons on the bottom level:

| Exit (`Settings.Name`) | Chain (switch ids) |
| --- | --- |
| `lab_Elevator_Main` | Power `00404` (-271.4, -2.4, -366.1) -> call `00405` -> car `00406` opens -> floor button `00408` -> Countdown |
| `lab_Elevator_Med` | power `00409` (-124.8, -2.3, -313.8) -> call `00410` -> car `00411` opens -> floor button `00412` -> Countdown |
| `lab_Elevator_Cargo` (scav) | Power `autoId_00007_EXFIL` -> call `00402` -> car `00401` -> floor button `00403` |
| `lab_Hangar_Gate` | Console `autoId_00632_EXFIL` -> RegularMode (gate opens) |
| `lab_Parking_Gate` | Console `autoId_00014_EXFIL` -> RegularMode, starts an alarm (`00418` disables it) |
| `lab_Under_Storage_Collector` | Pump button `00415` -> `00414` -> RegularMode |

Lights: the game's own blackout switch is `switch_develop_00000` on the technical level (by the Power room next to the
sewers). Its trigger `toggle_light_001` turns the main lamp group off and four emergency groups on.

Change: `MultiStepCatalog` loads on Labs with three extraction operations, `labs-main`, `labs-med` and `labs-hangar`
(power -> call -> wait for the car -> floor button -> extract; the hangar is console -> extract). Weights default to 1
(`Shared/MultiStepSettings.cs`). The Reserve no-exit fallback now covers Labs too (`WaypointMultiStep`): a PMC squad
with no ordinary exit takes one of these operations even after a failed personality roll, and gets them back for a
retry 30 s after all have failed. The cargo elevator (scav exit) and the parking gate (alarm) are left out.

Checks: `tests/PreparedExtractionHarness` gets two Labs cases (fallback with no exit; the vent still wins when usable);
3100 checks pass. That harness and `ExfilEligibilityHarness` are outside the suite runner and needed stale stand-ins
fixed; on this server run them with `SPT_ROOT=<4.1 install>` for Newtonsoft. Suite: 28 cases pass. Not yet raid-proven.

Blackout (same day): once per Labs raid, with chance `MultiStep.LabsBlackoutChance` (default 0.2 since 2026-12-16 (was 0.15), range 0-1), the
catalog also offers `labs-lights`, a non-extraction operation whose one step presses the lights switch. A squad takes it
like any other multi-step objective (weight `labs-lights`, default 1). ORBIT's Fika door bridge replays the switch press on
clients, so their lights go out too. Log: `MULTISTEP: Labs blackout offered this raid`. Settings checks (default, old presets, range)
added to `PreparedExtractionHarness` (3103 checks). Not raid-proven; how dark it looks needs a player's eyes.

Labs test raids (test headless, 2026-12-15, blackout chance forced to 100% through the active preset, then restored):
- Raid 1 (20 min): `labs-lights` ran end to end: a squad walked to the switch, pressed it (`MULTISTEP INTERACTION ...
  result=started`) and the operation completed. Two PMC squads took `labs-main` as the Labs no-exit fallback and walked
  to the power button; both were caught in fights and wiped on the way (26 of 31 bots died in that raid).
- Raid 2 (20 min, with `labs-collector`): catalog loaded 4 operations; no PMC asked to extract and no squad took the
  lights trip, so no new evidence. The elevator chain past "walk to the power button" is not raid-proven yet.
- `labs-hangar` was missing in both raids: `lab_Hangar_Gate` (and `lab_Parking_Gate`) have Chance 60 in the location
  data, so they are absent in some raids. Not a bug.
- Water collector added: `labs-collector`, pump button `00415` -> `lab_Under_Storage_Collector` (Chance 100).

## Version 1.0.0 (2026-12-15, maintainer's decision)

The original SPT 5 port was planned as a separate Forge listing. Its version changed from 4.0.0 to 1.0.0 in
`Plugin.cs` (`OrbitVersion`/`ReleaseVersion`), `Orbit.Server/ModMetadata.cs` and `Orbit.Server.csproj`.
GUIDs are unchanged (`com.chazut.orbit`; COMET soft-depends on it). The Updates page keeps Chazut's notes but titles
them "SPT 4.1 legacy" / "SPT 4.0 legacy"; `UpdateNotes.Note.Legacy` keeps the "Running" chip off Chazut's own 1.0.0.
Preset and zone exports only record the version, nothing compares it, so the lower number breaks no import.

Elevator proof (test headless, 2026-12-15, two 15 min Labs raids; test preset: PMC extract window 88-92 % of raid
time, extraction-operation chance 1.0, collector weight 0, blackout 0; restored after):
- `labs-main` ran end to end three times and `labs-med` once: power button -> walk ~30 m to the elevator -> call ->
  wait (exit status UncompleteRequirements -> AwaitsManualActivation) -> floor button (-> Countdown) -> extract.
  4 PMCs extracted by elevator (one med extract via the 14 s watchdog at the door).
- Bots do not step into the car: the car floor has no navmesh ("no interior NavMesh point"), so they stand in the
  doorway (about 2 m from the floor button) for 5 s and are removed while the countdown runs.
- `labs-parking` (console, alarm step skipped by the roll) and `labs-hangar` (console) worked up to the walk to the
  gate; those squads were caught in fights, so a gate extract is not yet seen.
- Also: `labs-parking` added (console -> optional alarm silence `00418` -> extract), and the built-in Fika bridge now
  reports version 1.0.0 (was 1.3.0); it is embedded in ORBIT.dll and loaded only when `com.fika.core` is loaded.

Version text clean-up (2026-12-15): user-facing text still named Chazut-era versions as if they were this mod's. The
Ghost Mode and Zone editor pages showed a "New in 2.0" chip (removed: both came over from ORBIT 2.x on SPT 4.1). The
Fika README said "requires ORBIT 3.0.0" and "embedded bridge 1.3.0" (removed). `CHANGELOG.md` now starts with the
1.0.0 notes (taken from `UpdateNotes.cs`), and its older headings are "SPT 4.1 legacy". `ROADMAP.md`, `SAIN-OPTIONAL.md`
and two README lines now say which ORBIT they mean. New guard `tests/version-text-check.py`, run first by
`run-port-checks.py` and `run-all-port.py`, fails when any of these happens:
- the version constants (plugin, Fika bridge, server metadata, csproj), the newest update note, the CHANGELOG head and
  the README disagree;
- an older update note or CHANGELOG entry isn't marked legacy;
- the CHANGELOG lacks a line of the newest update note;
- a tracked .md/.razor/.cs file outside the legacy and history docs names another ORBIT version ("ORBIT 3.0",
  "New in 2.0", "since 2.1", "bridge 1.3.0") on a line that doesn't say legacy, SPT 4.0/4.1 or Chazut.
For a version bump, change all the sites, put the new update note first and copy it to the CHANGELOG.

## Ghost Mode: freecam counts as a viewer, spectator wake fixed (2026-12-16)

- **Freecam viewer.** A living player watching through a detached camera (Fika freecam) more than 30 m from their body
  now counts as a viewer: bots near the camera wake like bots near a player. Before, the maintainer watched a Customs
  raid from freecam with their body 250-370 m away and every bot in view was a ghost: lowered weapons, doors opened
  with no animation ("ghost opened door"), squads stopping short of rooms, a PMC squad and a scav ignoring each other
  in plain sight until hostile-wake range (75 m). Only on a machine that renders the raid; a Fika headless host doesn't
  know a client's camera (a relay would be needed). Log: `GHOST VIEWER: camera is ...m from the player's body`.
- **Spectator wake fixed.** `GhostSpectatorPlayers` read Fika's network manager through `Comfort.Common.Singleton<IFikaNetworkManager>`,
  whose type initializer throws on IL2CPP for a mod type, so every 5.0 raid logged `GHOST SPECTATOR: player state
  unavailable` and the "wake everyone once no human is alive" rule never ran. It now reads `FikaGlobals.NetworkManager`.

## Ghost Mode: test viewer hook for headless self-tests (2026-12-16)

- `DormancySystem.TestViewers` (public static `List<Vector3>`, null by default) adds extra viewer points to every
  scan. Only the dev plugin RaidTest sets it, by reflection; ORBIT itself never does.
- Reason: a headless test raid has no human, so ORBIT ghosted every bot, and self-tests never exercised awake
  behaviour (sight, hostility, stuck or spinning bots).

## Loot in rooms that get their floor later (2026-12-16)

- **Bug:** ORBIT indexed loot only if NavMesh lay within 2 m of it at index time. Dorms 314 (and every Pathing Fixes room
  floor) has no NavMesh until its door unlocks, so its items were never indexed. In the test, a marked rush reached 314 and
  logged `collection finished ... remaining=0` while Satellite showed 9 loose items there all raid.
- **Fix:** loot that fails the NavMesh check goes on an off-mesh list instead of being dropped. That list is rechecked 64
  objects every 2 s, and an object that now has NavMesh (a room floor added, a door carved) is indexed. Logs:
  `Loot off the NavMesh: N objects ...` once per raid, and `LOOT ON MESH: ...` per object indexed.
- Test setup (temporary): every archetype's rush chance 1.0 with marked weight only,
  plus RaidTest's new `pin x y z` line in `RaidTest.viewer.txt`.

## Snap turns, and rush wording (2026-12-16)

- **Snap turns found.** A Satellite scan counted fast turns (120 deg or more within 0.6 s by a standing bot): 24 in a 22 min
  Customs raid and 9 in Reserve, in ORBIT's layer. Two causes:
  - `LookSystem` faced a standing bot along an old path at 540 deg/s, for example after healing in the middle of
    looting. It now faces along the path only while the bot walks (over 0.3 m/s); standing, the bot keeps the facing
    its action gave it.
  - On waking from Ghost Mode, the steering kept a stale facing and the first turn went the long way round (a 353 deg
    spin in 0.6 s to reach a heading 7 deg away). `GhostWakePose.SyncSteering` now points the steering at the body's
    visible facing at once, right after `PostActivate` on both wake paths.
- **Rush wording.** `RUSH ROOM ... collection finished` now logs `looted=N left=M`, adding "(bags full or out of reach)"
  when items remain. A room where the squad looted anything counts as visited. Only a room where nothing could be
  looted is skipped ("room loot out of reach"); before, that case logged "failed: room loot remaining: capacity or access".
- Harness stand-ins: `GhostWakePose.SyncSteering` (GhostEncounterHarness); `BotOwner.Steering`, `Vector3.forward` and
  `Quaternion * Vector3` (GroundPlacementHarness).

## Spinning while looting floor items (2026-12-16)

Reserve raid 20261216-153404: scav spun 736 degrees in 3 s, standing, in the ORBIT layer with no enemy, while it
looted two sport bags lying on the floor of an HQ basement room. Both loot paths called EFT `LookToPoint` on the
bag. EFT keeps tracking that point from the weapon root, which is ahead of the body; a bag at the bot's feet sits
beside or behind the pivot, so the aim flips every frame. New `Looting/LootLook.cs`: loot 1.2 m or further away is
still tracked; closer loot gets one fixed `LookToDirection` from head height (the bot still looks down at it); loot
straight underfoot keeps the current facing. Used by `LootContainerAction` and `OrbitLootHandler`.
LootLifecycleHarness: 3 new checks.

## Hold still after SAIN hands a bot back (2026-12-16)

With COMET loaded ORBIT takes a bot back the moment SAIN's combat layer lets go (no 15 s wait, upstream "resume
promptly with COMET"). SAIN often lets go for under a second and takes the bot back (5 of 37 hand-backs over six
test raids came back to SAIN within 5 s), and ORBIT had already picked a task, a path and a facing in between. Now a
bot that comes to ORBIT within 1 s of leaving SAIN's combat layer is held for 5 s (`Agent.PostCombatHoldUntil`): no
task is picked (`TaskManager.PickTasks`), and `LookSystem` leaves the facing SAIN set. SAIN keeps its higher priority
throughout. Logged at debug level as `post-combat hold 5s`. Harness Agent stand-ins gained the field.

## Long routes that Unity gives up on (2026-12-16)

Unity's `NavMesh.CalculatePath` has a fixed search budget. On a long, winding route (Reserve's D-2 bunker level from
the surface) the forward search runs out and returns `PathPartial`, ending straight above the goal, although the
route exists: the reverse search and every shorter leg come back complete. ORBIT treated that as "unreachable", so no
bot ever went to D-2 loot or the D-2 exit.

New `Navigation/PathStitch.cs`: when a forward path is partial and ends more than 1 m from the target, it asks for the
reverse route, picks 1-3 stepping stones from its corners and checks every forward leg. Only a chain of complete
forward legs is used, so one-way drops are never walked backwards; anything else keeps the partial verdict. Budget: at
most 10 extra queries, only for partial paths (a truly blocked target costs one). Used by the path executor (movement)
and both reachability checks in `WaypointSystem`. Test: `tests/PathStitchHarness` (16 checks).

## Merged upstream ORBIT 3.6.0 (2026-12-17)

Chazut's 53 commits since the port's base (48781a8, 2026-12-02) up to f16bee9 (3.6.0, 2026-12-16), merged into the
5.0 code. Where both sides fixed the same thing, the 5.0 fix wins (user's call: ours are built for SPT 5).

- In: patrol first aid and field surgery (PatrolSurgery, PatrolSurgeryAction), Ghost Mode's optional awake bot limit
  (`max_awake_bots`, default 0 = off, with its web page slider), occasional keyed PMC extractions on Factory
  (KeyedExfilAccess replaces WoodsBunkerAccess), the parked-BTR proximity fix (ParkedBtrPatch), corpse-remainder
  checks for squadmates, marked-room progress, escort/loot-route recovery and the stair and landing fixes.
- Kept ours over his: version stays 1.0.0; the server GUID commit (f16bee9's "match the Forge listing") is left out,
  the 5.0 build keeps its own; our SAIN-optional layer priority, LootPatrolBypassPatch, the retired Boar danger
  patch (inherited on 1.3.5), our idle-rescue "already reaches a far waypoint" check and RushPlan's leg-stall and
  "looted rooms count as visits" rules stay, with his additions merged around them.
- 5.0 port of his new code: ParkedBtrPatch on SPTushonka's ModulePatch with a GameTable (no ConditionalWeakTable on
  game keys); `TryCast` for item, collider and layer type checks in the new corpse-remainder, backpack, terrain and
  layer-selection code; `Same.Ref` for owner checks; the inspected-items dictionary keyed by native object;
  `TryApplyToCurrentPart` keeps its explicit Il2CppSystem.Nullable. His SAIN handoff API (`GetPatrolHandoffCapabilities`)
  is not in 5.0 SAIN, so TacticalHandoff falls back to "COMET installed": same behaviour as before.
- Not taken: his test suite (~500 files, built for 4.1); the 5.0 harnesses stay.
- One case where his fix replaces ours: our 2026-12-07 doorway-seam ledge fix (a 0.2 m sphere cast that called any
  floor within a step "no ledge") is retired. His HasLandingSeamSupport / HasSupportedSill check the floor beyond the
  joint; the sphere took a step's own near edge as floor and hid a real drop past it (his Streets planter test failed
  with ours in). A new harness case reproduces our Customs threshold (thin ray through a 4 cm seam, level floor both
  sides): his code passes it. Harness merge: his harness updates since 48ec7ed merged into our 24 suite harnesses.

### Raid fixes after the 3.6.0 merge (2026-12-17 overnight)

- **Bug (Customs raid, 01:55):** every corpse remainder review failed with "The type initializer for
  'Comfort.Common.Singleton`1' threw an exception". Upstream's new `OrbitLootHandler.Remainder.cs` and
  `PatrolSurgery.cs` read `Singleton<BotRoster>` / `Singleton<OrbitManager>`: the game's IL2CPP `Singleton<T>` cannot
  hold a managed type (see `Helpers/OrbitSingleton.cs`). Both now use `OrbitSingleton<T>`, like the rest of the port.
  The harness doubles define `Singleton<T>` as a plain class, so the suite could not catch it; any future upstream
  merge must grep `Singleton<` for ORBIT types.
- **Bug, caused by my merge (Woods raid, 03:34):** retiring our 2026-12-07 sphere seam test (above) also removed what
  kept rough rock slopes from counting as ledges. Rock collider facets are steeper than the character controller
  allows on ground the navmesh walks, so short drops there became `unsafe-drop`: Woods went from 0 to 28 refusals a
  raid (4 earlier raids: 0), Reserve 0 to 8, and a PMC squad stood ~2 min on a slope at (272, 24, -455) re-planning
  its exfil. Fix: `BotGroundPlacement.IsLedgeAt` accepts a drop of up to 1 m when the navmesh itself lies on the floor
  the ray found (`NavMeshLiesOn`: nearest navmesh within 0.5 m across and a step in height of that floor). At a sill
  or planter edge the nearest navmesh is the top behind the drop, so upstream's Streets planter cases stay ledges (the
  sphere version failed three of them). Harness: `StairLandingTests` "Woods rock slope" (fails without the fix) and
  a control. Raid (Woods 04:12, 15 min): unsafe-drop 28 -> 6 (one bot, six different spots), refused routes
  12 -> 1, no stuck probes, no hard-stuck bots. Reserve still to check.
- **Upstream `PatrolSurgery` used `NavMesh.Raycast`** directly; the port uses `NavMeshCompat.Raycast` everywhere (the
  icall was unresolved on 2026-11-29; the 12-06 missing list no longer names it, so IcallReach can't flag it). Switched.
- **LEDGE GATE warning now says why (diagnostics only, 2026-12-17).** Lighthouse showed 8 ledge refusals (0 in four earlier Lighthouse raids), mostly in the swamp at about -0.3 m. The warning now ends with `drop= floor=<collider> y= ny= navY=` so the cause (water surface vs swamp bed, real drop) can be read from the log. No behaviour change. The GroundPlacementHarness `RaycastHit`/`Collider` doubles gained `collider`/`name`.
- **Main approach: a failed leg is retried, not counted as reached (2026-12-17, Lighthouse).** `MainObjectiveApproach` treated a leader objective that ended `Failed` far from its leg like a reached leg, then searched again and got the same leg. On Lighthouse a PMC squad's LootValue main led through the water-station concrete fence (stock navmesh passes it, the collider blocks): the same leg was issued 6 times in ~75 s with the bots pinned at the fence. Now a `Failed` leader more than 2 m from the leg goes through the existing `Retry` (three failures defer that main for 60 s, the squad picks another), like "route stopped advancing". Pre-existing logic (same before the 3.6.0 merge). VerticalOperationHarness, the only harness that covers this file, no longer builds (stale doubles since the merge: NavMeshCompat, PadlockBridge, Door.KeyId...), so this is raid-tested only.
- **Pinned bots get their rescue (2026-12-17, Ground Zero).** A PMC stood 4+ min at a stair top on Ground Zero (123.8, 32.8, 261.9): the ledge gate refused the only step out ("no-floor"), every route was refused, and AVOID PINNED armed the idle-island rescue ~25 times, but the rescue never ran. Each refusal cleared the objective, and the rescue resets itself when the objective is missing unless the squad has 3 dispatch failures (its dispatches kept succeeding). A recent pin (`Stuck.AvoidPinnedAt`, 20 s) at the same spot (within 3 m of the anchor) now keeps the intent through a missing objective. The rescue's own landing checks (hidden from humans, supported floor, routes clear of avoided places) are unchanged. The same stair top refused 23 routes on 12-15, so the ledge "no-floor" there is older; the LEDGE GATE detail added today will show what the floor ray misses.
- **Door recovery frees a body stuck in a door state (2026-12-17, Streets).** A PMC closed a blue barrel while it was still `Interacting`; its body stayed in `EPlayerState.DoorInteraction` for ~8 min (it cannot walk in that state). Every STUCK ESCAPE moved it 1.4 m and it stopped again, and the idle rescue skipped it as "not stranded". The door-recovery window timed out after 6 s and only logged `recovery=resumed`. Now, at that timeout, a body still in `DoorInteraction`/`BreachDoor` gets `MovementContext.StopAnyInteractions()` (the game's own cancel) and the log says `recovery=interactions-stopped`. Closing mid-animation happens 20-70 times per raid without harm, so the close itself is left alone. DoorRecoveryHarness was already stale (OpenDoor, XzDistance, DoorInteractionCollisionEndPatch...); its MovementContext double gained `StopAnyInteractions`. Raid-tested only.
- **Diagnostics:** `GOAL ENEMY SETTER THREW` warning (finalizer on the GoalEnemy setter patch, once per bot) names the bot, role, layer and enemy when the game's setter throws (seen on Shoreline and Woods with the Goons).
- **Ledge gate counts LevelBorder floors (2026-12-17, Ground Zero stair top).** BSG filled the top of a stair at (124, 33, 262) with a LevelBorder box (`blocker_01`) whose top is the floor. A walk test with BSG's own GoToPoint went up and down there in 3-5 s, but the ledge ray uses `MovementContext.GroundMask`, which leaves LevelBorder out, so ORBIT saw "no-floor" (17 refusals in one raid, a PMC boxed in 4+ min). The ray mask now adds LevelBorder when the body's layer collides with it (`Physics.GetIgnoreLayerCollision`). Harness: two cases (floor counted / control with the layer ignored), PASS 521; the main case fails without the fix. Raid-proven 12:54 Sandbox: stair-top refusals 17/6/3 -> 0, two awake bots walked the stair (32.8 <-> 31.3 m), 0 pinned, 0 stood-still.
- **Narrow open doorways: walk through the middle (2026-12-17, Customs gas station).** At `door_custom_AZS_old_00003` the clear gap between the open leaf/hinge and the gate post is 0.98 m and a body capsule fits only in about the middle 0.25 m, while the navmesh corners through it sat 0.15 m off that, on the hinge side; bots walked into the leaf and stalled at (285.8, -172) several times a raid. New `DoorwayCentring` (applied in `AssignPath`): when a new awake path crosses the doorway segment (Open1-Open2) of an Open door, the clear run along that segment is measured once per door state with r 0.3 capsules (HighPoly, LowPoly, DoorLowPoly and Interactive layers; at the line and 0.45 m either side), and unless the crossing is already 0.35 m inside it, the path gets an approach point 0.8 m in front, the middle of the clear run, and an exit point 0.8 m behind (each snapped to the navmesh). These corners are held: the follower must reach them and skips the "within 1 m and navmesh line clear" shortcut (`Movement.HeldCorners`). Logs `DOORWAY CENTRE` (once per door) and `DOORWAY CENTRE ROUTE` (first 3 per door).
  Raid-proven 2026-12-17 21:07 (Customs 20 min, test headless, ORBIT c07ea8e4): the AZS door measured `run=[0.35,0.65]`, three routes were centred, and one scav walked through it four times at full speed (513, 612, 854, 1030 s) with no stall, door skip or stuck probe there. Most other 1.0-1.08 m doors log "no clear run, path left alone" (no change to their paths).

## Web UI clean-up for SPT 5.0 (2026-12-17)

- **Faction-mod settings hidden.** None of the faction mods ORBIT supports on 4.1 (UNTAR, RUAF, Black Division, ISB,
  Combine Soldiers, Rogues vs Raiders, Rook and Tombstone) is out for SPT 5.0. `OrbitConfigPage.ShowFactionMods`
  (const false) hides the Factions page's takeover card and the Ghost Mode hearing sliders for UNTAR/RUAF hunters,
  Raiders vs Rogues, Rook and Tombstone and ISB. The settings stay in the config and presets, and the client still
  detects those mods by GUID: set the const true when one is ported. No behaviour change.
- **Black Division and RUAF are base-game bot types (user's call, 2026-12-17).** Roles: blackDivision, pmcBotBlackDiv,
  pmcBotBlackDivSeason (`IsBlackDivision`), vsRF, vsRFFight, vsRFSniper (`IsRuaf`). Stock spawns are Terminal (disabled in
  SPT 5.0), Icebreaker (ORBIT off) and `laboratory_dark`, but spawn mods put them anywhere, so they get the goon-level
  option set: `vanilla_black_division` / `vanilla_ruaf` (default OFF: ORBIT drives them), `*_area_roaming_pct` (100),
  `loot_black_division` / `loot_ruaf` (OFF, like goons), `dormant_*` (ON), Ghost hearing (`ghost_hearing_black_division_pct`
  75, new `ghost_hearing_ruaf_pct` 50; both now use the vanilla hearing ranges). ORBIT joins their brains (`BlackDiv`,
  `PmcBotBlackDiv`, `PmcBotBlackDivSeason`, `VSRF`; names from the game's `ShortName()`, proven 2026-12-06) only when
  their Vanilla switch is OFF, and strips native LootPatrol there like on its other brains. vsRFSniper's `VSRFSnipe`
  brain is never joined (keeps its post, like scav snipers). Grouped like SAIN: bossBullyBlackDiv is not Reshala but a
  BD squad leader (BD callsigns and voices) with followerBullyBlackDiv, so both are Black Division (brains
  `BossBullyBlackDiv`, `FollowerBullyBlackDiv`); Wedge (bossWedge, bossWedgeLab, followerWedgeLab) stays with the bosses (vanilla). New `BotType`/`LootingFaction` flags BlackDivision = 512, Ruaf = 1024.
- Home page: SAIN wording says SAIN is optional. Updates page 1.0.0 note synced with CHANGELOG.md.
  Raid-proven 2026-12-18 00:00 (Customs 10 min, test headless, RaidTest forced spawns): ORBIT registered on all 3 blackDivision, 3 pmcBotBlackDiv and 3 vsRF (`excluded=False`). Black Division ran ORBIT the whole raid (1.4-1.6 km each, longest stand 49 s, SAIN took their fights); the RUAF walked ~600 m each until Black Division killed them in a ghost skirmish (hostile to each other, as they should be). vsRFFight can't spawn on SPT 5.0 (no server bot file, ISSUES-LOG 51).
  Squad leaders raid-proven 2026-12-18 00:49 (Customs 6 min, test headless, forced spawns, after the SAIN grouping change): bossBullyBlackDiv (brain BossBullyBlackDiv) and 2 followerBullyBlackDiv registered `excluded=False` and ran ORBIT the whole raid (OrbitBrainLayer 345/347 samples each, 0.9-1.0 km walked, longest stand 12 s); 0 hard-stuck bots of 18.

## Release candidate 1 prep (2026-12-23)

- Public 1.0.0 notes rewritten in `CHANGELOG.md` and `UpdateNotes.cs` (same text) as changes since ORBIT 3.6.0 for 4.1. Port-only
  breakages are left out. Chazut's 3.6.0 notes added below, marked legacy.
- 4.1 config carry-over checked offline: two real 4.1 installs (one on Default, one on a Live-Like addon preset) loaded through the 5.0
  config, zone and preset code. 12,670 and 10,830 settings and every zone file: 0 lost, 0 changed. Every built-in zone they name exists on 5.0.
- **Interchange rush defaults (data only, no raid):** the plain `Interchange` list now has the current layout's three `ZoneTagilla` points
  (off by default, as in the rework list) and Techlight position, and Tagilla counts as a resident boss. Saved configs keep their own
  points. Client and server share this check, so update both together: an older client rejects a config with Tagilla points.

### One entry per map, base-game factions only (user's request)

- The `bigmap@fums13`, `Interchange@rework` and `Lighthouse@rework` entries and their detection are gone from client, server and web UI. Their data
  is now the plain map's data: floors, map picture, built-in zones, rush and sniper points, recorded Interchange routes.
- **Now active on 5.0 and not raid-tested:** the Interchange roof sniper spot and the recorded mall routes (KIBA, saferoom, alarm, urinal).
- **Lighthouse marked room:** `door_ADD_Replace_Marked_room_EFT-58431_00001` (Substation marked key) in the water treatment plant, found in the 5.0
  scene and database. The old target, `door_Lighthouse_Complex_00009`, is Lightkeeper's island stash. Gluhar's Lighthouse points are gone: he does
  not spawn there in the 5.0 data.
- **PMC spawn sectors** rebuilt from the 5.0 spawn points: 101 of 258 stood more than 5 m from any PMC spawn. Those are dropped and new sectors
  cover the gaps (63 added). Hardest hit: Interchange, Shoreline, Lighthouse.
- `Orbit.Server/Config/LegacyMaps.cs` upgrades 4.1 configs, zone files, presets, addons and zone packs. An edited variant entry wins over the plain
  one; an untouched variant never replaces an edited plain entry. A config from an earlier 5.0 build keeps its plain entry. Retired points are
  replaced once; moved, disabled and deleted points are respected. The preset library is copied to `library.json.before-map-merge.bak` first.
- Takeover switches, the hearing options for faction mods, and UNTAR/ISB/Combine as bot types are removed from the config and UI. The client's own
  detection of those mods is untouched and stays idle.
- The original Web UI linked to the separate SPT 5 repository.
- Checked: `LegacyMapsRegression` (157), both real 4.1 configs (every edited point carried over, from the entry that wins), an existing 5.0 config
  on a throwaway server, web pages viewed. Client and server must be updated together.

### Guide in the repo (user's request)

- `docs/` is Chazut's wiki (33 pages, written for 3.0 beta 9) adapted to 5.0: 3.1 to 3.6 features, 5.0 features, one entry per map, SAIN optional.
  `Settings-reference.md` and `Map-and-rush-catalogue.md` are generated from the real defaults. Update the matching page when a setting changes.
- The Guide button originally opened `docs` on the port's `main` branch.
- **Rush points checked against the 5.0 server data:** every boss with points spawns on that map. Exception: Sanitar's six resort points on Shoreline. He
  only spawns at the port and greenhouses on 5.0 (4.1 also had the resort). ABPS's default config still uses the resort. Points unchanged for now.
