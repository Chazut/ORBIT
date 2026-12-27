# Contributing to ORBIT

We'd love more people to help shape ORBIT. Even a small fix or a reliable way to reproduce a bug can save us hours. If you're planning a bigger feature, let's talk it through in an issue before you sink hours into it.

## Opening a PR

1. Fork [ORBIT](https://github.com/Chazut/ORBIT) and start a topic branch from the latest [`contributors`](https://github.com/Chazut/ORBIT/tree/contributors). If you can't see it in your fork, run these commands from your clone.

   ```sh
   git fetch https://github.com/Chazut/ORBIT.git refs/heads/contributors
   git switch -c my-fix FETCH_HEAD
   ```

2. Keep the PR focused on one issue. Check the [repository rules](repo-rules.md) for the parts of ORBIT your change touches.
3. Push your branch to your fork. On GitHub, select **Chazut/ORBIT** as the base repository and **`contributors`** as the base branch. Use your topic branch as the source.

## What helps us review faster

We can usually review a PR faster when it **works on both SPT 4.1 and 5.0** and includes a focused test. A short example from a raid helps even more. For bug fixes, try to show the test failing before the change and passing afterwards.

Only have one version installed? Send what you have. Tell us which checks you ran and where you need a hand. For a version-specific fix, explain what should stay unchanged on the other version. Documentation changes only need the checks that make sense for them.

Start with the portable suite. It runs both targets without a game installation. The [testing guide](TESTING.md) covers the client and server builds, Fika and additional scenarios.

```sh
python tests/run-port-checks.py
```

## What counts as raid evidence?

A short clip, a few relevant log lines or a written comparison of what you saw before and after are all useful. Include the map, location, bot name, approximate raid time and Ghost Mode settings. For example, for a door fix in Dorms, show which door the bot opened, whether it got through and whether it resumed its route. Remove personal details before sharing.

### Copy into your PR

```text
What changed and why
How to reproduce it before and after
SPT 4.1  - build, tests and results
SPT 5.0  - build, tests and results
Raid evidence, if available
What still needs checking
```

[Chazut](https://github.com/Chazut) and [Fums](https://github.com/MrFums) review contributions and take responsibility for keeping ORBIT reliable and maintainable. Either of us may ask for changes, adapt your code to fit the project or decline a PR. We'll explain why and keep your credit if we use your work.
