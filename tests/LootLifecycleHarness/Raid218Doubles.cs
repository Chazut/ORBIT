namespace Orbit.Entities
{
    public class MarkedRushPort
    {
        public bool CollectingMarkedRoom=true;
        public bool CollectingCustomArea => false;
        public void RecordRoomLoot(Agent agent, Orbit.Navigation.Waypoint point, bool taken, bool noPlacement, bool blocked, bool failed) { }
    }
    public class CampPort {
        public bool Active, Preserve; public object PendingAirdrop;
        public bool PreserveInterruptedAirdropLoot(Orbit.Entities.Squad s, Orbit.Navigation.Waypoint p, Orbit.Systems.WaypointSystem w) => Preserve && p.IsAirdrop;
    }
    public class MainObjective { public bool ExtractCamp, Completed; public static bool HasPendingExtractCamp(System.Collections.Generic.List<MainObjective> m)=>m.Exists(x=>x.ExtractCamp&&!x.Completed); }
}
