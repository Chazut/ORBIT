# Moving squad watch

Run `dotnet run --project tests/SquadTravelHarness -c Release` from the repository root.

The harness compiles the production SquadTravel, SquadTravelMotion and LookSystem sources. It extracts the actual native input transform from MovementSystem.cs. Geometry, time and bot objects are engine doubles. Coverage includes opposite lanes, both flanks/rear, world movement while facing backwards, a moving body around a corner through arrival, obstacles/disconnected mesh/wrong floor, combat/interaction/ghost/sprint handoff, path changes, missing teammates, bounded probes, logging and hot-path allocation.

Two replay snapshots from Customs exercise guarded and moving teammates occupying the same spot. The harness checks that one walks clear while its objective and route remain intact.

It does not run Unity physics or animations. Validate the displayed strafing/backwards gait and squad appearance in a real raid. The older MovementRecoveryHarness keeps the new optional steering boundary transparent while testing the existing movement/recovery pipeline.
