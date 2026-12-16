from pathlib import Path
import sys
root=Path(__file__).resolve().parents[2]
path=Path(sys.argv[1]) if len(sys.argv)>1 else root/'Orbit/Systems/WaypointSystem.cs'
source=path.read_text(encoding='utf-8-sig')
def method(signature):
    start=source.index(signature);end=source.index('{',start)+1;depth=1
    arrow=source.find('=>',start)
    if 0<=arrow<end: return source[start:source.index(';',arrow)+1]
    while depth:
        depth+=(source[end]=='{')-(source[end]=='}');end+=1
    return source[start:end]
names=['    internal static bool AllAliveMembersValueSkipped(', '    private Waypoint AssignWaypoint(', '    private Vector2Int ChooseAssignmentCell(', '    private Waypoint CommitWaypoint(', '    private '+('bool' if 'private bool RollForceUnlockForPick' in source else 'void')+' RollForceUnlockForPick(',
       '    internal bool TryPrepareMemberWaypoint(', '    private static bool MemberRejected(', '    private static bool CanSelectMemberDoorTarget(',
       '    private static bool HasFailedDoorOnPath(', '    private bool IsWaypointReachable(', '    private bool TryReachabilityWithoutPath(', '    private bool ApplyReachability(', '    private static bool CategoryAllowsLockedDoorBypass(', '    private static bool IsPersonalLootRoute(', '    private List<Door> CollectNearbyLockedDoors(', '    public Waypoint FindLootSplinterForFollower(',
       '    public Waypoint FindNearbySweepTarget(', '    public Waypoint FindRoamSplinterForMember(',
       '    private Waypoint PickFromCell(in Cell cell, Entity entity, Vector2Int coords, HashSet<float> exhaustedFloors)']
(Path(__file__).parent/'Selection.Generated.cs').write_text('using System.Runtime.CompilerServices;using UnityEngine.AI;using EFT;using Orbit.Entities;using Orbit.Navigation;using EFT.Interactive;using UnityEngine;using Random=UnityEngine.Random;namespace Orbit.Systems;public partial class WaypointSystem {\n'+'\n'.join(method(n) for n in names)+'\n}',encoding='utf-8')
print('Prepared actual assignment, door policy and nearby selection from',path)

source=(root/'Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs').read_text(encoding='utf-8-sig')
names=['    private static void MaintainDoorCarvers(', '    private static bool NeedsLockedDoor(', '    private static bool SquadAnyMemberInCombat(']
(Path(__file__).parent/'Carvers.Generated.cs').write_text('using Orbit.Entities;using Orbit.Systems;namespace Orbit.Tasks.Strategies;public static class CarverStrategy { public static void Tick(Squad squad)=>MaintainDoorCarvers(squad);\n'+'\n'.join(method(n) for n in names)+'\n}',encoding='utf-8')
