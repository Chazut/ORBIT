# ORBIT repository rules

These notes are for maintainers, contributors and any coding assistants working on ORBIT. If you're opening a PR, start with the [contribution guide](contribution-rules.md).

## Where changes go

| Branch | Purpose |
| --- | --- |
| `main` | Stable releases. |
| `dev` | Integration and testing for the next release on both SPT versions. |
| `contributors` | Base for community PRs. Maintainers bring reviewed changes into `dev`. |
| `fums` | Fums can send PRs from his fork here, then open a PR from this branch into `dev`. |

[Chazut](https://github.com/Chazut) and [Fums](https://github.com/MrFums) look after the quality and long-term maintenance of ORBIT. Either of us can request changes, adapt a contribution or decline it. Keep the author's credit and explain significant changes in the PR.

Before starting a larger change, check open PRs to avoid duplicating work. Coordinate changes to shared behavior, defaults and public APIs. Fums can review SPT 5-specific fixes independently. A maintainer with write access handles the merge.

Keep `contributors` current with `dev`. Bring accepted work back into `dev` promptly so the next contributor starts from tested code. Keep unrelated refactors, version bumps and packaging changes out of gameplay PRs.

## One codebase, two builds

- SPT 4.1 uses Mono. SPT 5.0 uses IL2CPP. Share the gameplay logic and isolate engine or API differences behind small helpers or `#if SPT5`. The build sets the symbol.
- For a platform-specific bug, explain why the other version behaves differently. Before release, build both targets and check that the other version still works.
- If you touch a patch on SPT 5, verify the game actually calls it. A successful patch registration alone doesn't show that a bot used it.

## What to check in ORBIT

- ORBIT handles objectives, travel, looting, extraction and Ghost Mode. Check the handoff to combat AI and respect [per-bot control and sleep settings](BOT_CONTROL_API.md). SPT 5 must also work without SAIN.
- If a change affects a running action, check what happens when the bot enters combat, sleeps, wakes up or loses its target. Release stale loot reservations and prevent a late callback from completing a second transfer.
- Preserve existing presets and custom zones. Check the client and server agree after saving and reopening a setting. Keep [Fika](docs/Fika.md) optional for players.
- When changing a frequently called method, compare similar raids with the same awake bot count and Ghost settings. Avoid repeated map scans and skip diagnostic work when Quiet logging is on.

## Before handing off

Use the [build and test guide](TESTING.md). Add a regression test for the reported case and record what you actually ran on each target. Separate automated results from live raid observations. If you're using an AI assistant, give it both guides and check its changes and test results yourself.

Keep personal configs, profiles, game files, build output and raw raid logs out of commits. Share a small, anonymized excerpt when it helps reproduce a problem.
