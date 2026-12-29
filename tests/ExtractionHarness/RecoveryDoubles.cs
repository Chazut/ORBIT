using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
namespace UnityEngine
{
    public partial struct Vector3
    {
        public static Vector3 zero => default;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
    }

    public static partial class Mathf
    {
        public const float PI = MathF.PI;
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Cos(float x) => MathF.Cos(x);
        public static float Sin(float x) => MathF.Sin(x);
    }
    public struct LayerMask { public int value; }
    public static partial class Physics { public static bool Linecast(Vector3 a,Vector3 b,out object hit,int mask){hit=null;return Blocked;} }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public NavMeshPathStatus status; public Vector3[] corners; }
    public static partial class NavMesh
    {
        public static bool Connected=true;public static int PathQueries;
        public static Func<Vector3, Vector3, NavMeshPath, bool> Route;
        public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath path)
        {PathQueries++;if(Route!=null)return Route(a,b,path);path.corners=Connected ? new[]{a,b} : Array.Empty<Vector3>();path.status=Connected?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathInvalid;return Connected;}
    }
}
public class BotMover
{
    public Orbit.Entities.Bot _owner;
    public Vector3 _lastGoodCastPoint,_prevSuccessLinkedFrom,_prevLinkPos,PositionOnWayInner;
    public float _lastGoodCastPointTime,_prevPosLinkedTime,_prevOffsetGoodCastedTime;
    public Vector3 _positionOnWayCasted,_prevOffsetGoodCasted;
    public bool _linkedToNavmeshInitially;
}
namespace Orbit.Entities
{
    public enum HardStuckStatus { None }
    public class Counter {public void Reset(){}}
    public class HardStuck {public HardStuckStatus Status;public float Timer;public Counter AverageSpeed=new(),PositionHistory=new();}
    public class SoftStuck
    {
        public float NextEscapeAt, EscapeCheckAt = -1f;
        public int EscapeTries;
        public Vector3 EscapeFrom, EscapeLanding;
        public void Reset() { }
    }
    public class Stuck
    {
#if SPT5
        internal readonly Orbit.Systems.TravelProgressWatch TravelProgress = new();
#endif
        internal readonly LocalEscapeSearch LocalEscape=new();public bool IdleRescueIntent;public bool IdleRescueNotStranded;public float IdleRescueLastObservedAt=-1;public float AvoidPinnedAt=-1f;
        public HardStuck Hard=new();public SoftStuck Soft=new();public int GhostInvalidPathStreak;
        internal readonly OrbitMovementRecovery Recovery=new();
        public Vector3 IdleRescueAnchor;public float IdleRescueSince=-1,IdleRescueLastMovingAt=-1;
        public float SpawnIslandNextProbeAt;
    }
    public partial class Agent { public Stuck Stuck=new(); }
    public partial class Squad { public int ConsecutiveDispatchFailures;public float NextDispatchAttemptAt;public Agent Leader; }
    public partial class Bot {public bool IsDead;}
    public class MovementContext
    {
        public int GroundMask = 1;
        public bool InNativeTraversal;
        public bool IsGrounded = true;
        public float FreefallTime;
    }
    public class Health { public bool IsAlive=true; }
    public partial class Player
    {
        public MovementContext MovementContext = new();
        public Health HealthController=new();public Vector3 Position=>Transform.position;public int Teleports;
        public void Teleport(Vector3 p){Transform.position=p;Teleports++;}
    }
}
namespace Orbit.Systems
{
    public partial class MovementSystem
    {
        private static bool IsNativeTraversal(Player player) => player.MovementContext.InNativeTraversal;
        internal bool LogStuckProbe(Agent agent, string source = "repath") => true;
        private readonly WaypointSystem _waypointSystem=new();
        private bool IsPathComplete(Vector3 a,Vector3 b){var ok=NavMesh.CalculatePath(a,b,NavMesh.AllAreas,_rescuePath);_rescueStatus=_rescuePath.status;_rescueQueries=1;return ok&&_rescueStatus==NavMeshPathStatus.PathComplete;}
        private Vector3[] _rescueCorners => _rescuePath.corners;private NavMeshPathStatus _rescueStatus;private int _rescueQueries;
        private readonly NavMeshPath _rescuePath=new();
        private bool IsPathCompleteForAgent(Agent agent,Vector3 a,Vector3 b)=>IsPathComplete(a,b)&&!agent.Stuck.Recovery.Avoid.Touches(_rescuePath.corners,out _);
        private readonly List<Player> _humanPlayers=new();
        private static LayerMask TeleportVisLayerMask=new(){value=1};
        public bool SourceSafe=true;
        private bool TeleportSafe(Agent a,List<Player> humans)=>SourceSafe;
        private static void ResetPath(Agent a){a.Movement.Status=MovementStatus.Stopped;a.Movement.Path=null;a.Movement.HasPath=false;}
        public int RecoveryPathQueries { get; private set; }
        public void RescueTick(Agent agent)
        {
            var before = NavMesh.PathQueries;
            agent.Bot.GetPlayer = agent.Player;
            _recoveryAgents = agent.Squad?.Members;
            ObserveRescueProgress(agent);
            TryIdleIslandRescue(agent);
            RecoveryPathQueries += NavMesh.PathQueries - before;
        }
    }
}
namespace Orbit.Navigation { public static class DangerZones {public static bool IsInside(Vector3 p)=>false;} }
namespace Orbit.Systems { public partial class WaypointSystem {public void ClearSquadUnreachability(Squad squad){} internal int SquadUnreachableCount(Squad squad)=>0; internal static readonly System.Collections.Generic.List<Orbit.Navigation.Waypoint> NearForTest=new(); internal void CollectWaypointsNear(UnityEngine.Vector3 pos,float radius,System.Collections.Generic.List<Orbit.Navigation.Waypoint> into){into.AddRange(NearForTest);} } }
