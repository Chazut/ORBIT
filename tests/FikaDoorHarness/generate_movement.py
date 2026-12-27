from pathlib import Path
import re
root=Path(__file__).resolve().parent
source=(root/'../../Orbit/Systems/MovementSystem.cs').resolve().read_text(encoding='utf-8')
def member(name):
    match=re.search(r'^    private [^\n]*\b'+name+r'\b[^\n]*\n    \{.*?^    \}',source,re.M|re.S)
    if not match: raise ValueError(name)
    return match.group(0)
parts=[member(n) for n in ['GhostPendingDoor','DoorOpenWatch','StartDoorWatch','SnapDoorOpen','TickDoorOpenWatches','TickGhostPendingDoors']]
doors=(root/'../../Orbit/Systems/MovementSystem.Doors.cs').read_text(encoding='utf-8-sig')
start=doors.index('    private static void SnapDoorState(')
parts.append(doors[start:doors.index('\n    }',start)+6])
constants='\n'.join(re.findall(r'^    private const float (?:GhostUnlockTimeoutSeconds|GhostOpenTimeoutSeconds|GhostSwingTimeoutSeconds|GhostSwingAngleEpsilon|DoorWatchTimeoutSeconds|DoorWatchMinPhaseDistance)[^\n]*',source,re.M))
helper=(root/"../../Orbit/Systems/MovementSystem.DoorCompletion.cs").resolve().read_text(encoding="utf-8-sig")
parts.append(helper[helper.index("    private static void FinishWatchedDoorInteraction"):helper.rfind("}")])
wrapper="""using EFT;using EFT.Interactive;
using UnityEngine;
using Orbit.Api;
// Generated from the current MovementSystem methods by generate_movement.py.
internal sealed class MovementDoorProbe {
    private enum GhostDoorStage { AwaitUnlock, AwaitOpen }
    internal sealed class Agent {public int Id=1;public Vector3 Position=default;public bool IsActive=true,IsDormant;public DoorBot Bot=new();public DoorPlayer Player=new();}
    private readonly Dictionary<long,DoorOpenWatch> _pendingDoorOpens=new();
    private readonly List<long> _doorWatchRemoveBuffer=new();
    private readonly List<GhostPendingDoor> _ghostPendingDoors=new();
    private static long DoorWatchKey(int agentId,int doorId)=>((long)agentId<<32)|(uint)doorId;
    private void GhostOpenDoor(Agent agent,Door door,string why,bool respectCooldown){ Opens++;door.DoorState=EDoorState.Open;door.CurrentAngle=90; }
    public int Opens;
    private static void AlignAfterOpening(Agent agent, Door door) { }
    private static void QueueGhostDoorCarveCheck(Agent agent, Door door) { }
    public int Pending=>_pendingDoorOpens.Count+_ghostPendingDoors.Count;
    public void Watch(Door door)=>StartDoorWatch(new Agent(),door,"Open");
    public void Watch(Agent a,Door d)=>StartDoorWatch(a,d,"Open");
    public void Ghost(Door door,bool unlock=false)=>_ghostPendingDoors.Add(new GhostPendingDoor {Door=door,Agent=new Agent(),Deadline=UnityEngine.Time.time+3,Stage=unlock?GhostDoorStage.AwaitUnlock:GhostDoorStage.AwaitOpen,StartAngle=door.CurrentAngle,DoorRevision=OrbitDoorEvents.Revision(door)});
    public void Tick(){TickDoorOpenWatches();TickGhostPendingDoors();}
    static class Log {public static void Info(string s){} public static void Debug(string s){} public static void Warning(string s){} }
"""
(root/'MovementDoorExtract.cs').write_text(wrapper+constants+'\n'+'\n'.join(parts)+'\n}',encoding='utf-8')
