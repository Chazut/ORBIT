namespace Orbit.Systems {
public class OperationPlan {public bool Owns(Orbit.Entities.Agent a)=>false;}
public class RushPlan {public bool Owns(Orbit.Entities.Agent a)=>false;}
public class MainApproachPort {public bool Owns(Orbit.Entities.Agent a)=>false;public bool Tick(Orbit.Entities.Squad s,WaypointSystem w,bool combat)=>false;}
public class AmbushSite {}
public class ExtractCampApproach {public static bool Owns(Orbit.Entities.Squad s,Orbit.Entities.Agent a)=>false;}
public partial class WaypointSystem {public Orbit.Navigation.Waypoint TryFindOpportunisticAirdrop(Orbit.Entities.Agent a)=>null;public bool TickExtractCampApproach(Orbit.Entities.Squad s)=>false;public bool Pending;public bool DispatchPending(Orbit.Entities.Squad s)=>Pending;}
}
