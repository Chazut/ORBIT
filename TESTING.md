# Testing ORBIT and checking an SPT port

Start with ghost inventory and native pickup. Those tests describe what ORBIT expects when a bot sleeps, wakes up or loses ownership of a loot operation. They are a useful baseline when the target version of Tarkov handles looting differently.

## Run the portable tests

Use the **.NET 10 SDK** and **Python 3.10+**. Both `dotnet` and `python` must be on PATH because several projects generate C# from the ORBIT sources during the build. Use a checkout of `main` that contains this guide. The original 3.5.0 tag predates publication of the full test sources.

```sh
git clone https://github.com/Chazut/ORBIT.git
cd ORBIT
python tests/run-port-checks.py
```

The runner builds 11 console projects and executes 15 cases. It stops at the first failure and prints the project and flags to rerun. These cases run without an installed game, a raid archive or a running server. The first run may restore SDK dependencies. Each harness signals success with exit code zero.

| What changed in the port? | Start here | What to look for |
| --- | --- | --- |
| Ghost looting or body activation | `GhostInventoryHarness` | Pending inventory and hands operations prevent sleep. Losing ownership invalidates the old session. |
| Native pickup callbacks or weapon handling | `NativeLootPickupHarness`, `LootHandsHarness` | An interrupted pickup can retry. A late callback cannot complete a replacement operation. |
| Container searches or squad handoff | `LootLifecycleHarness`, `LootDispatchHarness` | Run the inventory, full-search, corpse-escort and member-door cases. An interruption must release unfinished work so the squad can resume. |
| Gear selection or item replacement | `BackpackLootHarness`, `MagazineCompatibilityHarness` | Verify what the bot keeps, what it may drop and which magazines fit. |
| Corpses, locked rooms or filing cabinets | `LootRoutingRegression`, `CorpseBeltRegression` | Check corpse visibility and ordering, unlocked-room searches, and the side from which an interaction is reachable. |
| Pathing or extraction | `WoodsInteractionRegression`, `ExtractionHarness` | Compare reachable approaches, departure conditions and recovery when the direct path fails. |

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

## Other harnesses and local inputs

The rest of [tests/](tests/) includes historical reproducers, fixture projects and integration checks. Their coverage and prerequisites vary. Some projects extract methods by name or signature, so a build failure can identify an outdated fixture. For example, `LootProgressHarness` needs updated transaction doubles on the published baseline. `GhostWeaponVisualHarness` fails its original-off-state assertion there. Record a 4.1 result before attributing either failure to the port.

| Local input | When it is needed |
| --- | --- |
| `SPT_ROOT` | Points assembly-dependent checks at your matching SPT installation. The shared fallback is `refs/4.1` under the checkout. The managed handoff script also accepts `-SptRoot`. |
| `FIKA_DLL`, `ORBIT_SERVER_DLL` | Override the locations of the installed Fika and ORBIT server assemblies for projects that reference them. |
| `SPT_SERVER_SOURCE` | Root of the matching SPT server source tree for projects that compile against it. |
| `EFT_SOURCE`, `RAID_REVIEW_SOURCE` | Some historical generators read a locally extracted Assembly-CSharp source tree or a Raid Review checkout. Check the project's generator for the expected layout. |

The public tree contains ORBIT-authored harnesses and selected fixtures. Some historical native scenarios, including parts of `NativeGhostHarness` and `SanitarPatrolHarness`, also need locally prepared game fixtures. Raw raid archives, game assemblies and extracted game source are separate inputs. Start with the portable suite when you have only the public checkout.
