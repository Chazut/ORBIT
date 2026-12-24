using Orbit.Api;
using Orbit.Systems;
using UnityEngine;

partial class Program
{
    static void RangeTests()
    {
        Squad Listener(GhostHearingCategory category, float distance)
        {
            var s = new Squad();
            foreach (var member in s.Members) { member.Bot.Category = category; member.Position = new(distance); member.Squad = s; }
            return s;
        }
        void Chances(Hearing h)
        {
            foreach (var p in h._cfg.GetType().GetFields().Where(p => p.Name.EndsWith("Pct"))) p.SetValue(h._cfg, 100);
        }
        foreach (var category in Enum.GetValues<GhostHearingCategory>().Except(new[] { GhostHearingCategory.None, GhostHearingCategory.OtherVanilla }))
        foreach (var suppressed in new[] { false, true })
        foreach (var native in new[] { false, true })
        foreach (var simulated in new[] { false, true })
        {
            var vanilla = category is GhostHearingCategory.Scav or GhostHearingCategory.Goons or GhostHearingCategory.Bosses
                or GhostHearingCategory.Cultists or GhostHearingCategory.Raiders or GhostHearingCategory.Rogues or GhostHearingCategory.Bloodhounds
                or GhostHearingCategory.Ruaf or GhostHearingCategory.BlackDivision;
            var range = suppressed ? (vanilla ? 80 : 120) : (vanilla ? 200 : 350);
            foreach (var outside in new[] { false, true })
            {
                var h = Start(); Chances(h);
                var s = Listener(category, range + (outside ? 1 : 0));
                var bot = new EFT.BotOwner { Category = category, Position = s.Members[0].Position };
                if (native) { h._vanillaGroups.Add(new object(), new() { bot }); h._vanillaDormant.Add(bot); }
                if (simulated)
                {
                    var unit = new GhostUnit(); var shooter = new Player { Position = new(0) };
                    unit.Agents.Add(new Agent { Player = shooter });
                    h.Weapon(shooter, suppressed); h.Fight(unit, new GhostUnit());
                }
                else h.Noise(new(0), suppressed ? 120 : 350, false, 4);
                if (native) h.Tick(); else h.Tick(s);
                var events = OrbitTelemetry.DrainGhostHearing();
                Check(outside ? events == null : events?.Count == 1,
                    $"Listener boundary {category} suppressed={suppressed} native={native} simulated={simulated} outside={outside}");
                if (!outside)
                {
                    Check(events[0].Range == range && events[0].Distance == range, "RR uses the listener's actual range");
                    var state = native ? h.GetNativeGhostHearingState(bot.ProfileId) : h.GetGhostHearingState(s.Members[0]);
                    Check(state.Range == (vanilla ? 200 : 350) && state.SuppressedRange == (vanilla ? 80 : 120), "RR circles match both listener limits");
                }
            }
        }

        // Each group evaluates the same noise using its own settings, without changing its identity.
        {
            var h = Start(); var pmc = Listener(GhostHearingCategory.Pmc, 250);
            var scav = Listener(GhostHearingCategory.Scav, 250); scav.Id = 13;
            h.Noise(new(0), 350, false, 4); h.Tick(pmc, scav);
            var events = OrbitTelemetry.DrainGhostHearing();
            Check(events.Count == 1 && pmc.InvestigateNoisePosition.HasValue && !scav.InvestigateNoisePosition.HasValue,
                "Default vanilla range is lower even for the same live shots");
        }
        foreach (var category in new[] { GhostHearingCategory.Pmc, GhostHearingCategory.PlayerScav, GhostHearingCategory.Scav, GhostHearingCategory.Isb })
        foreach (var suppressed in new[] { false, true })
        {
            var h = Start(); Chances(h);
            h._cfg.GhostHearingPlayersRange = 460; h._cfg.GhostHearingPlayersSuppressedRange = 170;
            h._cfg.GhostHearingVanillaRange = 280; h._cfg.GhostHearingVanillaSuppressedRange = 90;
            h._cfg.GhostHearingFactionsRange = 530; h._cfg.GhostHearingFactionsSuppressedRange = 210;
            var range = category == GhostHearingCategory.Scav ? (suppressed ? 90 : 280)
                : category == GhostHearingCategory.Isb ? (suppressed ? 210 : 530) : (suppressed ? 170 : 460);
            var s = Listener(category, range);
            h.Noise(new(0), suppressed ? 120 : 350, false, 4); h.Tick(s);
            var e = OrbitTelemetry.DrainGhostHearing()[0];
            var baseChance = category == GhostHearingCategory.Pmc ? .6f : category == GhostHearingCategory.PlayerScav ? .2f : 1f;
            Check(e.Range == range && Math.Abs(e.Chance - baseChance * .5f) < .00001f, "Custom range governs the chance falloff");
        }
        foreach (var firstSuppressed in new[] { false, true })
        {
            var h = Start(); h._cfg.GhostHearingPlayersRange = 100; h._cfg.GhostHearingPlayersSuppressedRange = 180;
            var s = Listener(GhostHearingCategory.Pmc, 150);
            h.Noise(new(0), firstSuppressed ? 120 : 350, false, 2);
            h.Noise(new(0), firstSuppressed ? 350 : 120, false, 2); h.Tick(s);
            Check(OrbitTelemetry.DrainGhostHearing()[0].Range == 180, "Mixed live fire selects the longer configured range in either arrival order");
        }
        foreach (var invalid in new[] { -30f, 0f, 10000f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var h = Start(); var s = Listener(GhostHearingCategory.Pmc, 100);
            h._cfg.GhostHearingPlayersRange = invalid; h._cfg.GhostHearingPlayersSuppressedRange = invalid;
            var state = h.GetGhostHearingState(s.Members[0]);
            var finite = !float.IsNaN(invalid) && !float.IsInfinity(invalid);
            Check(state.Range == (finite ? Math.Clamp(invalid, 50, 1000) : 350)
                && state.SuppressedRange == (finite ? Math.Clamp(invalid, 50, 1000) : 120), "Invalid imported range is bounded or falls back safely");
        }
        foreach (var category in new[] { GhostHearingCategory.None, GhostHearingCategory.OtherVanilla })
        {
            var h = Start(); var s = Listener(category, 100);
            h.Noise(new(0), 350, false, 4); h.Tick(s);
            Check(UnityEngine.Random.Calls == 0 && h.GetGhostHearingState(s.Members[0]).Range == 0, "Ranges never enable excluded hearing categories");
        }
    }
}
