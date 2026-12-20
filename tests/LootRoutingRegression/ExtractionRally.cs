using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;

public sealed partial class Strategy
{
    private int _updates, _dispatches;
    private Waypoint _available;

    private void UpdateAgents(Squad squad, out int exhausted)
    {
        exhausted = 0;
        _updates++;
    }

    private void AssignNewObjective(Squad squad)
    {
        if (squad.Objective.Location != null)
            throw new InvalidOperationException("Stale rally was retained during extraction search.");
        _dispatches++;
        squad.Objective.Location = _available;
    }

    internal static void TestExtractionRally(Action<bool, string> check)
    {
        // Customs: 42 interruptions between 08:54 and 09:23, all selecting the same car.
        foreach (var available in new[] { 667, 668, -1 })
        {
            var strategy = new Strategy(new WaypointSystem());
            var group = new Squad { CombatCallerMemberIdx = 1 };
            group.Objective.Location = group.CombatCallerWaypoint = new(1000098, WaypointCategory.Synthetic, new());
            check(!strategy.TryHandleExtractionRally(group), "ordinary rally keeps normal dispatch");
            group.ExtractRequested = true;
            for (var tick = 0; tick < 42; tick++)
            {
                if (tick == 19)
                    group.Objective.Location = group.CombatCallerWaypoint = new(1000099, WaypointCategory.Synthetic, new(9,0,0));
                check(strategy.TryHandleExtractionRally(group) && group.ExtractRequested
                    && ReferenceEquals(group.Objective.Location, group.CombatCallerWaypoint),
                    "supporters keep following a moving caller while intending to extract");
            }
            check(strategy._updates == 42 && strategy._dispatches == 0,
                "member updates including solo extraction continue without a squad exit search");
            group.CombatCallerMemberIdx = -1;
            if (available >= 0) strategy._available = new(available, WaypointCategory.Synthetic, new());
            check(strategy.TryHandleExtractionRally(group) && group.ExtractRequested
                && ReferenceEquals(group.Objective.Location, strategy._available),
                "grace end rechecks original exit, alternate exit or pending request");
            check(!strategy.TryHandleExtractionRally(group) && strategy._dispatches == 1,
                "the old caller cannot trigger a second search");
            group.CombatCallerWaypoint = null;
            group.Objective.Location = null;
            check(!strategy.TryHandleExtractionRally(group), "no caller means ordinary dispatch");
        }
    }
}
