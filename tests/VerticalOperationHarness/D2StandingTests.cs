using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class D2StandingTests
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        Time.time = 1; Time.frameCount = 0; ServerConfig.MultiStep = new();
        Physics.Blocked = Physics.Roof = false; Physics.BlockQuery = null; Physics.DetailedQuery = null; Physics.HitCollider = null;
        NavMesh.Route = null; NavMesh.Result = null; NavMesh.Calls = 0;
        var gate = new Switch { Id = "00453", transform = new() { position = new(-117.449867f, -16.9842987f, 168.546936f) } };
        var step = new CatalogFixture().D2(gate);
        var entry = new Vector3(-117.48f, -14.51f, 22.38f);
        // The catalog's D2 chain applies these fields after binding its scene steps.
        step.Underground = true; step.Entry = entry;
        Check(step.SwitchApproach.HasValue, "recorded gate accepts ground approach");
        var stand = step.SwitchApproach.Value;
        Check(Math.Abs(Vector3.Distance(stand, new(-116.5f, -18.4f, 169.3f)) - .2f) < .001f, "reference shifted 20cm horizontally");
        Check(stand.y == -18.4f && OperationRoutePolicy.InD2Bunker(stand), "ground point remains in D2 bunker");
        Check(step.Position == gate.transform.position, "interaction target stays on physical button");
        Check(step.CanInteract(stand), "ground point within unchanged physical reach limits");
        var waypoints = new WaypointSystem(); waypoints.Setup([]);
        var squad = new Squad(); var actor = new Agent { Position = entry, Squad = squad }; squad.Members.Add(actor);
        var search = new OperationRouteSearch();
        bool Find(out Vector3 point, out bool final)
        {
            bool found; int slices = 0;
            do {
                var before = NavMesh.Calls;
                found = waypoints.TryOperationPoint(actor, step, search, out point, out final, 0, []);
                Check(NavMesh.Calls - before <= 3 && ++slices < 150, "D2 search keeps bounded shared work");
            } while (search.Pending);
            return found;
        }
        NavMesh.SampleQuery = (p, r) => (true, p);
        NavMesh.PathQuery = (a, b, path) => { path.status = NavMeshPathStatus.PathComplete; path.corners = [a, b]; return true; };
        Check(Find(out var point, out var final) && final && point == stand, "connected bunker route selects authored standing point");
        var surface = new Vector3(-114.97f, 3.34f, 152.98f);
        NavMesh.PathQuery = (a, b, path) => { path.status = NavMeshPathStatus.PathComplete; path.corners = [a, surface, b]; return true; };
        search.Reset();
        Check(!Find(out _, out _), "surface detour rejected even with valid underground endpoint");
        NavMesh.SampleQuery = (p, r) => (true, surface);
        NavMesh.PathQuery = (a, b, path) => { path.status = NavMeshPathStatus.PathComplete; path.corners = [a, b]; return true; };
        search.Reset();
        Check(!Find(out _, out _), "surface samples cannot become D2 approach orders");
        // A squad still above ground first receives the bunker entry, not gate interaction permission.
        actor.Position = new(-117.48f, 4, 22.38f);
        NavMesh.SampleQuery = (p, r) => (true, p);
        search.Reset();
        Check(Find(out point, out final) && !final && point == entry, "surface start routes to bunker entry first");
        actor.Position = entry;
        var def = new OperationDefinition { Id = "d2", Power = new Switch { DoorState = EDoorState.Open } };
        def.Steps.Add(step);
        var plan = new OperationPlan(def, false); plan.Begin(squad);
        Check(plan.Current.Underground && plan.Current.SwitchApproach == stand, "plan keeps both anchor and underground scope");
        for (int i = 0; i < 100 && plan.Active; i++) {
            Time.time += .05f; Time.frameCount++; var before = NavMesh.Calls;
            plan.Tick(squad, waypoints, false); waypoints.PumpWork();
            Check(NavMesh.Calls - before <= 3, "D2 activation plan shares work budget");
            if (actor.Objective.Location is {} leg) {
                Check(leg.Position == stand, "D2 actor approaches the ground point");
                actor.Position = leg.Position; actor.Objective.Status = ObjectiveStatus.Finished;
            }
        }
        Check(plan.Status == "completed" && gate.Interactions == 1, "native gate interaction after grounded arrival");
        NavMesh.PathQuery = null; NavMesh.SampleQuery = null; NavMesh.Calls = 0;
        Physics.Blocked = Physics.Roof = false;
        Console.WriteLine($"PASS {checks} D2 grounded approach and underground route checks");
    }
}
