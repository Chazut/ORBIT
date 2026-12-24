using UnityEngine;
using UnityEngine.AI;
using EFT;
using Orbit.Systems;
using Comfort.Common;

static class Raid165Tests
{
    internal static void Run(Action<bool, string> check, string[] args)
    {
        BotOwner Fresh()
        {
            Physics.Reset(); BotLandingGuard.Clear(); Time.time = 0;
            NavMesh.Available = true; NavMesh.Sampler = null; NavMesh.Calls = 0;
            NavMesh.PathStatus = NavMeshPathStatus.PathComplete;
            Orbit.Navigation.DangerZones.Inside = false;
            Singleton<GameWorld>.Instance = new(); Log.Lines.Clear();
            return new();
        }
        bool Enabled(string name) => !args.Any(x => x.StartsWith("--case=")) || args.Contains("--case=" + name);

        if (Enabled("prevention"))
        {
            // Raid165 mesh distances, both signs since the old log did not record the mesh height.
            foreach (var distance in new[] { .95f, 1.12f, 1.28f })
            foreach (var sign in new[] { -1, 1 })
            {
                var bot = Fresh(); bot.GetPlayer.Position = new(0, sign * distance, 0);
                var from = bot.GetPlayer.Position;
                BotLandingGuard.Wake(bot, default);
                check(bot.GetPlayer.Teleports == 0 && (bot.GetPlayer.Position - from).sqrMagnitude == 0,
                    $"wake refuses a floor {sign * distance}m from the observed height");
                bot.GetPlayer.Position = new(0, .35f, 0);
                Time.time += 1;
                check(BotLandingGuard.PrepareWake(bot) && BotGroundPlacement.HasSupport(bot.GetPlayer),
                    "returning to the same floor permits a supported wake");
                check(bot.GetPlayer.Teleports == 1, "same-floor retry places the body once");
                Physics.Blocked = true;
                check(BotLandingGuard.Accepts(bot, new(20, 0, 0)), "one wake does not activate persistent correction mode");
            }
            {
                var bot = Fresh(); bot.GetPlayer.Position = new(0, .35f, 0);
                Physics.OccupiedAt = p => p.x * p.x + p.z * p.z < .3f;
                BotLandingGuard.Wake(bot, default);
                check(bot.GetPlayer.Position.x * bot.GetPlayer.Position.x + bot.GetPlayer.Position.z * bot.GetPlayer.Position.z > .3f,
                    "occupied mesh point searches a nearby landing");
                check(BotGroundPlacement.HasSupport(bot.GetPlayer), "alternative wake landing has support");
            }
            {
                var bot = Fresh(); var initial = bot.GetPlayer.Position;
                // A second floor cannot pull an already supported body off its own floor.
                BotLandingGuard.Wake(bot, new(0, 1.2f, 0));
                check((bot.GetPlayer.Position - initial).sqrMagnitude < .01f, "supported bot keeps its own floor");
            }
        }

        if (Enabled("continuation"))
        {
            foreach (var underFire in new[] { false, true })
            {
                var bot = Fresh(); var callbacks = 0;
                BotLandingGuard.TryPlace(bot, default, "wake", () => callbacks++);
                if (underFire) bot.Memory.IsUnderFire = true; else bot.Memory.GoalEnemy = new();
                bot.Mover._linkedToNavmeshInitially = true;
                bot.Mover._prevSuccessLinkedFrom = new(100, -30, 100);
                Time.time = .21f; BotLandingGuard.Tick();
                check(bot.GetPlayer.Teleports == 1, "enemy assignment alone never teleports");
                bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false;
                Time.time = .61f; BotLandingGuard.Tick();
                check(bot.GetPlayer.Teleports == 2 && bot.GetPlayer.Position.y > 0, "physical fall recovered despite combat state");
                check(callbacks == 0, "combat movement order not replaced by peaceful repath");
                check(bot.Memory.IsUnderFire == underFire, "under-fire state not modified");
                check(underFire || bot.Memory.GoalEnemy != null, "enemy target retained");
                check(!bot.Mover._linkedToNavmeshInitially, "old native link cannot undo the fall rescue");
                check((bot.Mover._prevSuccessLinkedFrom - bot.GetPlayer.Position).sqrMagnitude < .001f,
                    "native position follows the rescued body without replacing combat orders");
            }
        }

        if (Enabled("detection"))
        {
            var bot = Fresh(); BotLandingGuard.TryPlace(bot, default, "wake");
            // The old point has a real floor but no capsule clearance. Detect the fall independently.
            Physics.OccupiedAt = p => p.x * p.x + p.z * p.z < .3f;
            bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false;
            Time.time = .6f; BotLandingGuard.Tick();
            check(bot.GetPlayer.Teleports == 2, "blocked original capsule no longer hides a real fall");
            check(bot.GetPlayer.Position.y > 0, "rescued body above floor");
            check(!Physics.OccupiedAt(bot.GetPlayer.Position), "rescue uses unoccupied alternative");
        }

        if (!Enabled("safety")) return;
        {
            var bot = Fresh(); BotLandingGuard.TryPlace(bot, default, "wake");
            bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false;
            Physics.OccupiedAt = p => true;
            Time.time = .6f; BotLandingGuard.Tick();
            check(bot.GetPlayer.Teleports == 1, "confirmed fall can wait for safe clearance");
            Physics.OccupiedAt = null; Physics.FloorAt = p => p.x * p.x + p.z * p.z > 1;
            bot.Memory.GoalEnemy = new(); Time.time = 1.7f; BotLandingGuard.Tick();
            check(bot.GetPlayer.Teleports == 2, "confirmed fall survives loss of original floor probe and enemy assignment");
        }
        {
            var bot = Fresh(); bot.GetPlayer.Position = new(0, -1.12f, 0);
            Physics.Floor = false; BotLandingGuard.Wake(bot, default);
            check(bot.GetPlayer.Teleports == 0, "failed special validation does not teleport to unchecked Ghost position");
            Physics.Floor = true; bot.GetPlayer.Position = new(0, -5, 0);
            bot.GetPlayer.MovementContext.IsGrounded = false; bot.Memory.GoalEnemy = new();
            Time.time = 1f;
            check(!BotLandingGuard.PrepareWake(bot) && bot.GetPlayer.Teleports == 0,
                "a pending wake cannot move a sleeper to a floor five metres away");
            bot.GetPlayer.Position = new(0, .35f, 0);
            bot.GetPlayer.MovementContext.IsGrounded = true;
            Time.time += 1;
            check(BotLandingGuard.PrepareWake(bot) && BotGroundPlacement.HasSupport(bot.GetPlayer),
                "a pending wake retries successfully on its own floor");
        }
        foreach (var scenario in new[] { "missing-floor", "steep", "occupied", "ceiling", "wall", "human-near", "visible", "other-body", "danger", "wrong-mesh", "too-far-final", "disconnected" })
        {
            var bot = Fresh(); bot.GetPlayer.Position = new(0, -1.12f, 0);
            switch (scenario)
            {
                case "missing-floor": Physics.Floor = false; break;
                case "steep": Physics.Slope = 3; break;
                case "occupied": Physics.Blocked = true; break;
                case "ceiling": Physics.Ceiling = 1.4f; break;
                case "wall": Physics.SegmentBlocked = (a, b) => true; break;
                case "human-near": case "visible":
                    var human = new Player(); human.AIData.IsAI = false;
                    human.Position = new(scenario == "human-near" ? 2 : 30, 0, 0);
                    Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(human); break;
                case "other-body":
                    foreach (var x in new[] { -1.25f, 0, 1.25f }) foreach (var z in new[] { -1.25f, 0, 1.25f })
                    { var other = new Player(); other.Position = new(x, 0, z); Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(other); }
                    break;
                case "danger": Orbit.Navigation.DangerZones.Inside = true; break;
                case "wrong-mesh": NavMesh.Sampler = (p, r) => new Vector3(40, 0, 0); break;
                case "too-far-final": bot.GetPlayer.Position = new(0, -1.99f, 0); break;
                case "disconnected": Physics.OccupiedAt = p => p.x * p.x + p.z * p.z < .3f; NavMesh.PathStatus = NavMeshPathStatus.PathPartial; break;
            }
            BotLandingGuard.Wake(bot, default);
            check(bot.GetPlayer.Teleports == 0, "unsafe wake rejected: " + scenario);
        }
        foreach (var mode in new[] { "combat", "under-fire", "descent", "void", "walk-away", "busy", "dead", "sleep" })
        {
            var bot = Fresh(); BotLandingGuard.TryPlace(bot, default, "wake");
            if (mode == "combat") bot.Memory.GoalEnemy = new();
            if (mode == "under-fire") bot.Memory.IsUnderFire = true;
            if (mode == "descent") { Physics.FloorY = -5; bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false; }
            if (mode == "void") { Physics.Floor = false; bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false; }
            if (mode == "walk-away") { bot.GetPlayer.Position = new(4, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false; }
            if (mode == "busy") { bot.GetPlayer.Busy = true; bot.GetPlayer.Position = new(0, -5, 0); }
            if (mode == "dead") bot.IsDead = true;
            if (mode == "sleep") bot.gameObject.activeSelf = false;
            for (var i = 1; i <= 45; i++) { Time.time = i * .21f; BotLandingGuard.Tick(); }
            check(bot.GetPlayer.Teleports == 1, "no unsupported rescue trigger: " + mode);
            var queries = Physics.Rays;
            Time.time = 30; BotLandingGuard.Tick();
            check(Physics.Rays == queries, "watch ends: " + mode);
        }
        {
            var bot = Fresh(); BotLandingGuard.TryPlace(bot, default, "wake");
            bot.GetPlayer.Position = new(0, -5, 0); bot.GetPlayer.MovementContext.IsGrounded = false;
            Physics.Blocked = true;
            for (var i = 1; i <= 45; i++) { Time.time = i * .21f; BotLandingGuard.Tick(); }
            check(bot.GetPlayer.Teleports == 1, "no safe alternative means no arbitrary teleport");
            check(Log.Lines.Count(x => x.Contains("fell after")) == 1, "fall confirmation logged once per failed placement");
            check(Log.Lines.Count(x => x.Contains("recovery deferred")) == 1, "unchanged failure reason not spammed");
        }
        {
            Fresh(); Physics.Floor = false;
            for (var i = 0; i < 100; i++) { var bot = new BotOwner(); bot.GetPlayer.Position = new(0, -1.12f, 0); BotLandingGuard.Wake(bot, default); }
            check(NavMesh.Calls <= 32, "mass suspicious wakes share the 32-probe budget");
            var count = NavMesh.Calls; Time.time = .21f;
            var next = new BotOwner(); next.GetPlayer.Position = new(0, -1.12f, 0); BotLandingGuard.Wake(next, default);
            check(NavMesh.Calls > count && NavMesh.Calls - count <= 9, "wake budget becomes available next window");
        }
    }
}
