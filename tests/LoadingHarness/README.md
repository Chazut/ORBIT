# Loading preparation regression harness

Run `python tests/LoadingHarness/prepare.py`, then
`dotnet run --project tests/LoadingHarness -c Release` and
`python tests/LoadingHarness/check_dashboard.py`.

The generator extracts the unchanged method bodies from baseline 29db64f and the
current waypoint gatherer. Production LoadingPathProbe, LoadingCoverQuery,
LoadingSceneInventory and LoadingProfile are compiled directly.

Deterministic Unity doubles exercise complete/partial/invalid and detoured paths,
different heights, duplicate targets, long corner arrays and both possible buffer
overflow conventions. 900 waypoint comparisons require the same ordered covers,
cover metadata, doors, arrival radius and positions as before. Separate tests cover
voxel order/boundaries, per-point cache reset, length thresholds, scene filters,
nested/failed loading scopes and next-raid inventory isolation.

Allocation and call counts describe this fixture only. It cannot measure native
Unity navigation cost, actual map geometry or loading time. The production
`LOAD PROFILE` report must confirm real timing on the next user-started raid.
