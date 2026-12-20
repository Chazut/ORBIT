using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class AwakeLimitTests
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (bool wakeFirst in new[] { false, true })
        {
            Time.time = 1000;
            Physics.Occluded = false;
            var agents = new List<Agent>();
            var squads = new List<Squad>();
            var system = new DormancySystem();
            var human = new Player { AIData = new() { IsAI = false } };
            void Reset(int max)
            {
                agents.Clear();
                squads.Clear();
                system = new DormancySystem();
                human.Position = new(0, 0, 0);
                system.Human(human);
                system._cfg.MaxAwakeBots = max;
                system._cfg.WakeIntervalMs = 0;
            }
            Agent Add(float x, int size = 1, bool sleeping = false)
            {
                var squad = new Squad();
                squads.Add(squad);
                for (int i = 0; i < size; i++)
                {
                    var a = new Agent { IsDormant = sleeping, Squad = squad };
                    a.Player.Position = new(x + i, 0, 0);
                    a.Bot.gameObject.SetActive(!sleeping);
                    if (sleeping) a.Bot.BotState = EBotState.NonActive;
                    agents.Add(a);
                    squad.Members.Add(a);
                    system.Add(a);
                }
                return squad.Members[0];
            }
            void Poll()
            {
                system.Run(agents, squads, wakeFirst);
                for (int tick = 0; tick < 10 && system.Pending > 0; tick++)
                {
                    Time.frameCount++;
                    Time.realtimeSinceStartup += .05f;
                    system.Pump();
                }
            }

            Reset(0);
            Add(170, 3);
            Add(90, 2);
            Poll();
            check(agents.All(a => !a.IsDormant), "zero preserves the configured distance rings");
            Reset(2);
            var far = Add(160, 3);
            var near = Add(100, 2);
            Poll();
            check(far.Squad.Members.All(a => a.IsDormant) && near.Squad.Members.All(a => !a.IsDormant),
                "prefer the nearest whole squad even when the distant squad was scanned first");
            Time.time += 60;
            Poll();
            check(far.IsDormant && system.Pending == 0, "distance and neighbours do not restart a deferred group");
            near.Player.Position = new(0, 0, 0);
            far.Player.Position = new(20, 0, 0);
            Poll();
            check(agents.All(a => !a.IsDormant), "a single close member awakens the entire squad");

            Reset(1);
            var native = new BotOwner { GetPlayer = new() { Position = new(155, 0, 0) } };
            native.Profile.Info.Settings.Role = WildSpawnType.assault;
            system.AddNative(native);
            near = Add(90);
            Poll();
            check(!near.IsDormant && system._vanillaDormant.Contains(native), "default-dormant native shares slots");
            native.GetPlayer.Position = new(30, 0, 0);
            Poll();
            check(!system._vanillaDormant.Contains(native) && near.IsDormant, "native newcomer outranks distant PMC");

            foreach (var managed in new[] { false, true })
            {
                Reset(1);
                system._cfg.AllowGhostByType["Goons"] = false;
                near = Add(80);
                var goon = managed ? Add(180).Bot : new BotOwner { GetPlayer = new() { Position = new(180, 0, 0) } };
                goon.Profile.Info.Settings.Role = WildSpawnType.bossKnight;
                if (!managed) system.AddNative(goon);
                Poll();
                check(near.IsDormant && goon.gameObject.activeSelf && !system.DormantProfileIds.Contains(goon.ProfileId),
                    $"awake cap reserves a slot for an opted-out Goon (managed={managed})");
            }

            Reset(1);
            system._minAwakeBots = 6;
            Add(100);
            Add(150);
            Add(190);
            Poll();
            check(agents.Count(a => !a.IsDormant) == 1, "maximum wins a conflicting floor");
            Reset(1);
            var companion = Add(115);
            var neighbour = Add(120);
            Poll();
            check(!companion.IsDormant && !neighbour.IsDormant, "keep immediate encounters physical");

            Reset(1);
            near = Add(100);
            native = new BotOwner { GetPlayer = new() { Position = new(105, 0, 0) } };
            system.AddNative(native);
            Poll();
            check(!near.IsDormant && !system._vanillaDormant.Contains(native), "native neighbour stays present");

            Reset(2);
            system._minAwakeBots = 6;
            near = Add(80);
            far = Add(155, 2);
            Poll();
            check(!near.IsDormant && far.IsDormant, "floor cannot force an oversized group over budget");
            Reset(2);
            system._minAwakeBots = 6;
            far = Add(400, 3);
            Poll();
            check(far.IsDormant, "floor cannot force a distant oversized squad to stay awake");

            Reset(3);
            near = Add(85, 2);
            var oversized = Add(-125, 3);
            var filler = Add(170);
            Poll();
            check(!near.IsDormant && oversized.IsDormant && !filler.IsDormant && system.Spare(squads) == 0,
                "backfill a spare slot with a smaller group without splitting the larger one");
            Reset(2);
            Add(-100);
            Add(215, 2, sleeping: true);
            human.Position = new(2, 0, 0);
            system.Human(human);
            Poll();
            check(agents.Count(a => !a.IsDormant) == 1 && system.Spare(squads) == 1,
                "anticipating the player cannot overspend the last slot");

            Reset(4);
            var staged = Add(110, 2, sleeping: true);
            native = new BotOwner { GetPlayer = new() { Position = new(-90, 0, 0) } };
            system.AddNative(native);
            system.Run(agents, squads, wakeFirst);
            check(system.Spare(squads) == 1, "pending wakes and active native bots reserve real fight slots");
            Poll();
            check(!staged.IsDormant && system.Spare(squads) == 1, "completed wake is counted once");
            Reset(1);
            var staying = Add(120);
            var challenger = Add(-115, sleeping: true);
            Poll();
            check(!staying.IsDormant && challenger.IsDormant, "small distance changes keep the incumbent");
            challenger.Player.Position = new(-80, 0, 0);
            Poll();
            check(staying.IsDormant && !challenger.IsDormant, "closer dormant group can take the slot");

            foreach (var protection in new[] { "combat", "underFire", "healing", "hands", "cooldown", "external", "target", "scope", "view", "bleed", "exfil" })
            {
                Reset(1);
                var idle = Add(80);
                var protect = Add(180);
                switch (protection)
                {
                    case "combat": protect.Bot.InCombatLayer = true; break;
                    case "underFire": protect.Bot.Memory.IsUnderFire = true; break;
                    case "healing": protect.Bot.Medecine.Using = true; break;
                    case "hands": protect.BusyInventory = true; break;
                    case "cooldown": protect.Squad.DormancySleepAllowedAt = Time.time + 10; break;
                    case "external": protect.Bot.SleepBlocked = true; break;
                    case "target": system._targetedBy.Add(protect.Player.ProfileId, new Player()); break;
                    case "scope": protect.Bot.Scoped = true; break;
                    case "view": protect.Player.Position = new(0, 0, 180); break;
                    case "bleed": protect.LastHpDropTime = Time.time; break;
                    case "exfil": protect.Squad.ExtractRequested = protect.NearExfil = true; break;
                }
                Poll();
                check(!protect.IsDormant && idle.IsDormant, "reserve a slot for " + protection);
            }

            Reset(1);
            Add(90);
            var harmed = Add(160, sleeping: true);
            harmed.Player.HealthController.Hp -= 10;
            Poll();
            check(!harmed.IsDormant, "damage overrides deferral");
            Reset(1);
            Add(90);
            var next = Add(168, sleeping: true);
            next.Player.Position = new(0, 0, 168);
            Poll();
            check(!next.IsDormant, "visible sleeping body can wake");
            Reset(1);
            var close = Add(30);
            var second = Add(42);
            Poll();
            check(!close.IsDormant && !second.IsDormant, "do not disappear near a player");
        }
    }
}
