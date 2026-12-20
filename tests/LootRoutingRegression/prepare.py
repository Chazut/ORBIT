"""Exercise the same completion and own-kill selection branches as the Unity client."""
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
strategy = (root / "Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs").read_text(encoding="utf-8-sig")
routing = (root / "Orbit/Systems/WaypointSystem.cs").read_text(encoding="utf-8-sig")

def method(source, signature):
    start = source.index(signature)
    end = source.index("\n    }", start) + len("\n    }")
    return source[start:end]

start = strategy.index("            case MainObjectiveType.LootValue:", strategy.index("    private void CheckMainCompletion("))
end = strategy.index("            case MainObjectiveType.Quest:", start)
generated = [
    "using Orbit.Entities; using Orbit.Navigation; using Orbit.Systems; using UnityEngine; using EFT.Interactive;",
    "namespace Orbit.Systems { public partial class WaypointSystem {",
    method(routing, "    internal Waypoint TryGetOwnKillCorpseForAgent("),
    method(routing, "    internal Waypoint TryGetNextOwnKillCorpseForAgent("),
    method(routing, "    private bool CanDiscoverCorpse("),
    method(routing, "    private static bool CanSeeCorpse("),
    method(routing, "    public Waypoint FindLootSplinterForFollower("),
    method(routing, "    private static bool MemberRejected("),
    method(routing, "    public Waypoint FindNearbySweepTarget("),
    "} }",
    "public sealed partial class Strategy(WaypointSystem waypointSystem) {",
    method(strategy, "    private bool TryHandleExtractionRally("),
    "public void Tick(Squad squad,MainObjective main,float now) { switch(main.Type) {",
    strategy[start:end], "} }",
    method(strategy, "    private bool IsLootCellCleaned("), "}",
]
Path(sys.argv[1]).write_text("\n".join(generated), encoding="utf-8")
