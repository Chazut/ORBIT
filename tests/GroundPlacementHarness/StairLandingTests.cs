using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class StairLandingTests
{
    internal static void Run(Action<bool, string> check)
    {
        // Shoreline west fire escape. The last two boxes differ in height by one step
        // and a vertical ray can pass between them at the top corner.
        var west = new Vector3(-203.79747f, 7.3711133f, -101.50863f);
        var heading = new Vector3(-.86282f, 0, .50551f);
        Physics.Reset();
        NavMesh.Available = true;
        NavMesh.Sampler = null;
        Physics.FloorY = 7.39761f;
        foreach (var rise in new[] { .3068f, .55f })
        {
            Physics.Support = (origin, radius) =>
            {
                var d = Vector3.Dot(origin - west, heading);
                if (radius == 0 && MathF.Abs(d) < .01f) return null;
                var y = 7.17518f + (d >= .01f || radius > 0 ? rise : 0f);
                return new RaycastHit { point = new Vector3(origin.x, y, origin.z),
                    normal = Vector3.up, distance = origin.y - y - radius };
            };
            foreach (var direction in new[] { heading, heading * -1f })
            {
                var bot = new Player { Position = west - direction * .30f };
                check(BotGroundPlacement.IsLedgeAhead(bot, direction, .45f, out _, out _) == (rise > .4f),
                    "Resort joint can span one step in either direction, never a large drop");
            }
        }

        // Customs, Abandoned Lab. The centre ray reaches the lower storey through
        // a gap between colider_ladder2 and custom_Abandoned_Lab_exterior_COLLIDER.
        var seam = new Vector3(81.35914f, 4.64286f, -143.7025f);
        var across = new Vector3(-0.16f, 0f, -0.42f).normalized;
        foreach (var direction in new[] { across, across * -1f })
        foreach (var lookahead in new[] { .45f, .75f })
        foreach (var sample in new[] { 1, 2, 3 })
        {
            var player = new Player { Position = seam - direction * (lookahead * sample / 3f) };
            bool Refuses(string mode, out string why)
            {
                Physics.Reset();
                Physics.FloorY = seam.y;
                NavMesh.Available = mode != "off-mesh" && mode != "unsafe-drop";
                NavMesh.Sampler = mode == "other-level" ? (p, r) => p - Vector3.up * 3.19f : null;
                Physics.Support = (origin, radius) =>
                {
                    float d = Vector3.Dot(origin - seam, across);
                    bool forward = Vector3.Dot(direction, across) * d > 0;
                    var normal = Vector3.up;
                    float y = d < 0 ? 4.64473f : 4.66481f;
                    if (mode == "level") y = seam.y;
                    else if (MathF.Abs(d) < .005f)
                    {
                        if (radius == 0) y = mode == "unsafe-drop" ? seam.y - 1.1f : 1.45278f;
                        else if (mode == "wide") return null;
                        else if (mode == "wall") normal = across;
                        else if (mode == "other-floor") y = 1.45278f;
                        else normal = new Vector3(.21f, .96f, .18f);
                    }
                    else if (MathF.Abs(d) < .14f)
                    {
                        if (d > 0 && d < .06f || d < 0 && d > -.015f) return null;
                        if (mode == "void" && forward || mode == "behind" && !forward) return null;
                        if (mode == "drop" && forward) y -= .32f;
                        if (mode == "steep" && forward) normal = across;
                    }
                    return new RaycastHit { point = new Vector3(origin.x, y, origin.z),
                        normal = normal, distance = origin.y - y - radius };
                };
                return BotGroundPlacement.IsLedgeAhead(player, direction, lookahead, out _, out why);
            }
            check(!Refuses("level", out _) && Physics.Spheres == 0 && Physics.Rays == 3, "flat path has no extra casts");
            check(!Refuses("seam", out var reason) && reason == null, $"Customs landing sample {sample} at {lookahead}");
            check(Refuses("unsafe-drop", out reason) && reason == "unsafe-drop", "measured drops still require a safe landing");
            foreach (var mode in new[] { "void", "behind", "off-mesh", "other-level", "wide", "wall", "other-floor", "drop", "steep" })
                check(Refuses(mode, out reason) && reason == "no-floor", $"{mode} remains unsafe at sample {sample}");
        }
        Physics.Reset();
        NavMesh.Available = true;
        NavMesh.Sampler = null;
    }
}
