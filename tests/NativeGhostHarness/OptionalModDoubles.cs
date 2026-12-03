using EFT;
using UnityEngine;

// Contract doubles for optional installed mod APIs. They are not a Unity or real raid test.
namespace TacticalToasterUNTARGH.Components
{
    public class BotUntarManager
    {
        public bool Assigned = true;
        public CustomNavigationPoint guardPoint = new() { Position = new(6, 0, 0) };
        public bool CanDoCheckpointActions() => Assigned;
        public bool HasAssignedCheckpoint() => Assigned;
        public bool guardPointDirty;
        public CustomNavigationPoint NextCover;
        public int Searches;
        public CustomNavigationPoint GetCheckpointCoverPoint() { Searches++; return NextCover; }
        public void SetGuardPoint(CustomNavigationPoint point) => guardPoint = point;
    }
}
namespace RUAFComeHome.Components
{
    public class BotRuafManager
    {
        public bool Assigned = true;
        public CustomNavigationPoint guardPoint = new() { Position = new(6, 0, 0) };
        public bool CanDoCheckpointActions() => Assigned;
        public bool HasAssignedCheckpoint() => Assigned;
        public bool guardPointDirty;
        public CustomNavigationPoint NextCover;
        public int Searches;
        public CustomNavigationPoint GetCheckpointCoverPoint() { Searches++; return NextCover; }
        public void SetGuardPoint(CustomNavigationPoint point) => guardPoint = point;
    }
}
namespace TacticalToasterUNTARGH.Behavior.Actions
{
    public class GoToCheckpoint { }
    public class SitAtCheckpoint { }
    public class SwitchCheckpointCover { }
}
namespace RUAFComeHome.Behavior.Actions
{
    public class GoToCheckpoint { }
    public class SitAtCheckpoint { }
    public class SwitchCheckpointCover { }
}
namespace RoguesVRaiders
{
    public static class SquadRegistry
    {
        public static readonly HashSet<BotOwner> Members = [];
        public static bool IsRvRSquadMember(BotOwner bot) => Members.Contains(bot);
    }
}
namespace RoguesVRaiders.Objective
{
    public class TravelLogic { }
    public class PatrolLogic { }
    public class LockdownLogic { }
    public class HuntLogic { }
    public sealed class SquadBlackboard
    {
        public readonly Dictionary<BotOwner, Vector3> LastOrderTarget = [];
        public Vector3 Target = new(12, 0, 0);
        public float DwellUntil;
        public int Decisions, Orders;
        public void OriginalOrder(BotOwner bot)
        {
            Decisions++;
            if (Time.time < DwellUntil) { bot.Mover.Stop(); return; }
            if (LastOrderTarget.TryGetValue(bot, out var previous) && previous == Target) return;
            LastOrderTarget[bot] = Target; Orders++;
            bot.Mover.GoToPoint(Target, true, 0.5f);
        }
    }
    public static class RvRObjectiveController
    {
        public static readonly Dictionary<BotsGroup, SquadBlackboard> Boards = [];
        public static SquadBlackboard GetBlackboard(BotsGroup group) => Boards.GetValueOrDefault(group);
    }
}
