# Loading preparation regression harness

Run `dotnet run --project tests/LoadingHarness -c Release` from a checkout with
Git history. The build extracts the waypoint creation and cover methods from
revision `29db64f` and from the current checkout. The harness compares 900
waypoints, including the ordered covers, door hints, arrival radii, positions,
navigation calls and corner-array counts.

The public 3.5.0 gatherer uses the original cover scan. On a branch containing
the loading profiler and reusable cover query, the project also exercises the
voxel cache, long paths, reused scene scans and profiler lifetimes, and checks
for fewer path calls and allocations. The optional dashboard check is
`python tests/LoadingHarness/check_dashboard.py`.

Allocation and call counts describe this fixture only. It cannot measure native
Unity navigation cost, actual map geometry or loading time. The production
`LOAD PROFILE` report must confirm real timing on the next user-started raid.
