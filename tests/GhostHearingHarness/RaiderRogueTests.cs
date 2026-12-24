using Orbit.Api;
using Orbit.Systems;
using UnityEngine;

partial class Program
{
    static void RaiderRogueTests()
    {
        foreach (var native in new[] { false, true })
        foreach (var raiders in new[] { 0, 20, 100 })
        foreach (var rogues in new[] { 0, 80, 100 })
        {
            var h = Start();
            h._cfg.GhostHearingRaidersPct = raiders;
            h._cfg.GhostHearingRoguesPct = rogues;
            var squads = new List<Squad>();
            foreach (var category in new[] { GhostHearingCategory.Raiders, GhostHearingCategory.Rogues })
            {
                if (native)
                {
                    var bot = new EFT.BotOwner { Category = category, Id = (int)category, Position = new(100) };
                    h._vanillaGroups.Add(new object(), new() { bot }); h._vanillaDormant.Add(bot);
                }
                else
                {
                    var squad = new Squad { Id = (int)category };
                    foreach (var a in squad.Members) { a.Bot.Category = category; a.Position = new(100); }
                    squads.Add(squad);
                }
            }
            h.Noise(new(0), 350, false, 4); h.Tick(squads.ToArray());
            var events = OrbitTelemetry.DrainGhostHearing() ?? new();
            Check(events.Count == (raiders > 0 ? 1 : 0) + (rogues > 0 ? 1 : 0), "Each probability independently enables its listener category");
            foreach (var e in events)
            {
                var expected = e.Personality == "Raiders" ? raiders : rogues;
                Check(Math.Abs(e.Chance - expected / 100f * .75f) < .00001f && e.Range == 200,
                    "Separate probabilities retain the shared vanilla hearing distance and falloff");
            }
        }
    }
}
