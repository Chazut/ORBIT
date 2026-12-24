using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
namespace Orbit.Systems {
internal enum OperationStepKind { Access }
internal class OperationStep { public OperationStepKind Kind; public Door Object; public Func<Vector3,bool> InteractionCheck => p=>true; }
public partial class WaypointSystem {
 internal bool TryOperationPoint(Agent actor, OperationStep step, OperationRouteSearch search, out Vector3 point, out bool final, int expansion, IReadOnlyList<Vector3> history)
  => search.Find(actor.Position, step.Object.transform.position, out point, out final, expansion, history, floorAware:true);
}}
namespace Orbit.Navigation {
internal static class OperationSwitchReach {
 internal readonly struct Result(bool reachable, Vector3 point) { internal readonly bool Reachable=reachable; internal readonly Vector3 Point=point; internal string Diagnostics=>"fixture"; }
 internal static Result Evaluate(Vector3 feet,Door door)=>new(true,door.transform.position);
}}
