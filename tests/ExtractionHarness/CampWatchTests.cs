using System;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using Orbit.Tasks.Actions;
using UnityEngine;
using UnityEngine.AI;

internal static class CampWatchTests
{
    internal static void Run(Action<bool, string> check)
    {
        var savedSampler = NavMesh.Sampler;
        var savedLine = Physics.LineBlock;
        var savedTime = Time.time;
        try
        {
            foreach (CampSiteKind kind in Enum.GetValues<CampSiteKind>())
            {
                var bot = new Agent { IsDormant = true };
                var post = new Waypoint(1, WaypointCategory.Synthetic, "ambush", default, 2f, new(), new(), null);
                bot.Squad.Camp.Enabled = true;
                bot.Squad.Camp.Site.Kind = kind;
                bot.Squad.Camp.Site.Position = new Vector3(35, 0, 0);
                bot.Objective.Location = post;
                bot.Objective.Status = ObjectiveStatus.Finished;
                bot.Guard.CoverPoint = new CoverPoint(default, Vector3.up, CoverCategory.Hard, CoverLevel.Stay);
                bot.Guard.Status = GuardStatus.Moving;
                bot.Movement.Status = MovementStatus.Stopped;
                using var guard = new GuardAction(new AgentData(), new MovementSystem(), 0f);
                guard.Activate(bot);

                int rays = 0;
                Physics.LineBlock = (_, _) => { rays++; return false; };
                guard.Update();
                check(bot.Movement.Pose == 0 && bot.Guard.Status == GuardStatus.Watch && rays == 0,
                    $"{kind}: a camper arriving in Ghost crouches without physics work");
                bot.IsDormant = false;
                foreach (bool looting in new[]{false, true})
                {
                    bot.Movement.Pose = 1f;
                    bot.Squad.Camp.Looter = looting ? bot : null;
                    GuardAction.RestoreCampOnWake(bot);
                    check(bot.Movement.Pose == (looting ? 1 : 0), $"{kind}: crouch belongs to the camper only");
                }
                bot.Squad.Camp.Looter = null;
                bot.Movement.Status = MovementStatus.Moving;
                GuardAction.RestoreCampOnWake(bot);
                check(bot.Movement.Pose == 1, $"{kind}: a bot still travelling keeps its gait");
                bot.Movement.Status = MovementStatus.Stopped;
                bot.Squad.Camp.Enabled = false;
                GuardAction.RestoreCampOnWake(bot);
                check(bot.Movement.Pose == 1, $"{kind}: released slot keeps its gait");
                if (kind == CampSiteKind.Airdrop)
                {
                    VerifyAirdrop(bot, guard, check);
                    continue;
                }
                if (kind != CampSiteKind.Extract) continue;

                bot.Squad.Camp.Enabled = true;
                bot.Player.PlayerBones.Head.position = Vector3.up;
                NavMesh.Sampler = (p, _) => p;
                // Streets: a clear patch alongside the camper is behind the same wall.
                Physics.LineBlock = (eye, target) => { rays++; return target.x > 1; };
                for (int i = 0; i < ExtractAmbushWatch.WatchProbeCount; ++i)
                    check(!ExtractAmbushWatch.TryWatchApproach(default, Vector3.up, bot.Squad.Camp.Site.Position, i, out _),
                        "-TNT9999 cannot watch through the building");
                Physics.LineBlock = (eye, target) => { rays++; return target.z < 1; };
                GuardAction.RestoreCampOnWake(bot);
                for (var step = 0; step < ExtractAmbushWatch.WatchProbeCount && bot.Look.Target == null; step++)
                {
                    var before = rays;
                    guard.Update();
                    check(rays - before == 1, "one line of sight per guard tick");
                }
                check(bot.Look.Type == LookType.Direction && bot.Look.Target is Vector3 lane && lane.x > .95f && lane.z > 0,
                    "A visible lane at the exit supplies a stable direction");
                var queries = rays;
                guard.Update();
                check(queries == rays, "holding an angle makes no probes before the next watch interval");

                Time.time = bot.Guard.WatchTimeout + 1;
                int steering = LookSystem.Calls;
                bot.Player.PlayerBones.Head.position = new Vector3(.35f, .85f, .2f);
                guard.Update();
                check(LookSystem.Calls == steering, "Animated head sway does not issue another turn in place");
                Time.time = bot.Guard.WatchTimeout + 1;
                Physics.LineBlock = (_, _) => true;
                for (var i = 0; i < ExtractAmbushWatch.WatchProbeCount; i++) guard.Update();
                check(bot.Objective.Status == ObjectiveStatus.Failed && bot.Look.Target == null,
                    "a newly enclosed post returns to formation planning");

                Physics.LineBlock = (_, _) => false;
                NavMesh.Sampler = (p, _) => null;
                check(!ExtractAmbushWatch.TryWatchApproach(default,Vector3.up,bot.Squad.Camp.Site.Position,0,out _),
                    "an empty line above unwalkable ground is not an approach");
                NavMesh.Sampler = (p, _) => p;
                check(ExtractAmbushWatch.TryWatchApproach(default,Vector3.up,bot.Squad.Camp.Site.Position,0,out var clear)
                    && clear.x == 35 && clear.z == 0, "a clear lane towards the exit stays preferred");
            }
        }
        finally
        {
            NavMesh.Sampler = savedSampler;
            Physics.LineBlock = savedLine;
            Time.time = savedTime;
        }
    }

    private static void VerifyAirdrop(Agent bot, GuardAction guard, Action<bool, string> check)
    {
        var camp = bot.Squad.Camp;
        var head = bot.Player.PlayerBones.Head;
        camp.Enabled = true;
        bot.Position = new Vector3(5.97f, -3.63f, 2.96f);
        camp.Site.Position = new Vector3(-4.82f, -3.15f, 18.78f);
        head.position = bot.Position + Vector3.up * 1.55f;
        NavMesh.Sampler = (p, _) => p;
        int rays = 0;
        Physics.LineBlock = (eye, target) =>
        {
            rays++;
            return (target - camp.Site.Position).sqrMagnitude < 4f && eye.y < bot.Position.y + 1.4f;
        };
        GuardAction.RestoreCampOnWake(bot);
        guard.Update();
        check(rays == 0, "no ground checks during the drop's descent");
        camp.Site.Landed = true;
        bot.Look.Target = null;
        void Next()
        {
            Time.time = bot.Guard.WatchTimeout + .01f;
            var before = rays;
            guard.Update();
            check(rays - before <= 1, "at most one airdrop sightline per tick");
        }
        Next();
        check(bot.Movement.Pose == 0 && rays == 1 && bot.Look.Target == null,
            "a stale standing animation does not hide a blocked crouched sightline");
        Next();
        check(bot.Movement.Pose == 1 && bot.Look.Target == null && camp.BlindPosts == 0,
            "a clear standing prospect raises the guard without granting a sighting");
        var queries = rays;
        guard.Update();
        check(rays == queries, "the stance change gets time to settle");
        head.position = bot.Position + Vector3.up * 1.55f;
        Next();
        check(bot.Look.Target is Vector3 angle && angle.x < -.4f && angle.z > .7f,
            "the guard looks across a visible approach to the Woods crate");
        queries = rays;
        guard.Update();
        check(rays == queries, "a held airdrop angle is not polled continuously");
        var firstLane = bot.Look.Target;
        Next();
        check(bot.Look.Target is Vector3 other && (other - firstLane.Value).sqrMagnitude > .001f,
            "a guard checks both sides of the crate over time");
        queries = rays;

        GuardAction.RestoreCampOnWake(bot);
        bot.Look.Target = null;
        head.position = bot.Position + Vector3.up;
        Physics.LineBlock = (_, _) => ++rays <= queries + 2;
        Next();
        Next();
        Next();
        check(bot.Movement.Pose == 0 && bot.Look.Target != null, "one visible side preserves the crouch");
        Physics.LineBlock = (_, _) => { rays++; return true; };
        for (int i = 0; i <= AirdropAmbushWatch.Lanes * 2; i++) Next();
        check(camp.BlindPosts == 1 && bot.Movement.Pose == 0 && bot.Objective.Status == ObjectiveStatus.Finished,
            "a blind post is handed to the planner without abandoning the crate");
        queries = rays;
        NavMesh.Sampler = (p, _) => p + Vector3.up * 2;
        for (int i = 0; i <= AirdropAmbushWatch.Lanes * 2; i++) Next();
        check(rays == queries && camp.BlindPosts == 2, "a lane on another floor cannot validate a post");
        NavMesh.Sampler = (p, _) => p;
        bot.IsDormant = true;
        Next();
        check(rays == queries, "sleeping campers skip the landed crate checks");
    }
}
