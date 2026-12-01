using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class OldGasTests
{
    internal static void Run(Action<bool,string> check)
    {
        static Vector3 Point(string value)
        {
            var n = value.Split(',').Select(v => float.Parse(v,CultureInfo.InvariantCulture)).ToArray();
            return new Vector3(n[0],n[1],n[2]);
        }
        var legs = File.ReadLines(Path.Combine(AppContext.BaseDirectory,"OldGasPaths.txt"))
            .Where(s => !s.StartsWith("#")).Select(s => s.Split(' ').Select(Point).ToArray()).ToArray();
        var feet = legs[0][0];
        var exit = new Vector3(309.65f,-2f,-174.86f);
        var guide = OldGasApproach.From(feet);
        var stops = new List<Vector3>();
        while (guide.Current is { } stop) { stops.Add(stop); guide.Advance(stop); }
        var entrance = stops[stops.Count-1];
        check(stops.SequenceEqual(legs.Take(legs.Length-1).Select(leg => leg[^1])) && exit.Equals(legs[^1][^1]),
            "the fallback follows the verified connected landmarks from the Customs mesh");
        check(OldGasApproach.IsExit("bigmap",exit) && !OldGasApproach.IsExit("woods",exit)
            && !OldGasApproach.IsExit("bigmap",feet), "only Customs Old Gas uses the basement approach");
        check(OldGasApproach.From(entrance).Current == null && OldGasApproach.From(exit).Current == null,
            "a bot at the stairs or downstairs is left to the local extraction handler");
        var prev = new Vector3(282.70f,2.45f,-184.29f);
        var next = new Vector3(283.38f,1.94f,-189.64f);
        check(OperationRouteSearch.RetracesRecentLeg(feet,next,new[]{prev,feet})
            && !OperationRouteSearch.RetracesRecentLeg(feet,feet+new Vector3(20,0,0),new[]{prev,feet}),
            "a return along the fence is distinguishable from a new approach");

        foreach (var mode in new[]{"full","entrance","detour"})
        {
            var scene = new Scenario(collider:false);
            scene.Car.Status = EExfiltrationStatus.RegularMode;
            scene.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
            scene.Waypoints.RecordedMap = "bigmap";
            scene.Exit.ExfilInteriorPosition = exit;
            var bot = scene.Add(true, feet, ObjectiveStatus.None);
            var approach = new ExfilApproach(bot,scene.Movement,scene.Waypoints);
            var expected = mode == "full" ? new List<Vector3>{exit} :
                mode == "entrance" ? new List<Vector3>{entrance} : stops;
            NavMesh.Sampler = (point,_)=>point;
            foreach (var destination in expected)
            {
                NavMesh.Route = (from,to,path) =>
                {
                    bool ok = to.Equals(destination);
                    path.status = ok ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
                    path.corners = !ok ? new[]{from,from} : mode == "detour"
                        ? legs.Single(leg => leg[0].Equals(from) && leg[^1].Equals(to))
                        : new[]{from,to};
                    return true;
                };
                for (int i=0;i<100 && !scene.Movement.Destination.Equals(destination);i++)
                {
                    Time.time += .1f;
                    var queries = NavMesh.PathQueries;
                    approach.Tick(true);
                    check(NavMesh.PathQueries-queries<=3,"Old Gas navigation stays within the per-slice budget");
                }
                check(scene.Movement.Destination.Equals(destination), "Juvenolr_Slow reaches the next connected leg: "+mode+" "+destination);
                check(bot.Bot.LeaveData.Removals==0 && bot.Objective.Location==scene.Exit,
                    "an outside staging point cannot extract or change the exit");
                bot.Position=destination;
            }
            for (int i=0;i<3;i++) { Time.time+=.1f; approach.Tick(true); }
            check(bot.Objective.Status==ObjectiveStatus.None,"the local exit takes over at the destination: "+mode);
        }
    }
}
