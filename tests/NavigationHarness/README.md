# Navigation regression harness

Local tests, intentionally ignored by Git. Run `dotnet run --project tests/NavigationHarness -c Release`.

Airdrop arrival: append `-- --airdrop` for crate-root/child collider acceptance, real obstacle rejection,
strict and nav-snap arrivals, floor/distance limits, missing targets and scoped diagnostics. The shared
visibility helper and actual Goto action run against engine doubles; collider ownership and the ray target
are verified, but Unity physics and in-raid item transfer still need a real raid. The original Goto source
fails the crate-hit case when supplied via `-p:ActionSourceRoot=...`. Run
`python tests/NavigationHarness/check_airdrop_dashboard.py` for the corresponding log validations.

ArrivalPorts supplies inert extraction, telemetry and guard-sweep dependencies outside this test's scope.
It does not validate full extraction routing, guard job scheduling or combat simulation.

Compiles the real ActionManager, GotoObjectiveAction, GuardAction, waypoint/objective types and DangerZoneCarver with small engine doubles. Checks validated arrival before guard, cover outside the objective radius, dormant and awake bots, zero-distance dispatch, floor/line-of-sight gates, loot handover, exfil timer, internal action interruption, SAIN handover, changed targets and scaled danger-zone boxes.

The Synthetic_1123 reproduction starts 4.1 m from a 5 m POI with cover at 8 m. The simulated body advances 0.8 m per 0.2 s decision tick. The original actions switch back and forth across the arrival/guard thresholds, issuing 300 movement orders in 60 seconds without validating arrival or blacklisting the target. The corrected actions issue one objective order and one cover order, then hold the completed objective.

To reproduce the original behaviour, export the two action files from HEAD to a separate directory, pass its absolute path with `-p:ActionSourceRoot=...`, and append `-- --baseline` to the run command. Do not overwrite the working sources. This is a deterministic regression scenario, not a claim about Unity timing or validation in a real raid.
