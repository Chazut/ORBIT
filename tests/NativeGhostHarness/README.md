This historical harness needs locally prepared native fixtures. See the [developer test guide](../../TESTING.md) for the checks that run directly from a public clone. With the fixtures in place, run `dotnet run --project tests/NativeGhostHarness -c Release`.

This harness compiles the production native ghost bridge against small engine API doubles.
It checks native route completion and successive orders, pause preservation, fight pinning,
optional hunt adapter ticks, rejection of unsupported actions, and cleanup. HarmonyX applies the
production movement and SAIN cleanup patches to engine doubles.

The RUAF regression uses BSG's actual last-corner target semantics: a partial route ends close to
the bot while the requested regroup destination is far away. Checks cover retries while asleep,
replacement and cancellation of orders, bounded relocation across a disconnected seam, query
budgets, missing patches and relocation rejection for visibility, proximity, walls, doors,
danger volumes, occupied landings, height changes and excessive distance.

Checkpoint and RoguesVRaiders contract doubles exercise the production optional adapter:
registration and cover requirements, original move/wait/move orders, faction-specific action
allowlists, RvR order deduplication after body deactivation, phase transitions, simulated fight
suspension, and removal of native state. Hunt ownership checks cover legacy UNTAR markers,
takeover ON/OFF, explicit faction ids and unidentified hunts. These doubles model the mod APIs;
they do not execute the installed mod's actual brain implementation.

Unity physics, NavMesh geometry, Harmony patch composition and the actual native brains still
require validation in SPT. A passing harness is not evidence of correct behaviour in a raid.

The overlapping RUAF regression places two sleeping followers on the same broken
navmesh seam. Both must resume their native route without waking. Separation checks
cover group identity, hostility, missing player bridges, fight pinning, moving away
without crossing the other bot, short distance, walls, doors, occupied landings,
danger, player distance/visibility and nearby awake bots.
# Lighthouse native route recovery

The harness also applies the actual waypoint/postfix and Glukhar diagnostic patches via Harmony.
It covers routes issued before and during sleep, preserving authored corners until a blockage,
partial paths retaining their requested goal, late arrival radii, route identity replacement,
explicit stops, decision changes, author pauses, simulated fights, invalid paths and deferred
body operations. Glukhar callbacks preserve original results, never invoke the chooser twice,
and limit reports while counting repeated selections and way changes. Engine doubles are not
a substitute for Unity/NavMesh validation in a raid.

The Customs regroup regression reproduces eight failed local rescues, checking
that landings are not reused or allowed to drift, and that a complete path with
a blocked initial segment is rejected before relocation. MoreBotsAPI contract
doubles exercise the original selector, the three-second regroup arrival/wait
rules, invalid candidates, component replacement, query budgets, pauses and
simulated fights. Only native arrival releases the leader after the follower
walks; refreshing a point never clears the mod's regroup flags.

The later Lighthouse regression preserves the original zigzag goal through actual Harmony
prefix/finalizer scopes, including awake orders, nested bots and exceptions. It reproduces
an endpoint 6 cm short of the goal, strict arrival boundaries and very small remaining
tolerances. Path radii are restored on wake/cleanup; native pauses, stops and simulated
fights remain effective. Partial recovery must leave the local rescue area and make progress
toward the original goal, with repeated frontiers and unsafe routes rejected. Follower
arrival diagnostics retain native results, out-distances and one-minute throttling.


Door and teardown regression (raid 107): 1162 native checks. Harmony entry points keep the
original route while a world door opens, wait for its leaf angle, share a group's opening,
and preserve real-combat wakes and simulated-fight pauses. Locked, special, breach, failed
and timed-out doors cannot be forced open. Disposed movers/controllers and empty paths
cannot retain registries into the next raid. Zryachiy only sleeps already prone at peaceful
native cover; physical posture attempts and unsupported decisions require wake. Segment
projection and repeated-boundary reports are rate limited. These are engine API doubles;
actual Unity animation, raid teardown and Fika clients still require in-game validation.

Reserve patrol regression (raid 111): the installed game's decompiled PatrollingAlternative
executes against engine doubles with the production Harmony guards. Passive walking and sitting
retain their own waits and goals; unsafe arrivals and same-tick point replacements defer before
consuming pending drop/heal state. Physical leaf actions, unknown scripts, stale Partizan point
metadata, patch-shape failure, bounded diagnostics and guard allocations are covered. The engine
doubles do not validate Unity animations, actual item transactions or live squad behaviour.
