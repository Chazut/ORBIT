using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float time; }
    public class MonoBehaviour { }
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>(float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude>0?this*(1/magnitude):new();
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 zero=>new();
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    public record struct Vector2Int(int x,int y) { public static Vector2Int operator -(Vector2Int a,Vector2Int b)=>new(a.x-b.x,a.y-b.y); }
    public static class Mathf {
        public static float Min(float a, float b)=>Math.Min(a,b);
        public const float PI=(float)Math.PI;
        public static int Abs(int n)=>Math.Abs(n); public static float Abs(float n)=>Math.Abs(n);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi);
        public static float Cos(float n)=>(float)Math.Cos(n); public static float Sin(float n)=>(float)Math.Sin(n);
    }
    public static class Random {
        public static float value=.999f;
        public static int IntOffset;
        public static int Range(int a,int b)=>a+IntOffset%(b-a);
        public static float Range(float a,float b)=>(a+b)/2;
    }
}
namespace EFT
{
    public enum WildSpawnType { Pmc,Scav }
    public class BotOwner { public bool IsDead; public Memory Memory=new();public Profile Profile=new();public Vector3 Position; }
    public class Memory { public bool HaveEnemy,IsUnderFire; }
    public class Profile { public Info Info=new();public bool PlayerScav; }
    public class Info { public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role=WildSpawnType.Pmc; }
}
namespace EFT.Interactive
{
    public enum EDoorState { Locked, Open }
    public class Door { public EDoorState DoorState; }
    public class ExfiltrationPoint : MonoBehaviour { public string name="car"; }
}
namespace Orbit.Navigation
{
    internal static class CorpseApproach { internal const float SearchRadiusSqr = 25f; }
    // This fixture has no gate objects. Real bunker access is covered by ExtractionHarness.
    internal static class KeyedExfilAccess
    {
        internal static bool Applies(Waypoint point) => point?.ExfilGate != null;
        internal static bool Available(Waypoint point) => throw new NotSupportedException();
        internal static bool Accepted(Squad squad, Agent agent) => throw new NotSupportedException();
    }

    internal static class InterchangeExitWalk { internal const string Car="ex_interchange_pmc_auto"; }
    public static partial class ExfilArrival
    {
        public static bool IsSharedTimer(EFT.Interactive.ExfiltrationPoint e)=>e.name==InterchangeExitWalk.Car;
        public static bool IsUnavailable(EFT.Interactive.ExfiltrationPoint e)=>e.name==InterchangeExitWalk.Car;

    }
}
namespace Orbit.Helpers
{
    public static class Extensions
    {
        public static bool IsPMC(this EFT.WildSpawnType r)=>r==EFT.WildSpawnType.Pmc;
        public static bool IsScav(this EFT.WildSpawnType r)=>r==EFT.WildSpawnType.Scav;
        public static bool WillBeAPlayerScav(this EFT.Profile p)=>p.PlayerScav;
    }
}
namespace Orbit.Config { public class Range(float a,float b) { public float SampleGaussian()=>(a+b)/2; } }
namespace Orbit.Sain
{
    public class Personality { public float ScavengeSweepRadius=10; public float SplinterSearchRadius=50; public PersonalityArchetype Archetype=PersonalityArchetype.Average; }
    public static class PersonalityProfile {
        public static Orbit.Settings.SquadLootWaitStyle Style=new();
        public static PersonalityArchetype LastArchetype;
        internal static Orbit.Settings.SquadLootWaitStyle LootWaitStyleFor(PersonalityArchetype a){LastArchetype=a;return Style;}
    }
    public static class PersonalityFallback { public const float ScavengeSweepRadius=10, LootCoverage=1; public const float SplinterSearchRadius=50; }
}
namespace Orbit
{
    public static class Log
    {
        public static List<string> Messages=new();
        public static void Debug(string s)=>Messages.Add(s);
        public static void Info(string s)=>Messages.Add(s);
        public static void Warning(string s)=>Messages.Add(s);
    }
    public static class ServerConfig
    {
        public static MainSettings MainObjectives=new();
        public static RushSettings Rush=new();
        public class RushSettings { public bool Allows(string category)=>category=="PMC"; }
        public class MainSettings { public bool ExtractOnAllCompleted=true; public float RoamSplinterRadius=50,SyntheticVisitCooldownSeconds=120; }
    }
}
namespace Orbit.Looting { public class OrbitLootHandler { public bool LootTaskRunning;public void Cancel()=>LootTaskRunning=false; } }
namespace Orbit.Entities
{
    public class CampPort { public object PendingAirdrop,RetryMain; public bool AirdropPaused; public bool ReservesPendingAirdrop => PendingAirdrop != null && !AirdropPaused; public bool Owns(Agent agent) => false; }
    public class Agent
    {
        public object UnlockedRooms;
        public int Id;public Squad Squad;
        public int LoSBlockedPoiId=-1; public float LoSBlockedSinceTime=-1;
        public string BotCategory="PMC"; public Look Look=new();
        public EFT.Player Player=new();public ArrivalFailureHistory ArrivalFailures=new();
        public EFT.BotOwner Bot=new();
        public Objective Objective=new();public Guard Guard=new();
        public bool IsActive=true,SoloExtractRequested,IsDormant;
        public bool SoloExtractIsEmergency;
        internal Orbit.Tasks.LootExtractSweep LootExtractSweep;
        public Waypoint SoloExtractTarget;public string SoloExtractReason;
        public readonly List<int> OwnKillCorpseIds=new();
        public int OwnKillCorpseLocId; // Compiles historical dispatch for the baseline replay.
        public HashSet<int> ValueSkippedPoiIds=new();
        internal readonly Orbit.Navigation.EscortProgress EscortProgress=new();
        public readonly Orbit.Navigation.MemberWaypointRejections AccessRejectedPoiIds=new();
        public Orbit.Looting.OrbitLootHandler LootHandler;
        public Vector3 Position { get=>Bot.Position;set=>Bot.Position=value; }
        public override string ToString()=>$"Agent(Id: {Id}, BsgId: {Id}, Name: test{Id})";
    }
    public class Guard { public CoverPoint? CoverPoint; }
    public class Look { public Vector3? Target; }
    public class Squad
    {
        public bool ObjectiveSuspendedForSoloExtraction;
        public float CorpseWatchdogSince;
        public Orbit.Systems.OperationPlan Operation;public Orbit.Systems.RushPlan Rush;
        public readonly Orbit.Systems.MainApproachPort MainApproach=new();
        public bool PendingDispatchCompletedCurrent;public float NextDispatchAttemptAt;public bool FailedDispatchWasExtract;public Vector3 FailedDispatchPosition;
        public int Id=3;public Waypoint NearestExfilCached;public float NearestExfilCachedAt=-999;public bool ExfilEligibilityLogged;
        internal readonly Orbit.Systems.CorpseEscort CorpseEscort=new();
        internal readonly Orbit.Systems.BossRushLoot BossLoot=new();
        public readonly CampPort Camp=new();
        public SquadObjective Objective=new();
        public List<Agent> Members=new();
        public int Size=>Members.Count;public Agent Leader=>Members[0];public int TargetMembersCount=3;
        public List<MainObjective> MainObjectives=new();
        public int CombatCallerMemberIdx=-1,ConsecutiveFailedDispatches,ConsecutiveDispatchFailures;
        public void ReleaseIslandPin(){ConsecutiveDispatchFailures=0;NextDispatchAttemptAt=0f;}
        public int PendingOwnKillKillerAgentId=-1,PendingOwnKillCorpseLocId;
        public bool ExtractRequested;public Waypoint PreInterruptObjectiveLocation;
        public string ExtractRequestedReason;
        internal bool RaidTimeDeparture;
        internal Orbit.Tasks.LootExtractSweep LootExtractSweep;
        public float GhostFightUntil=-999;
        public HashSet<int> CompletedPoiIds=new();
        public Dictionary<int,float> RecentlyVisitedPoiCooldowns=new();
        public Sain.Personality Personality=new();
        public override string ToString()=>"Squad(id: 3)";
    }
}
namespace Orbit.Tasks.Actions
{
    public static class GotoObjectiveAction
    {
        public static bool IsLootableForAgent(Agent a,Waypoint w)=>!a.ValueSkippedPoiIds.Contains(w.Id)
            && w.Category is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot or WaypointCategory.Corpse;
    }
}
namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        public bool ReadyUnlockedRoom(Agent agent) => agent.UnlockedRooms != null;
        public bool TickUnlockedRoom(Agent agent) => ReadyUnlockedRoom(agent);
        public void CancelUnlockedRooms(Agent agent) => agent.UnlockedRooms = null;
        public bool IsLocalKillRoam(Agent a,MainObjective m)=>false;
        public Waypoint FindKillPatrolForMember(Agent a,MainObjective m,out bool pending){pending=false;return null;}
        public Waypoint Roam,Next,OwnKill,Exfil,Follower,EscortPick;
        public void CancelMemberAccess(Agent member) => PendingPick=null;
        public Waypoint FindNearbySweepTarget(Vector3 center, Agent agent, float radius, bool escort)
            => escort && EscortPick != null && !Claims.Contains(EscortPick.Id) && (center-EscortPick.Position).sqrMagnitude <= radius*radius ? EscortPick : null;
        public Func<Squad,Waypoint,bool> PrepareMember;
        public bool TryPrepareMemberWaypoint(Squad squad,Waypoint point)=>PrepareMember?.Invoke(squad,point) ?? true;
        public bool AccessPending;public Waypoint PendingPick,PendingParent;
        public bool TryResumeMemberWaypoint(Agent member,out Waypoint pick,out Waypoint parent){pick=PendingPick;parent=PendingParent;return pick!=null;}
        public bool TryPrepareMemberWaypoint(Agent member,Waypoint pick,Waypoint parent,out bool pending){pending=AccessPending;if(pending){PendingPick=pick;PendingParent=parent;return false;}PendingPick=null;return TryPrepareMemberWaypoint(member.Squad,pick);}
        internal Waypoint FindNearbyExtractLoot(Orbit.Tasks.LootExtractSweep sweep)=>Next;
        private readonly Dictionary<int,int> claimOwners=new();
        public void ReleaseClaim(int id,int agentId)
        {
            if (claimOwners.TryGetValue(id,out int owner) && owner!=agentId) return;
            Claims.Remove(id);claimOwners.Remove(id);
        }
        public int Requests,RoamSearches;public Vector2Int Cell=new(8,3);
        public Func<Squad,Waypoint> OnRequest;
        public List<Vector3> RequestPositions=new();
        public HashSet<int> Claims=new();
        public Vector2Int WorldToCell(Vector3 p)=>Cell;
        public static float XzDistanceSqr(Vector3 a,Vector3 b)=>(a.x-b.x)*(a.x-b.x)+(a.z-b.z)*(a.z-b.z);
        private const float NearestExfilCacheTtlSeconds=2;
        public int ExfilScans;
        private void LogEligibleExfilsForSquad(Squad s,bool? pmc){}
        private Waypoint ScanNearestReachableExfil(Squad s,bool? pmc,Vector3 p,bool ignoreEntry,out Waypoint partial)
        { ExfilScans++;partial=null;return Exfil!=null && !s.CompletedPoiIds.Contains(Exfil.Id)?Exfil:null; }
        public Waypoint TryPickOwnKillCorpse(Squad s)=>OwnKill;
        public bool TryClaim(int id,int agentId)
        {
            if (!Claims.Add(id)) return claimOwners.TryGetValue(id,out var owner) && owner==agentId;
            claimOwners[id]=agentId;return true;
        }
        public bool IsClaimedByOther(int id,int agentId)=>Claims.Contains(id) && (!claimOwners.TryGetValue(id,out var owner)||owner!=agentId);
        public bool IsClaimed(int id)=>Claims.Contains(id);
        public Waypoint FindRoamSplinterForMember(Vector3 p,Vector3 c,Squad s,HashSet<int> ids,float r,
            bool allowLooseLoot,bool allowContainerLoot,bool allowCorpse,bool allowSynthetic)
        { RoamSearches++;return Roam!=null && !ids.Contains(Roam.Id) && !Claims.Contains(Roam.Id)?Roam:null; }
        public Waypoint FindLootSplinterForFollower(Waypoint a,Squad s,HashSet<int> ids,float r)=>Follower!=null && !ids.Contains(Follower.Id)?Follower:null;
        public Waypoint RequestNear(Squad s,Vector3 p,Waypoint previous)
        { Requests++;RequestPositions.Add(p);return OnRequest!=null?OnRequest(s):Next; }
    }
}

namespace Orbit.Tasks { public static class QuestObjectiveRecovery { public static void Retire(Orbit.Entities.Squad s, Orbit.Navigation.Waypoint w, string reason) { } } }
