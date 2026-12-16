using System;
using System.Collections.Generic;
using Orbit.Navigation;
using UnityEngine;

internal static class ShurikLootTests
{
    internal static void Run(Action<bool,string> Check)
    {
        // Woods, Shurik, container 145. Replay all recorded refusal times and origins.
        var ledge = new MemberWaypointRejections();
        var feet = new Vector3(1, 1, 1);
        var paper = new Vector3(3, 3, 3);
        Check(ledge.RejectEdge(466, feet, 474, paper) && !ledge.RejectEdge(466, feet, 475, paper) &&
              !ledge.BlockedApproach(466, feet, 476), "a single refusal is temporary");
        Check(!ledge.Contains(466, feet, 484) && ledge.RejectEdge(466, feet, 485, paper) &&
              ledge.BlockedApproach(466, feet, 681), "Customs paper stops pinning the full sweep on the second refusal");
        Check(!ledge.BlockedApproach(466, new Vector3(8, 1, 1), 681), "a different approach remains eligible");
        ledge.AccessOpenedNear(paper);
        Check(!ledge.Contains(466,feet,682), "nearby door reopens the approach");
        var failures = new MemberWaypointRejections();
        var previous = new MemberWaypointRejections();
        var target = new Vector3(-705, 8, 100);
        int before = 0, after = 0;
        void Replay(float x, float y, params float[] times)
        {
            var origin = new Vector3(x, y, 102.04f);
            foreach (float at in times)
            {
                if (previous.Reject(145, origin, at)) before++;
                if (failures.RejectLootRoute(145, origin, target, at)) after++;
            }
        }
        Replay(-704.72f, 8.10f, 538.6f,555f,570.3f,585.6f,602.1f,618f,633.3f,648.6f,663.9f,679.7f,
            695f,710.3f,726.1f,741.4f,756.7f,772.5f,788.7f,804.5f,819.8f,835.7f,851.5f,866.9f,
            882.1f,897.5f,912.8f,928.2f,943.4f,958.8f,974f,989.4f,1004.9f,1020.3f,1035.7f,
            1051.5f,1066.8f,1082.2f,1098f,1113.3f,1128.6f,1144.6f,1161.1f);
        Replay(-704.72f, 8.15f, 1177f,1192.4f,1207.8f);
        Replay(-712.72f, 8.01f, 1218f,1233.9f,1249.2f,1264.6f,1279.8f,1295.2f);
        Replay(-718.72f, 7.92f, 1303.3f,1318.9f,1334.4f);
        Check(before == 53 && after == 3, "Shurik retries only from the three distinct approaches");
        var last = new Vector3(-718.72f, 7.92f, 102.04f);
        failures.AccessOpenedNear(new Vector3(300, 8, 100));
        var excluded = new HashSet<int>();
        failures.AddTo(excluded, last, 1400);
        Check(excluded.SetEquals(new[]{145}) && !new MemberWaypointRejections().Contains(145,last,1400),
            "both pickers exclude only that member's target despite an unrelated door opening");
        failures.AccessOpenedNear(target);
        Check(!failures.Contains(145,last,1400), "opening access to the crate releases it immediately");
        Console.WriteLine($"Woods Shurik: {before} -> {after} attempts in the recorded sequence.");
    }
}
