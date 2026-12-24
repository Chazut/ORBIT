using Orbit.Api;
using Orbit.Systems;
using UnityEngine;

partial class Program
{
    static void RuleTests()
    {
        foreach (var native in new[] { false, true })
        {
            (Hearing H, Squad S, EFT.BotOwner B) Setup()
            {
                var h = Start(); var s = new Squad(); var b = new EFT.BotOwner();
                foreach (var a in s.Members) a.Squad = s;
                if (native) { h._vanillaGroups.Add(new object(), new() { b }); h._vanillaDormant.Add(b); }
                return (h, s, b);
            }
            void Tick(Hearing h, Squad s) { if (native) h.Tick(); else h.Tick(s); }
            foreach (var minimum in new[] { 1, 6, 30 })
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingMinShots = minimum;
                h.Noise(new(0), 350, false, minimum - 1); Tick(h, s);
                Check(UnityEngine.Random.Calls == 0, "Custom minimum rejects too few real shots");
                h.Noise(new(0), 350, false); Time.time += 2; Tick(h, s);
                Check(OrbitTelemetry.DrainGhostHearing()?.Single().Shots == minimum, "Custom minimum triggers at exact threshold");
            }
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingMinShots = 30;
                h.Noise(new(0), 350, true); Tick(h, s);
                Check(OrbitTelemetry.DrainGhostHearing()?.Single().Simulated == true, "Shot threshold does not delay simulated combat");
            }
            foreach (var cooldown in new[] { 0f, 10f, 300f })
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingCooldownSeconds = cooldown;
                h.Noise(new(0), 350, false, 4); Tick(h, s); OrbitTelemetry.DrainGhostHearing();
                s.InvestigateNoisePosition = null; b.Investigating = false;
                Time.time += cooldown > 0 ? cooldown - 2 : 2;
                // A separate remembered combat, not a second roll on the first event.
                h.Noise(new(-100), 350, false, 4); Tick(h, s);
                var state = native ? h.GetNativeGhostHearingState(b.ProfileId) : h.GetGhostHearingState(s.Members[0]);
                if (cooldown > 0)
                {
                    Check(OrbitTelemetry.DrainGhostHearing() == null && state.State == "Cooldown", "Custom cooldown blocks and RR reports it");
                    Time.time += 2; Tick(h, s);
                }
                Check(OrbitTelemetry.DrainGhostHearing()?.Count == 1, "Different combat is eligible at the cooldown boundary");
            }
            foreach (var expired in new[] { false, true })
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingMemorySeconds = 10;
                h.Noise(new(0), 350, false, 4); Time.time += expired ? 11 : 10; Tick(h, s);
                Check(expired ? OrbitTelemetry.DrainGhostHearing() == null : OrbitTelemetry.DrainGhostHearing()?.Count == 1,
                    "Real combat follows configured memory boundary");
            }
            foreach (var radius in new[] { 20f, 40f, 60f })
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingClusterRadius = radius;
                h.Noise(new(0), 350, false, 2); h.Noise(new(-40), 350, false, 2); Tick(h, s);
                Check(radius < 40 ? h.Count == 2 && OrbitTelemetry.DrainGhostHearing() == null
                    : h.Count == 1 && OrbitTelemetry.DrainGhostHearing()?.Single().Shots == 4,
                    "Configured radius splits or combines real shots at its boundary");
            }
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingMemorySeconds = 10;
                h.Noise(new(0), 350, false, 2); Time.time += 9; h.Noise(new(0), 350, false, 2);
                Time.time += 9; Tick(h, s);
                Check(OrbitTelemetry.DrainGhostHearing()?.Single().Shots == 4, "Recent shots extend the configured memory window");
            }
            foreach (var expired in new[] { false, true })
            {
                var (h, s, b) = Setup(); h._cfg.GhostHearingMemorySeconds = 10;
                var shooter = new GhostUnit(); shooter.Agents.Add(new Agent { Player = new Player { Position = new(0) } });
                h.Fight(shooter, new GhostUnit(), 20); Time.time += expired ? 31 : 30; Tick(h, s);
                Check(expired ? OrbitTelemetry.DrainGhostHearing() == null : OrbitTelemetry.DrainGhostHearing()?.Count == 1,
                    "Simulated memory begins at combat end");
            }
        }
    }
}
