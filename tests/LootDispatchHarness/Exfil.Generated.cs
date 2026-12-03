// Exfil selection is a dependency port here. Production selection is covered by Raid231Harness.
using Orbit.Entities;using Orbit.Navigation;using UnityEngine;
namespace Orbit.Systems;public partial class WaypointSystem {
 public bool ExfilSearchPending(Squad s,Agent a=null)=>false;
 public Waypoint FindNearestEligibleExfil(Squad s,Agent solo=null) {ExfilScans++;return Exfil;}
}
