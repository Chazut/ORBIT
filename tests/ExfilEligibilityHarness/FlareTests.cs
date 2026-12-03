using System;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Systems;

static class FlareTests
{
    public static void Run(Action<bool, string> check)
    {
        var squad = new Squad();
        squad.Leader.Bot.Profile.Info.Settings.Role = WildSpawnType.Pmc;
        squad.Leader.Bot.Profile.Info.Side = EPlayerSide.Usec;
        foreach (var fallback in new[] { false, true })
        foreach (var solo in new[] { false, true })
        foreach (var pair in new[] { ("TarkovStreets", "E9_sniper"), ("Sandbox", "Sniper_exit"),
                     ("Sandbox_high", "Sniper_exit"), ("bigmap", "customs_sniper_exit"), ("Woods", "wood_sniper_exit") })
        {
            var selector = new WaypointSystem(pair.Item1);
            foreach (var sceneName in new[] { false, true })
            {
                // Native flare exits advertise RegularMode and no requirements, as in raid 372.
                var exit = new ExfiltrationPoint {
                    name = sceneName ? pair.Item2 : "scene_wrapper",
                    Settings = new() { Name = sceneName ? "" : pair.Item2.ToUpperInvariant() },
                    Status = EExfiltrationStatus.RegularMode, Requirements = Array.Empty<ExfiltrationRequirement>()
                };
                check(!selector.Eligible(squad, true, exit, fallback, solo ? squad.Leader : null),
                    $"flare exit {pair.Item2} must not be selected (fallback={fallback}, solo={solo}, scene={sceneName})");
            }
            var ordinary = new ExfiltrationPoint { name = "Exit_E2", Settings = new() { Name = "E2" } };
            check(selector.Eligible(squad, true, ordinary, fallback, solo ? squad.Leader : null),
                "Sewer River remains eligible with the same native requirements");
            ordinary.Settings.Name = "another_sniper_exit";
            check(selector.Eligible(squad, true, ordinary, fallback, solo ? squad.Leader : null),
                "unrelated names containing sniper are not excluded");
        }
    }
}
