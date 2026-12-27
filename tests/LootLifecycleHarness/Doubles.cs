using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "fixture";
        public bool Destroyed;
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.Destroyed, bn = ReferenceEquals(b, null) || b.Destroyed;
            return an || bn ? an == bn : ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this,other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public class MonoBehaviour : Object { public Transform transform = new(); }
    public class GameObject
    {
        public bool activeInHierarchy=true;
        public readonly Dictionary<Type,object> Components = new();
        public T GetComponent<T>() where T : class => Components.TryGetValue(typeof(T),out var value) ? (T)value : null;
        public T AddComponent<T>() where T : new() { var value = new T(); Components[typeof(T)] = value; return value; }
    }
    public class Transform { public Vector3 position; }
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude => x*x+y*y+z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude>0 ? this*(1/magnitude) : new();
        public static Vector3 up=>new(0,1,0);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static float Distance(Vector3 a,Vector3 b) => MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));
    }
    public static class Time { public static float time; }
    public static class Mathf { public static float Sqrt(float x)=>MathF.Sqrt(x); public static float Clamp01(float x) => Math.Clamp(x,0,1); public static int CeilToInt(float x)=>(int)MathF.Ceiling(x); public static float Abs(float x)=>MathF.Abs(x); }
    public static class Random { public static float value => 0; public static float Range(float a,float b) => a; }
}
namespace EFT
{
    public enum EPlayerSide { Usec,Savage }
    public enum EInteractionType { Close }
    public class InteractionResult(EInteractionType type) { public EInteractionType Type=type; }
    public enum WildSpawnType { Pmc,Scav,assault=Scav }
    public class MedecineState { public bool Using; }
    public interface IMedsController { }
    public sealed class TreatmentHands : IMedsController { }
    public class BotOwner
    {
        public LookSensor LookSensor;
        public readonly MedecineState Medecine = new();
        public bool IsDead;
        public Orbit.Entities.Player GetPlayer;
        public GameObject gameObject=>GetPlayer.gameObject;
        public Profile Profile = new(); public Memory Memory = new(); public Steering Steering = new();
        public Mover Mover = new(); public Opener LootOpener = new();
        public void SetPose(float p) { }
    }
    public class Profile { public Info Info = new(); public EPlayerSide Side; public string Nickname="bot"; public bool WillBeAPlayerScav() => false; }
    public class Info { public Settings Settings = new(); }
    public class Settings { public WildSpawnType Role; }
    public class Memory { public bool HaveEnemy,IsUnderFire; }
    public class LookSensor { public Vector3 HeadPoint; }
    public class Steering { public void LookToPoint(Vector3 p) { } }
    public class Mover {
        public Orbit.Entities.Player Player;
        public int ProneAttempts;
        public void Sprint(bool x) { }
        public void DoProne(bool prone) { ProneAttempts++; Player.MovementContext.IsInPronePose = prone && !Player.MovementContext.Refuse; }
    }
    public class Opener { public void Interact(Interactive.LootableContainer c,EInteractionType t) { } }
}
namespace EFT.Interactive
{
    public class InteractableObject : MonoBehaviour { public Transform TrackableTransform => transform; }
    public class Corpse : InteractableObject { }
    public class Door : InteractableObject { public string Id; public Collider Collider; public EDoorState DoorState; }
    public class LootItem : InteractableObject { public TestItem Item = new(); }
    public class TestItem { public float Price=10,PerSlot=10; public bool Fits=true; }
    public class LootableContainer : InteractableObject { public GameObject gameObject = new(); public bool Padlocked; public string Id,KeyId; public EDoorState DoorState; public void Close()=>DoorState=EDoorState.Shut; }
    public enum EDoorState { Shut,Locked,Open }
}
namespace Orbit.Navigation { public struct CoverPoint { } }
namespace Orbit.Helpers
{
    internal static class InventoryEvents { internal static bool Any(Inventory inv) => inv.HasEvents; }
    public static class FikaDetection { public static bool FikaLoaded; }
    public static class Extensions
    {
        public static void SwapRemoveAt<T>(this List<T> list,int i) { list[i]=list[^1];list.RemoveAt(list.Count-1); }
        public static bool IsPMC(this EFT.WildSpawnType role) => role == EFT.WildSpawnType.Pmc;
        public static bool IsBotEnabled(this Orbit.Sain.ExtractFaction factions,EFT.WildSpawnType role) => factions != 0;
    }
}
namespace Orbit.Sain
{
    [Flags] public enum ExtractFaction { None=0,Pmc=1,PlayerScav=2 }
    public static class SainPersonality { public static string GetBrainName(EFT.BotOwner b)=>"Chad"; public static int MapBrainToArchetype(string s)=>1; }
    public class PersonalityProfile
    {
        public float LootCoverage = .7f;
        public float MiniLootValueThreshold=100,ScavengeSweepRadius=10,SplinterSearchRadius=10;
        public static float GetMiniLootThresholdFor(int a)=>100;
        public static float RollExtractThresholdFor(int a)=>1000;
    }
    public static class PersonalityFallback { public static float LootCoverage=1,ScavengeSweepRadius=10; }
}
namespace Orbit
{
    public static class Log
    {
        public static List<string> Messages=new(); public static bool DebugEnabled => true;
        public static void Info(string s)=>Messages.Add(s);
        public static void Debug(string s)=>Messages.Add(s);
        public static void Warning(string s)=>Messages.Add(s);
    }
    public static class ServerConfig
    {
        public static GhostConfig GhostMode=new(); public static LootSettings Loot=new();
        public static PersonalitySettings Personalities=new(); public static ScavSettings PlayerScav=new();
        public class GhostConfig { public bool GhostLooting=true; }
        public class LootSettings { public Sain.ExtractFaction ExtractAllowedFor=Sain.ExtractFaction.Pmc; public int SoloLootExtractChancePct; }
        public class PersonalitySettings { public bool Enabled=true; }
        public class ScavSettings { public float ExtractAtLootValue=1000; }
    }
}
namespace Orbit.Looting
{
    internal static class LootActorGuard
    {
        internal static bool IsCurrent(EFT.BotOwner bot, Orbit.Entities.Player player)
            => bot != null && ReferenceEquals(bot.GetPlayer, player);
    }
    public enum LootKind { None,Item,Container,Corpse }
    public static class LootConfig { public static float LootTimeout=180,ExtractAtLootValuePmc=1000; }
    public class OrbitLootHandler : ILootHandler
    {
        internal bool TransferPending, NeedsAwakeInventory, HoldAwakeForInventory;
        internal bool LastSessionNoPlacement;
        internal bool ReviewedCorpse;
        internal readonly HashSet<int> Eligible = new();
        internal bool HasCorpseRemainderFor(Orbit.Entities.Agent member) => Eligible.Contains(member.Id);
        internal float CorpseLootReachSqr;
        internal static OrbitLootHandler On(GameObject obj) => obj?.GetComponent<OrbitLootHandler>();
        internal static OrbitLootHandler ForBot(EFT.BotOwner bot)
            => bot.GetPlayer.gameObject.GetComponent<OrbitLootHandler>() ?? bot.GetPlayer.gameObject.AddComponent<OrbitLootHandler>();
        public const float DefaultMinPickupPrice=100;
        public LootStats Stats { get; }=new(); public bool LootTaskRunning { get; set; }
        public EFT.Interactive.InteractableObject CurrentTarget { get; set; }
        public LootKind CurrentTargetKind { get; set; }
        public Vector3 ApproachPosition { get; set; } public Vector3 TargetWorldPosition { get; set; }
        public bool ForceEnabled { get; set; } public bool DormantMode { get; set; }
        public bool LastSessionCancelled { get; set; }
        public bool LastSessionWallBlocked;
        internal bool LastSessionCorpseOutOfReach;
        public bool LastSessionFailed { get; set; }
        public bool LastSessionRetryable { get; set; }
        public int Starts,Stops;
        internal Func<bool> SafeAccess;
        internal void StartLooting(Func<bool> safeAccess) { SafeAccess=safeAccess; StartLooting(); }
        public void Init(EFT.BotOwner b) { }
        public void StartLooting() { Starts++;LootTaskRunning=true;LastSessionCancelled=false;LastSessionFailed=false;LastSessionRetryable=false;LastSessionCorpseOutOfReach=false;Stats.LastItemsTaken=false; }
        public void StopLooting() { Stops++;LootTaskRunning=false;LastSessionCancelled=true; }
        public void Cancel()=>StopLooting();
        internal bool HasSpaceForLooseLoot(EFT.Interactive.LootItem item)=>item.Item.Fits;
    }
}
namespace Orbit.Entities
{
    public class Entity { public int Id; public float[] TaskScores=new float[4]; }
    public class CareState { public bool OwnsTreatment; }
    public class Agent : Entity
    {
        public readonly CareState PatrolCare = new();
        public Agent() { Bot.GetPlayer = Bot.Mover.Player = Player; }
        internal Orbit.Looting.OrbitLootHandler LootHandler
        {
            get => Player.gameObject.GetComponent<Orbit.Looting.OrbitLootHandler>();
            set => Player.gameObject.Components[typeof(Orbit.Looting.OrbitLootHandler)] = value;
        }
        public Objective Objective=new(); public Squad Squad; public Player Player=new(); public EFT.BotOwner Bot=new(); public Guard Guard=new();
        public Movement Movement=new();
        public bool IsDormant,SoloExtractRequested,SoloLootThresholdRolled,SoloExtractIsEmergency,IsActive=true;
        internal Orbit.Tasks.LootExtractSweep LootExtractSweep;
        internal Queue<Orbit.Systems.UnlockedRoomSearch> UnlockedRooms;
        public float OwnExtractLootThreshold,OwnMiniLootValueThreshold; public string SoloExtractReason;
        public readonly Orbit.Navigation.MemberWaypointRejections AccessRejectedPoiIds = new(); public HashSet<int> ValueSkippedPoiIds=new(); public Vector3 Position;
        public override string ToString()=>$"Agent(Id: {Id}, BsgId: {Id}, Name: bot{Id})";
    }
    public class Guard { public CoverPoint? CoverPoint; }
    public enum MovementStatus { Stopped, Moving }
    public class Movement { public MovementStatus Status; public bool HasPath; public float Pose=1f; public bool Prone; public int PathRevision; }
    public class MovementContext { public bool CanProne=true, IsInPronePose, Refuse; }
    public class Player { public GameObject gameObject=new(); public string ProfileId="test";
        public Inventory InventoryController = new();
        public object HandsController;
        public MovementContext MovementContext=new();
        public void ExecuteInteraction(EFT.Interactive.LootableContainer c,EFT.InteractionResult r)=>c.Close(); }
    public class Inventory
    {
        public bool Blocked, HasEvents;
        public bool IsInventoryBlocked() => Blocked;
    }
    public class Squad : Entity
    {
        public MarkedRushPort Rush; public CampPort Camp=new(); public List<MainObjective> MainObjectives=new();
        public EscortPort CorpseEscort=new();
        public List<Agent> Members=new(); public SquadObjective Objective=new(); public HashSet<int> CompletedPoiIds=new();
        public bool ExtractRequested,SainResolutionPending; public string ExtractRequestedReason,PendingDeadMemberRecoveryProfileId;
        public float PendingDeadMemberRecoveryValue; public int Archetype;
        internal Orbit.Tasks.LootExtractSweep LootExtractSweep;
        public float GhostFightUntil=-1; public int CombatCallerMemberIdx=-1;
        public Sain.PersonalityProfile Personality=new(); public Waypoint PreInterruptObjectiveLocation;
        public override string ToString()=>$"Squad(id: {Id})";
    }
    public class AgentCollection { public List<Agent> Values=new(); }
    public class AgentData { public AgentCollection Entities=new(); }
}
namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        public static Squad FullSweep;
        public static object EngagedLootSweep(Squad squad) => squad != null && FullSweep == squad ? squad : null;
        public bool CoveredByMainRoll(Squad squad,Waypoint point) => ReservedForFullLootSweep(squad,point);
        public bool ReservedForFullLootSweep(Squad squad,Waypoint point) => EngagedLootSweep(squad) != null;
        private Dictionary<int,int> _waypointCells=new();
        private int _nextId=1000000;
        private int NewRuntimeWaypointId()=>++_nextId;
        private void RegisterAmbushAirdrop(EFT.Interactive.LootableContainer crate) {}
        public Waypoint LandedPoint(EFT.Interactive.LootableContainer crate){RegisterLandedAirdrop(crate);return AirdropPoint(crate);}
        public Waypoint Sweep;
        public Func<Squad,Waypoint,bool> PrepareMember;
        public bool TryPrepareMemberWaypoint(Squad squad,Waypoint point)=>PrepareMember?.Invoke(squad,point) ?? true;
        public bool AccessPending;public Waypoint PendingPick,PendingParent;
        public bool TryResumeMemberWaypoint(Agent member,out Waypoint pick,out Waypoint parent){pick=PendingPick;parent=PendingParent;return pick!=null;}
        public bool TryPrepareMemberWaypoint(Agent member,Waypoint pick,Waypoint parent,out bool pending){pending=AccessPending;if(pending){PendingPick=pick;PendingParent=parent;return false;}PendingPick=null;return TryPrepareMemberWaypoint(member.Squad,pick);}
        public void Track(Waypoint w) { _waypointCells[w.Id]=0;_cells[1,1].Waypoints.Add(w); }
        public bool Tracked(Waypoint w)=>_waypointCells.ContainsKey(w.Id);
        public bool Claimed(Waypoint w)=>_claims.ContainsKey(w.Id);
        public bool RemoveWaypoint(int id) { _claims.Remove(id);return _waypointCells.Remove(id); }
        public Waypoint FindNearbySweepTarget(Vector3 p,Agent a,float r)
        { var next=Sweep;Sweep=null;return next; }
    }
}

namespace Orbit.Entities {
    public class EscortPort {
        public Agent Owner;public Waypoint Target;public bool Active=>Owner!=null;
        public bool Owns(Agent a)=>a==Owner;
        public void ContinueSweep(Agent a,Waypoint next){if(Owns(a))Target=next;}
    }
}

namespace Orbit.Helpers
{
    internal static class PadlockBridge
    {
        internal static bool IsPadlocked(EFT.Interactive.LootableContainer container) => container.Padlocked;
    }
    internal static class BotTypeUtils
    {
        internal static bool IsBotScav(EFT.Profile profile) =>
            profile?.Info.Settings.Role == EFT.WildSpawnType.Scav && !profile.WillBeAPlayerScav();
    }
}

namespace Orbit.Looting
{
    internal static class LootLook
    {
        internal static void Face(EFT.BotOwner bot, Vector3 target) => bot.Steering.LookToPoint(target);
    }
}
