"""Run the portable ORBIT regressions against one or both SPT targets."""

import argparse
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[1]
CASES = {
    "GhostInventoryHarness": [()],
    "NativeLootPickupHarness": [()],
    "LootHandsHarness": [()],
    "LootLifecycleHarness": [(), ("--inventory",), ("--full-search",)],
    "LootDispatchHarness": [(), ("--corpse-escort",), ("--member-doors",)],
    "BackpackLootHarness": [()],
    "MagazineCompatibilityHarness": [()],
    "LootRoutingRegression": [()],
    "CorpseBeltRegression": [()],
    "WoodsInteractionRegression": [()],
    "DangerZonesHarness": [()],
    "ExtractionHarness": [()],
    "BotExclusionHarness": [()],
    "DoorNavMeshCleanupHarness": [()],
    "DoorSelectionHarness": [()],
    "GhostDetectionHarness": [()],
    "GhostEncounterHarness": [()],
    "GhostWeaponVisualHarness": [()],
    "GroundPlacementHarness": [(), ("--raid165",)],
    "NavigationHarness": [("--airdrop",)],
    "LootProgressHarness": [()],
    "MemberAccessHarness": [()],
    "SpawnContactHarness": [()],
}


def select_source(source, version):
    """Resolve SPT5 for text-based method extractors. Leave other guards to C#."""
    enabled, stack, lines = True, [], []
    for line in source.splitlines(keepends=True):
        directive = line.partition("//")[0].strip()
        if directive.startswith("#if "):
            platform = directive in ("#if SPT5", "#if !SPT5")
            stack.append((platform, enabled))
            if platform:
                enabled = enabled and ((version == "5.0") == (directive == "#if SPT5"))
                continue
        elif directive.startswith("#elif ") and stack[-1][0]:
            raise ValueError("The portable runner supports #if SPT5 with #else only")
        elif directive == "#else" and stack[-1][0]:
            enabled = stack[-1][1] and not enabled
            continue
        elif directive == "#endif":
            platform, enabled = stack.pop()
            if platform:
                continue
        if enabled:
            lines.append(line)
    if stack:
        raise ValueError("Unbalanced C# conditional directives")
    return "".join(lines)


def prepare_tree(root, version):
    # Several harnesses write generated methods beside their fixtures. Keep them out
    # of the checkout and never reuse a generated method from the other target.
    ignore = shutil.ignore_patterns("obj", "bin", "__pycache__", "*.Generated.cs", "*.g.cs")
    shutil.copy2(ROOT / "Orbit.sln", root)
    for name in ("Orbit", "Orbit.Server", "Shared"):
        shutil.copytree(ROOT / name, root / name, ignore=ignore)
        for path in (root / name).rglob("*.cs"):
            source = path.read_text(encoding="utf-8-sig")
            if "SPT5" in source:
                path.write_text(select_source(source, version), encoding="utf-8")
    tests = root / "tests"
    tests.mkdir()
    for name in ("Directory.Build.props", "HarnessPaths.cs"):
        shutil.copy2(ROOT / "tests" / name, tests)
    for name in (*CASES, "PortDoubles"):
        shutil.copytree(ROOT / "tests" / name, tests / name, ignore=ignore)
    # These three fixtures ship with the tests. Other generated files are local build outputs.
    for fixture in ("NativeGhostHarness/SniperTypePolicy.Generated.cs",
                    "GroundPlacementHarness/Fallback.Generated.cs",
                    "LootDispatchHarness/Exfil.Generated.cs"):
        (tests / fixture).parent.mkdir(exist_ok=True)
        shutil.copy2(ROOT / "tests" / fixture, tests / fixture)


def run_cases(root, version, cases):
    prepare_tree(root, version)
    passed = 0
    for name, scenarios in cases.items():
        project = root / "tests" / name / (name + ".csproj")
        for index, flags in enumerate(scenarios):
            label = " ".join((name, *flags))
            print(f"Running {label} on SPT {version}", flush=True)
            cmd = ["dotnet", "run", "--project", str(project), "-c", "Release", f"-p:SPTVersion={version}"]
            if index:
                cmd.append("--no-build")
            result = subprocess.run([*cmd, "--", *flags], cwd=root)
            if result.returncode:
                print(f"Failed on SPT {version}: {label}", file=sys.stderr)
                return result.returncode
            passed += 1
    if len(cases) == 1:
        print(f"SPT {version} passed all scenarios in {next(iter(cases))}.", flush=True)
    else:
        print(f"SPT {version} passed {passed} cases across {len(cases)} harnesses.", flush=True)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--spt-version", choices=("4.1", "5.0"), help="Run both versions by default.")
    parser.add_argument("--harness", choices=CASES, help="Run one harness with all its scenarios.")
    args = parser.parse_args()
    if not shutil.which("dotnet") or not shutil.which("python"):
        print("Put dotnet (.NET 10 SDK) and python (Python 3) on PATH.", file=sys.stderr)
        return 2
    cases = {args.harness: CASES[args.harness]} if args.harness else CASES
    versions = [args.spt_version] if args.spt_version else ["4.1", "5.0"]
    for version in versions:
        with tempfile.TemporaryDirectory(prefix=f"orbit-{version}-") as folder:
            result = run_cases(Path(folder), version, cases)
            if result:
                return result
    return 0


if __name__ == "__main__":
    sys.exit(main())
