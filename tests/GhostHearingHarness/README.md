Run `python tests/GhostHearingHarness/prepare.py`, then
`dotnet run --project tests/GhostHearingHarness -c Release` and
`python tests/GhostHearingHarness/check_integration.py`.

The generator extracts the current production hearing methods, public telemetry
queue and RaidReview conversion. Engine doubles cover separated shooters, per-gun
suppression, source snapshots, one roll per fight, cooldowns, expiration and the
selected coordinates through RR conversion. Source selection is checked for
allocations and repeated weapon lookups. These checks do not validate Unity audio,
navigation or a live raid.
