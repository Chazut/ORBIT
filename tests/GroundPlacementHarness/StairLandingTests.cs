using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class StairLandingTests
{
    internal static void Run(Action<bool, string> check)
    {
#if SPT5
        foreach (bool ignore in new[] { false, true })
        {
            Physics.Reset();
            Physics.IgnoreBorder = ignore;
            var player = new Player();
            BotGroundPlacement.IsLedgeAhead(player, new(1, 0, 0), .5f, out _, out _);
            check(Physics.LastFloorMask == (player.MovementContext.GroundMask | (ignore ? 0 : 1 << 16)),
                "LevelBorder counts as stair support only when this player can stand on it");
        }
        Physics.Reset();
#endif
        CustomsDescent(check);
        CustomsShortProbe(check);
        // Reconstruct the two observed approach heights at the Streets planter.
        // The narrow collider gap and lower hit are synthetic, not a map dump.
        var sill = new Vector3(103.77f, .61f, -15.03f);
        var travel = (sill - new Vector3(103.47f, .61f, -14.69f)).normalized;
        foreach (var reverse in new[] { false, true })
        foreach (var mode in new[] { "supported", "missing-far", "edge", "lower", "wall", "other-floor", "bad-contact" })
        {
            Physics.Reset();
            var dir = reverse ? travel * -1f : travel;
            var start = sill - dir * .45f;
            if (reverse) start.y = .33f;
            NavMesh.Available = true;
            NavMesh.Sampler = (p,r) => p.y < .15f ? null :
                mode == "other-floor" ? p - Vector3.up * 3f : p;
            Physics.Support = (origin, radius) =>
            {
                float d = Vector3.Dot(origin - sill, dir);
                float y = d < 0 ? start.y : reverse ? .61f : .33f;
                if (radius > 0) y = mode == "bad-contact" ? .33f : .61f;
                else if (MathF.Abs(d) < .02f) y = start.y - .85f;
                else if (mode == "missing-far" && d > 0 || mode == "edge" && d > .15f) return null;
                else if (mode == "lower" && d > 0) y = start.y - .51f;
                return new RaycastHit { point = new Vector3(origin.x, y, origin.z),
                    normal = mode == "wall" && d > .02f ? dir : Vector3.up, distance = origin.y - y - radius };
            };
            check(BotGroundPlacement.IsLedgeAhead(new Player { Position = start }, dir, .45f, out _, out _) ==
                (mode != "supported"), $"Streets sill reverse={reverse}: {mode}");
        }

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

        // A probe from the lower tread sees the sloped mesh 17 cm away in 3D.
        // Querying between the measured treads keeps a tight radius without rejecting it.
        var lower = new Vector3(-203.3666f, 7.17530f, -101.62024f);
        var probe = new Vector3(-203.80196f, lower.y, -101.50642f);
        Physics.Support = (origin, radius) =>
        {
            if (radius == 0 && MathF.Abs(origin.x - probe.x) < .01f) return null;
            var y = origin.x < probe.x || radius > 0 ? 7.48198f : 7.17518f;
            return new RaycastHit { point = new Vector3(origin.x, y, origin.z),
                normal = Vector3.up, distance = origin.y - y - radius };
        };
        NavMesh.Sampler = (p, r) => p.y < 7.25f
            ? new Vector3(-203.6717f, 7.286945f, -101.520004f)
            : new Vector3(-203.76656f, 7.39761f, -101.520004f);
        check(!BotGroundPlacement.IsLedgeAhead(new Player { Position = lower }, probe - lower, .45f, out _, out _),
            "No route retry at the lower end of the last Resort riser");
        NavMesh.Sampler = null;

        // A slightly different angle can hit a beam 57 cm below the joint, producing
        // unsafe-drop instead of no-floor. Both upper surfaces must still be present.
        var lab = new Vector3(81.3342f, 4.644205f, -143.7571f);
        var approach = new Vector3(-.289385f, 0f, -.957213f);
        foreach (var mode in new[] { "beam", "reverse", "actual-drop", "high-lip", "no-contact", "lower-only" })
        {
            Physics.Reset();
            Physics.FloorY = 4.66824f;
            NavMesh.Available = true;
            Physics.Support = (origin, radius) =>
            {
                float d = Vector3.Dot(origin - lab, approach);
                float y = d < 0 ? 4.6446f : 4.66636f;
                if (radius > 0) y = mode == "no-contact" ? 4.07726f : 4.6633f;
                else if (MathF.Abs(d) < .005f || mode == "lower-only" || mode == "actual-drop" && d > 0)
                    y = 4.07726f;
                else if (mode == "high-lip" && d > 0) y += .18f;
                return new RaycastHit { point = new Vector3(origin.x, y, origin.z),
                    normal = Vector3.up, distance = origin.y - y - radius };
            };
            var dir = mode == "reverse" ? approach * -1f : approach;
            var position = lab - dir * .45f;
            if (mode == "reverse") position.y = 4.73f;
            bool refused = BotGroundPlacement.IsLedgeAhead(new Player { Position = position }, dir, .45f, out _, out _);
            check(refused == (mode != "beam" && mode != "reverse"), $"Customs beam: {mode}");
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

    private static void CustomsShortProbe(Action<bool, string> check)
    {
        // The middle probe of a 45 cm lookahead can land a few microns
        // short of 30 cm in world space. Use the actual lower flight hit.
        Physics.Reset();
        var feet = new Vector3(115.259972f, 2.457305f, -56.98527f);
        var corner = new Vector3(114.9f, 2.04999542f, -57f);
        var delta = new Vector3(114.9603f, feet.y, -56.9713249f) - feet;
        var dir = delta.normalized;
        var player = new Player { Position = feet };
        player.CharacterController.slopeLimit = 45;
        NavMesh.Available = true;
        NavMesh.Sampler = (p, r) => p;
        Physics.Support = (origin, radius) =>
        {
            var d = Vector3.Dot(origin - feet, dir);
            float y = 2.28320241f - d * 1.051f;
            return new RaycastHit { point = new(origin.x, y, origin.z),
                normal = new Vector3(-.7199045f, .677621961f, -.1502203f), distance = origin.y - y - radius };
        };
        check(!BotGroundPlacement.IsLedgeAhead(player, dir, delta.magnitude, out _, out _, corner),
            "Customs lower stairs: retain the middle support probe after world-space rounding");
        check(BotGroundPlacement.IsLedgeAhead(player, dir, delta.magnitude, out _, out _),
            "No route evidence on the same steep descent");
        Physics.Reset();
        NavMesh.Sampler = null;
    }

    private static void CustomsDescent(Action<bool, string> check)
    {
        // Recorded feet and corners on the two flights, with simulated collision surfaces.
        // A 45 cm lookahead already drops over 45 cm on this continuous incline.
        foreach (var (feet, corner) in new[]
        {
            (new Vector3(116.58f, 5.23f, -57.84f), new Vector3(117.30f, 4.35f, -57.60f)),
            (new Vector3(116.64f, 5.16f, -57.82f), new Vector3(117.30f, 4.35f, -57.60f)),
            (new Vector3(115.67f, 2.94f, -56.77f), new Vector3(114.90f, 2.05f, -57.00f))
        })
        foreach (var span in new[] { .45f, .75f })
        {
            var delta = corner - feet;
            delta.y = 0f;
            var dir = delta.normalized;
            float pitch = (feet.y - corner.y) / delta.magnitude;
            var slope = (Vector3.up + dir * pitch).normalized;
            foreach (var mode in new[] { "stairs", "hole", "cliff", "wall", "lower-floor", "misaligned",
                         "missing-mesh", "remote-mesh", "airborne", "uphill", "sidestep", "vertical-path",
                         "too-steep", "prone", "crossing-floors", "outer-wall" })
            {
                Physics.Reset();
                var player = new Player { Position = feet };
                player.CharacterController.slopeLimit = 45;
                player.MovementContext.IsGrounded = mode != "airborne";
                player.MovementContext.IsInPronePose = mode == "prone";
                NavMesh.Available = true;
                NavMesh.Sampler = (p, r) => mode == "missing-mesh" ? null
                    : mode == "remote-mesh" ? p - Vector3.up * 3f : p;
                Physics.Support = (origin, radius) =>
                {
                    var d = Vector3.Dot(origin - feet, dir);
                    if (mode == "hole" && MathF.Abs(d - .15f) < .02f) return null;
                    var floor = feet.y - pitch * d;
                    if (mode == "cliff") floor = d < .24f ? feet.y : feet.y - span * pitch;
                    if (mode == "lower-floor") floor -= 3f;
                    if (mode == "crossing-floors" && MathF.Abs(d - .15f) < .02f) floor -= 3f;
                    var normal = mode == "wall" || mode == "outer-wall" && MathF.Abs(d - .15f) < .02f ? dir : slope;
                    return new RaycastHit { point = new(origin.x, floor, origin.z),
                        normal = normal, distance = origin.y - floor - radius };
                };
                Vector3? route = mode switch
                {
                    "misaligned" => new Vector3(feet.x - delta.z, corner.y, feet.z + delta.x),
                    "vertical-path" => feet - Vector3.up * 3f,
                    "too-steep" => corner - Vector3.up * 1.5f,
                    "sidestep" => null,
                    "uphill" => corner + Vector3.up * 2f,
                    _ => corner
                };
                var refused = BotGroundPlacement.IsLedgeAhead(player, dir, span, out _, out _, route);
                check(refused == (mode != "stairs"), $"Customs descent {feet}, {span} m: {mode}");
            }
        }
        Physics.Reset();
        NavMesh.Sampler = null;
    }
}
