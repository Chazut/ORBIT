using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

internal static class SwitchApproachTests
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
        void Reset()
        {
            Physics.Blocked = Physics.Roof = false; Physics.BlockQuery = null; Physics.DetailedQuery = null; Physics.HitCollider = null;
            NavMesh.PathQuery = null; NavMesh.Result = null; NavMesh.Route = null; NavMesh.Calls = 0;
            NavMesh.Reachable = true; NavMesh.SampleOk = true; NavMesh.SampleOffset = default;
            Time.time = 1; Time.frameCount = 0; ServerConfig.MultiStep = new();
        }
        foreach (var warehouse in new[] { true, false })
        {
            Reset();
            var lever = new Switch { Id = warehouse ? "custom_DesignStuff_00034" : "autoId_00632_EXFIL",
                transform = new() { position = warehouse ? new(352.230316f, 2.614589f, -40.805283f) : new(-60.76f, -5.55f, 78.23f) } };
            var fixture = new CatalogFixture();
            OperationStep Make(WorldInteractiveObject obj) => warehouse ? fixture.Warehouse(obj) : fixture.Hermetic(obj);
            var step = Make(lever);
            Check(step.SwitchApproach.HasValue, "known scene switch has a separate standing point");
            var standing = step.SwitchApproach.Value;
            var reference = warehouse ? new Vector3(352.194763f, 1.23055232f, -39.12735f) : new(-60.28271f, -7.04171944f, 76.82604f);
            Check(Vector3.Distance(standing, reference) > .19f && Vector3.Distance(standing, reference) < .21f, "small horizontal offset from reference");
            Check(Math.Abs(standing.y - reference.y) < .001f, "reference floor preserved");
            Check(step.Position == lever.transform.position, "physical switch remains objective and interaction target");
            var moved = new Switch { Id = lever.Id, transform = new() { position = lever.transform.position + new Vector3(20, 0, 0) } };
            Check(!Make(moved).SwitchApproach.HasValue, "relocated map object ignores obsolete approach");
            moved.transform.position = lever.transform.position + Vector3.up * 3;
            Check(!Make(moved).SwitchApproach.HasValue, "different floor variant ignores obsolete approach");
            Check(!Make(new Door { Id = lever.Id, transform = lever.transform }).SwitchApproach.HasValue, "non-switch cannot inherit switch approach");

            var origin = standing + new Vector3(-8, 0, -7);
            var wall = new Collider { name = "cabinet wall" };
            // Multiple nearby surfaces, but only a narrow patch has a clear view of the switch.
            NavMesh.SampleQuery = (p, r) => (true, new Vector3(p.x, standing.y, p.z));
            Physics.DetailedQuery = (p, d, l, m) => (Math.Abs(p.x - standing.x) > .15f || Math.Abs(p.z - standing.z) > .15f, wall);
            var old = new OperationRouteSearch(); bool found; Vector3 point; bool final; int frames = 0;
            do {
                var calls = NavMesh.Calls;
                found = old.Find(origin, OperationSwitchReach.TargetPosition(lever), out point, out final,
                    floorAware: true, finalPoint: step.InteractionCheck, localAccess: true);
                Check(NavMesh.Calls - calls <= 3 && ++frames < 50, "baseline search bounded");
            } while (old.Pending);
            Check(!found || !final, "baseline pivot sampling misses the narrow standing patch");

            var waypoints = new WaypointSystem(); waypoints.Setup([]);
            var squad = new Squad(); var actor = new Agent { Squad = squad, Position = origin }; squad.Members.Add(actor);
            var search = new OperationRouteSearch();
            Check(waypoints.TryOperationPoint(actor, step, search, out point, out final, 0, []) && final && point == standing,
                "standing point reaches valid narrow patch on complete path");
            Check(search.Diagnostics.Contains("groundedTarget=True"), "route identifies grounded search");

            // First point unusable, an adjacent horizontal point remains valid.
            Physics.DetailedQuery = null;
            var alternate = standing + new Vector3(.25f, 0, 0);
            NavMesh.SampleQuery = (p, r) => (Vector3.Distance(p, alternate) < .01f, alternate);
            search.Reset();
            Check(waypoints.TryOperationPoint(actor, step, search, out point, out final, 0, []) && final && point == alternate,
                "small horizontal alternative is tried without changing floor");

            foreach (var blockedFirst in new[] { "wall", "partial" })
            {
                NavMesh.SampleQuery = (p, r) => (true, new Vector3(p.x, standing.y, p.z));
                Physics.DetailedQuery = blockedFirst == "wall" ? (p, d, l, m) => (Math.Abs(p.x - standing.x) < .01f, wall) : null;
                NavMesh.PathQuery = (a, b, path) => {
                    var partial = blockedFirst == "partial" && Vector3.Distance(b, standing) < .01f;
                    path.status = partial ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
                    path.corners = partial ? [a, a + new Vector3(1, 0, 0)] : [a, b]; return true;
                };
                search.Reset(); var calls = NavMesh.Calls;
                Check(waypoints.TryOperationPoint(actor, step, search, out point, out final, 0, []) && final && point == alternate,
                    "unusable first candidate yields to reachable alternative: " + blockedFirst);
                Check(NavMesh.Calls - calls <= 3, "alternative stays inside shared slice budget");
            }

            foreach (var invalid in new[] { "wall", "floor", "partial", "invalid", "missing", "disabled" })
            {
                Physics.DetailedQuery = invalid == "wall" ? (a, d, l, m) => (true, wall) : null;
                NavMesh.SampleQuery = (p, r) => (invalid != "missing", standing + Vector3.up * (invalid == "floor" ? 1.2f : 0));
                NavMesh.PathQuery = (a, b, path) => {
                    path.status = invalid == "partial" ? NavMeshPathStatus.PathPartial
                        : invalid == "invalid" ? NavMeshPathStatus.PathInvalid : NavMeshPathStatus.PathComplete;
                    path.corners = invalid == "partial" ? [a, a + new Vector3(1, 0, 0)] : [a, b]; return true;
                };
                lever.Collider = invalid == "disabled" ? new Collider { enabled = false } : null;
                search.Reset(); frames = 0;
                do {
                    var calls = NavMesh.Calls;
                    found = waypoints.TryOperationPoint(actor, step, search, out point, out final, 0, []);
                    Check(NavMesh.Calls - calls <= 3 && ++frames < 50, "invalid standing candidate bounded");
                    Check(!found || !final, "invalid standing candidate never grants final interaction: " + invalid);
                } while (search.Pending);
            }
            lever.Collider = null; Physics.DetailedQuery = (a, d, l, m) => (true, wall);
            step.InteractionCheck(standing);
            var candidate = step.CandidateDiagnostics;
            Check(candidate.Contains("reason=obstructed") && candidate.Contains("cabinet wall"), "candidate preserves actual blocker");
            step.CanInteract(origin + new Vector3(-100, 0, 0));
            Check(step.CandidateDiagnostics == candidate && step.ReachDiagnostics.Contains("too-far"), "movement recheck cannot overwrite candidate evidence");

            Reset(); NavMesh.SampleQuery = (p, r) => (Vector3.Distance(p, standing) < r, standing);
            var definition = new OperationDefinition { Id = warehouse ? "zb013" : "hermetic", Power = lever };
            definition.Steps.Add(step);
            var plan = new OperationPlan(definition, false); var other = new OperationPlan(definition, false);
            Check(plan.Current.SwitchApproach == standing && other.Current.SwitchApproach == standing, "plan clone preserves standing point");
            Check(plan.Current.CandidateDiagnostics.Contains("not-tested"), "new squad starts with isolated diagnostics");
            plan.Begin(squad); int doorOpens = 0; waypoints.OpenRushDoor = (a, d) => { doorOpens++; return false; };
            for (int i = 0; i < 200 && plan.Active; i++) {
                Time.time += .05f; Time.frameCount++; var calls = NavMesh.Calls;
                plan.Tick(squad, waypoints, false); waypoints.PumpWork();
                Check(NavMesh.Calls - calls <= 3, "full anchored plan shares path budget");
                if (actor.Objective.Location is {} leg) {
                    Check(leg.Position == standing, "operator ordered to ground point in front of switch");
                    actor.Position = leg.Position; actor.Objective.Status = ObjectiveStatus.Finished;
                }
            }
            Check(plan.Status == "completed" && lever.Interactions == 1 && doorOpens == 0, "native lever interaction after approach, no door invented");
        }
        Reset(); NavMesh.SampleQuery = null;
        Console.WriteLine($"PASS {checks} authored switch approach checks");
    }
}
