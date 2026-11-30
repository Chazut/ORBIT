using System;
using System.Globalization;
using System.IO;
using System.Linq;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class WoodsLakeTests
{
    private static Vector3 ReadPoint(string value)
    {
        var n = value.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return new(n[0], n[1], n[2]);
    }

    internal static void Run(Action<bool, string> check)
    {
        var legs = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "WoodsLakePaths.txt"))
            .Where(row => !row.StartsWith("#")).Select(row => row.Split(' ').Select(ReadPoint).ToArray()).ToArray();
        var bank = legs[0][0];
        var exit = legs[^1][^1];
        check(WoodsLakeRoute.Between("Shoreline", bank, exit).Current == null
            && WoodsLakeRoute.Between("Woods", bank, bank + new Vector3(-120, 0, 0)).Current == null
            && WoodsLakeRoute.Between("Woods", new(-180, 0, 25), new(300, 0, 25)).Current == null,
            "a different map, same-bank exit or inland crossing uses ordinary navigation");

        Walk(legs, fullPath: false);
        Walk(legs.Reverse().Select(leg => leg.Reverse().ToArray()).ToArray(), fullPath: false);
        Walk(legs, fullPath: true);

        // Same result as the 17 failed local probes in the raid: a partial
        // path whose last corner is still at the actor's feet on the shore.
        NavMesh.Route = (from, to, path) =>
        {
            path.status = NavMeshPathStatus.PathPartial;
            path.corners = new[] { from, from };
            return true;
        };
        var search = new OperationRouteSearch();
        bool moved;
        do { moved = search.Find(bank, exit, out _, out _, floorAware: true); } while (search.Pending);
        check(!moved && search.PartialPaths > 0, "ordinary exfil probes reproduce the blocked bank");

        NavMesh.Route = (from, to, path) =>
        {
            path.status = NavMeshPathStatus.PathComplete;
            path.corners = new[] { from, to };
            return true;
        };
        search.Reset();
        var first = legs[0][^1];
        check(search.Find(bank, first, out var safe, out var final, allowedPoint: p => p.x < 50 || p.x > 60,
                onwardDestination: exit) && safe.Equals(first) && !final,
            "a complete shortcut crossing a danger strip cannot bypass the safe shore");
        search.Reset();
        check(search.Find(bank, first, out safe, out final, finalPoint: p => false,
                onwardDestination: exit) && safe.Equals(first) && !final,
            "a rejected exit interaction cannot be completed at a shoreline guide");

        void Walk(Vector3[][] route, bool fullPath)
        {
            var s = new Scenario(collider: false);
            s.Waypoints.RecordedMap = "woods";
            s.Car.Status = EExfiltrationStatus.RegularMode;
            s.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
            s.Exit.ExfilInteriorPosition = route[^1][^1];
            var bot = s.Add(true, route[0][0], ObjectiveStatus.None);
            var controller = new ExfilApproach(bot, s.Movement, s.Waypoints);
            NavMesh.Sampler = (point, _) => point;
            NavMesh.Route = (from, to, path) =>
            {
                var leg = route.FirstOrDefault(l => l[0].Equals(from) && l[^1].Equals(to));
                if (fullPath && from.Equals(route[0][0]) && to.Equals(route[^1][^1]))
                    leg = route.SelectMany(l => l).ToArray();
                path.status = leg == null ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
                // The failed native probes in the raid returned the shore near the actor.
                path.corners = leg ?? new[] { from, from };
                return true;
            };
            void Tick()
            {
                var before = NavMesh.PathQueries;
                Time.time += .1f;
                controller.Tick(true);
                check(NavMesh.PathQueries - before <= 3, "shore search respects the shared navigation slice");
            }

            Tick();
            if (fullPath)
            {
                check(s.Movement.Destination.Equals(route[^1][^1]) && NavMesh.PathQueries > 0,
                    "a complete native route to the exit takes priority over the shoreline guides");
                return;
            }
            var issued = 1;
            foreach (var leg in route)
            {
                for (var i = 0; i < 20 && s.Movement.Orders < issued; i++) Tick();
                check(s.Movement.Orders == issued && s.Movement.Destination.Equals(leg[^1]),
                    $"girlpee_ crosses the connected shore leg to {leg[^1]} in travel order");
                check(bot.Objective.Location == s.Exit && bot.Objective.Status == ObjectiveStatus.Moving
                    && bot.Bot.LeaveData.Removals == 0, "a shore waypoint cannot extract the bot");
                if (issued == 3)
                {
                    bot.IsActive = false;
                    Tick();
                    check(s.Movement.Orders == issued, "combat pauses shoreline travel");
                    bot.IsActive = true;
                    Tick();
                    issued++;
                    check(s.Movement.Orders == issued && s.Movement.Destination.Equals(leg[^1]),
                        "after combat the bot rejoins the shore route from its actual bank");
                }
                bot.Position = leg[^1] + (leg[^3] - leg[^1]).normalized * 8f;
                Tick();
                check(s.Movement.Orders == issued, "lookahead cannot turn early at a shore waypoint");
                bot.Position = leg[^1];
                Tick();
                issued++;
            }
            check(bot.Position.Equals(route[^1][^1]) && bot.Objective.Status == ObjectiveStatus.None,
                "only physical arrival hands back to local extraction");
        }
    }
}
