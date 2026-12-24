namespace Orbit.Systems;

internal class AmbushSite { }
internal class ExtractCampApproach { }
internal sealed class AirdropApproach { internal bool Active=true; internal bool Owns(Orbit.Entities.Agent a)=>Active; }
internal sealed class CampPlan { internal AirdropApproach Approach; internal bool Active=true; internal bool Owns(Orbit.Entities.Agent a)=>Active; }
internal sealed class OperationPlan { internal bool Active=true; internal bool Owns(Orbit.Entities.Agent a)=>Active; }

internal sealed class RushPlan { internal bool Active=true; internal bool Owns(Orbit.Entities.Agent a)=>Active; }

internal sealed class MainApproach { internal bool Owns(Orbit.Entities.Agent a)=>false; }
