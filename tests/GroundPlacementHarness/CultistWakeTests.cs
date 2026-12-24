using EFT;
using UnityEngine;
using UnityEngine.AI;
using Orbit.Systems;
using Comfort.Common;

static class CultistWakeTests
{
    static BotOwner Fresh(float height = .3f, float radius = .3f, float scale = 1f)
    {
        Physics.Reset(); BotLandingGuard.Clear(); Time.time = 0;
        NavMesh.Available = true; NavMesh.Sampler = null; NavMesh.Router = null;
        NavMesh.Calls = 0; NavMesh.PathStatus = NavMeshPathStatus.PathComplete;
        Orbit.Navigation.DangerZones.Inside = false;
        Singleton<GameWorld>.Instance = new(); Log.Lines.Clear();
        var bot = new BotOwner();
        var player = bot.GetPlayer;
        // EFT MovementContext.CalculatePoseLevelValues: prone height .3, center .35 + skinWidth.
        player.CharacterController.height = height;
        player.CharacterController.radius = radius;
        player.CharacterController.center = new(0, .35f + .08f, 0);
        player.CharacterController.slopeLimit = 45;
        player.CharacterController.collider.transform.lossyScale = new(scale, scale, scale);
        player.MovementContext.IsInPronePose = true;
        bot.gameObject.activeSelf = false;
        return bot;
    }

    internal static void Run(Action<bool, string> check, bool baseline)
    {
        foreach (var radius in new[] { .2f, .3f, .35f })
        foreach (var scale in new[] { .75f, 1f, 1.2f })
        {
            var bot = Fresh(radius: radius, scale: scale);
            for (var retry = 0; retry < 4; retry++)
            {
                Time.time += .3f;
                var wakes = BotLandingGuard.PrepareWake(bot);
                check(wakes != baseline, $"prone height .3 radius {radius} scale {scale}, retry {retry}");
            }
            if (baseline)
            {
                check(Physics.Rays == 0 && bot.GetPlayer.Teleports == 0,
                    "old code rejects valid prone geometry before examining the floor");
                check(Log.Lines.Any(x => x.Contains("reason=controller-unavailable")),
                    "old code reproduces issue21 generic controller rejection");
                continue;
            }
            check(!bot.gameObject.activeSelf, "certification never activates body itself");
            check(bot.GetPlayer.MovementContext.IsInPronePose, "native prone pose is preserved");
            check(bot.GetPlayer.CharacterController.height == .3f, "native controller is not resized");
            check(BotGroundPlacement.HasSupport(bot.GetPlayer), "collapsed capsule rests on physical floor");
            check(Vector3.Distance(Physics.LastBottom, Physics.LastTop) < .0001f,
                "short capsule tests a sphere, never inverted or artificially tall endpoints");
            check(MathF.Abs(Physics.LastRadius - (radius * scale + .02f)) < .0001f,
                "full scaled radius retained for clearance");
        }
        if (baseline) return;

        foreach (var height in new[] { .3f, .5999f, .6f, .6001f, 1.2f, 1.6f })
        {
            var bot = Fresh(height);
            var c = bot.GetPlayer.CharacterController;
            check(BotGroundPlacement.TryResolve(bot.GetPlayer, default, out var landing, out _),
                "sphere/capsule boundary and crouch/standing heights supported");
            var segment = MathF.Max(0, height - .6f);
            check(MathF.Abs(Vector3.Distance(Physics.LastBottom, Physics.LastTop) - segment) < .0001f,
                "actual axis segment length matches physical capsule");
            var bottom = landing + c.center - Vector3.up * (segment * .5f);
            check(bottom.y - c.radius >= 0, "computed body does not intersect floor");
        }
        foreach (var slope in new[] { 0f, .2f, .5f, .9f })
        {
            var bot = Fresh(); Physics.Slope = slope;
            check(BotLandingGuard.PrepareWake(bot), "prone wake on walkable slope");
            check(BotGroundPlacement.HasSupport(bot.GetPlayer), "slope supports full prone sphere");
        }
        {
            var bot = Fresh();
            bot.GetPlayer.CharacterController.collider.transform.lossyScale = new(1.5f, .8f, 1.2f);
            check(BotLandingGuard.PrepareWake(bot), "nonuniform scaled prone capsule supported");
            check(MathF.Abs(Physics.LastRadius - .47f) < .0001f,
                "widest horizontal scale controls collision radius");
            check(Vector3.Distance(Physics.LastBottom, Physics.LastTop) < .0001f,
                "scaled capsule collapses to sphere in world coordinates");
            check(BotGroundPlacement.HasSupport(bot.GetPlayer), "nonuniform scaled prone body retains support");
        }
        foreach (var mode in new[] { "no-floor", "blocked", "ceiling", "other-floor", "full-buffer", "steep" })
        {
            var bot = Fresh();
            switch (mode)
            {
                case "no-floor": Physics.Floor = false; break;
                case "blocked": Physics.Blocked = true; break;
                case "ceiling": Physics.Ceiling = .55f; break;
                case "other-floor": Physics.FloorY = 4.82f; break;
                case "full-buffer": Physics.FullBuffer = true; break;
                case "steep": Physics.Slope = 2f; break;
            }
            for (var retry = 0; retry < 4; retry++)
            {
                Time.time += .3f;
                check(!BotLandingGuard.PrepareWake(bot), "unsafe prone landing refused: " + mode);
            }
            check(bot.GetPlayer.Teleports == 0 && !bot.gameObject.activeSelf,
                "unsafe prone body is never teleported or activated: " + mode);
        }
        foreach (var mode in new[] { "missing-controller", "missing-collider", "missing-context", "zero-height", "nan-height", "negative-radius", "nan-radius", "tilted", "nan-up", "nan-center", "mask" })
        {
            var bot = Fresh(); var p = bot.GetPlayer;
            switch (mode)
            {
                case "missing-controller": p.CharacterController = null; break;
                case "missing-collider": p.CharacterController.collider = null; break;
                case "missing-context": p.MovementContext = null; break;
                case "zero-height": p.CharacterController.height = 0; break;
                case "nan-height": p.CharacterController.height = float.NaN; break;
                case "negative-radius": p.CharacterController.radius = -.3f; break;
                case "nan-radius": p.CharacterController.radius = float.NaN; break;
                case "tilted": p.CharacterController.collider.transform.up = new(1, 0, 0); break;
                case "nan-up": p.CharacterController.collider.transform.up = new(float.NaN, 0, 0); break;
                case "nan-center": p.CharacterController.center.x = float.NaN; break;
                case "mask": p.MovementContext.GroundMask = 0; break;
            }
            check(!BotGroundPlacement.TryResolve(p, default, out _, out var reason), "invalid body still refused: " + mode);
            check(!string.IsNullOrEmpty(reason), "invalid body has diagnostic: " + mode);
            check(mode == "missing-controller" || reason != "controller-unavailable",
                "existing controller failure distinguished from missing controller: " + mode);
            check(BotGroundPlacement.DescribeBody(p).Contains("controller="), "partial body diagnostic remains available");
        }
        check(BotGroundPlacement.DescribeBody(null).Contains("controller=none"), "missing player diagnostic is safe");
        {
            var bot = Fresh(); bot.GetPlayer.CharacterController.height = 0;
            check(!BotLandingGuard.PrepareWake(bot), "invalid dimensions block actual wake path");
            var first = Log.Lines.Single(x => x.Contains("activation deferred"));
            check(first.Contains("reason=controller-dimensions-invalid") && first.Contains("prone=True")
                && first.Contains("height=") && first.Contains("radius=") && first.Contains("mask="),
                "wake warning identifies dimensions and pose instead of unavailable controller");
            Time.time = .3f; BotLandingGuard.PrepareWake(bot);
            check(Log.Lines.Count(x => x.Contains("activation deferred")) == 1,
                "body snapshot preserves warning throttle during retries");
        }
        {
            var bot = Fresh(); Physics.Floor = false;
            check(!BotLandingGuard.PrepareWake(bot), "prone wake defers while floor is unavailable");
            Physics.Floor = true; Time.time = .3f;
            check(BotLandingGuard.PrepareWake(bot), "valid floor permits retry without standing bot up");
        }
        {
            var bot = Fresh();
            Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new Player
                { Position = new(.58f, 0, 0), AIData = new() { IsAI = false } });
            check(BotLandingGuard.PrepareWake(bot), "nearby player does not prevent supported prone wake");
        }
    }
}
