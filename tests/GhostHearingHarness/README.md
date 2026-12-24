Set `RAID_REVIEW_SOURCE` to the RaidReview source checkout containing `Client/`.
Run `dotnet run --project tests/GhostHearingHarness -c Release` to prepare and test the extracted sources.
For dashboard checks, set `ORBIT_DASHBOARD_SOURCE` to the directory containing `parse_log.py`
if it is outside this checkout, then run `python tests/GhostHearingHarness/check_integration.py`.

On SPT 5, native Black Division and RUAF use the vanilla sound ranges. RUAF hunters
retain the legacy faction ranges and share the UNTAR hunters setting. The harness
checks the client defaults for six legacy fields that the server does not expose.

The generator extracts the current production hearing methods, public telemetry
queue and RaidReview conversion. Engine doubles cover separated shooters, per-gun
suppression, source snapshots, one roll per fight, cooldowns, expiration and the
selected coordinates through RR conversion. Source selection is checked for
allocations and repeated weapon lookups. These checks do not validate Unity audio,
navigation or a live raid.
