namespace UnityEngine
{
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>this/magnitude;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
        public static Vector3 operator /(Vector3 a,float f)=>new(a.x/f,a.y/f,a.z/f);
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    }
    public static class Time { public static float time; public static int frameCount; }
    public static class Mathf { public static float Max(float a,float b)=>MathF.Max(a,b); }
    public struct RaycastHit { }
    public struct LayerMask { }
    public class GameObject { public bool activeInHierarchy=true; }
    public static class Physics
    {
        public static int Calls,BlockRay;
        public static bool Raycast(Vector3 o,Vector3 d,float dist,int mask) { Calls++; return BlockRay>0 && (Calls-1)%3+1==BlockRay; }
    }
}
namespace EFT
{
    public enum EBotState { Active,PreActive,NonActive }
    public enum WildSpawnType { pmcBEAR,assault,shooterBTR }
    public interface IPlayer { string ProfileId { get; } }
    public class Health { public bool IsAlive=true; }
    public class Profile { public string Nickname="test"; public Info Info=new(); }
    public class Info { public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role; }
    public class AIData { public bool IsAI=true; public BotOwner BotOwner; }
    public class Player(string id):IPlayer
    {
        public string ProfileId{get;}=id;
        public UnityEngine.Vector3 Position;
        public Health HealthController=new(); public Profile Profile=new(); public AIData AIData=new();
    }
    public class BotOwner
    {
        public string ProfileId=>GetPlayer.ProfileId; public Player GetPlayer;
        public bool IsDead; public EBotState BotState=EBotState.Active;
        public UnityEngine.GameObject gameObject=new(); public Group BotsGroup;
        public Memory Memory=new(); public Controller EnemiesController=new(); public float Reach=240;
        public LookSensor LookSensor=new(); public ShootData ShootData=new();
    }
    public class Controller { public Dictionary<IPlayer,EnemyInfo> EnemyInfos=new(); }
    public class Memory
    {
        public EnemyInfo GoalEnemy; public int LastSeenCalls,PeaceCalls;
        public void SetLastTimeSeeEnemy()=>LastSeenCalls++;
        public void CheckIsPeace()=>PeaceCalls++;
    }
    public class Group
    {
#if SPT5
        public void ReportAboutEnemy(IPlayer player,EEnemyPartVisibleType type,BotOwner observer)
            =>AddEnemy(player,EBotEnemyCause.checkAddTODO);
#endif
        public readonly List<BotOwner> Members=new();
        public bool Hostile=true,RefuseAdd; public int RollCalls,Adds;
        public readonly HashSet<IPlayer> Enemies=new();
        public bool IsEnemy(IPlayer p)=>Enemies.Contains(p);
        public bool IsPlayerEnemy(IPlayer p) { RollCalls++;return Hostile; }
        public void AddEnemy(IPlayer p,global::EBotEnemyCause cause)
        {
            Adds++; if(RefuseAdd)return; Enemies.Add(p);
            foreach(var b in Members) b.EnemiesController.EnemyInfos.TryAdd(p,new(){Person=p,Owner=b});
        }
    }
    public class Bridge { public IPlayer iPlayer; }
    public class GameWorld
    {
        public List<Player> AllAlivePlayersList=new();
        public SAIN.Components.BotManagerComponent Manager=new();
        public Bridge GetAlivePlayerBridgeByProfileID(string id)
        { var p=AllAlivePlayersList.Find(p=>p.ProfileId==id);return p==null?null:new(){iPlayer=p}; }
        public object GetComponent(Type type)=>Manager;
    }
}
public enum EBotEnemyCause { checkAddTODO }
public static class LayersMaskController { public static int HighPolyWithTerrainMask=1; }
public class EnemyInfo
{
    public EFT.BotOwner Owner;
    public float PersonalLastShootTime=-1;
#if SPT5
    // Let the shared tracking checks read the 5.0 per-part allowance through the same fixture API.
    public float GetAdditionalSensorDistance(EFT.BotOwner owner)
    {
        float distance=0;
        Orbit.Patches.SniperContactRangePatch.Prefix(owner,new EnemyPart{EnemyPlayer=Person},ref distance);
        return distance;
    }
#else
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public float GetAdditionalSensorDistance(EFT.BotOwner owner)=>0f;
#endif
    public EFT.IPlayer Person; public bool IsVisible,CanShoot,HaveSeenPersonal;
    public float PersonalLastSeenTime; public UnityEngine.Vector3 PersonalLastPos;
    public void SetVisible(bool value) { IsVisible=value;if(value)HaveSeenPersonal=true; }
}
#if SPT5
public enum EEnemyPartVisibleType { Sence }
namespace Orbit.Patches
{
    // Method lookup only. The prefix is exercised directly in this harness.
    internal class EnemyPartVision { public void CalculatePartVisibility() { } }
}
namespace Orbit.Systems
{
    // The shared port double returns dynamic, which cannot infer TryGetValue's out type.
    internal static class Il2Cpp
    {
        public static EFT.Bridge AliveBridge(EFT.GameWorld world,string id)=>Helpers.Il2Cpp.AliveBridge(world,id);
        public static bool? GroupHostile(EFT.Group group,EFT.IPlayer player)=>Helpers.Il2Cpp.GroupHostile(group,player);
    }
}
#endif
namespace Orbit.Entities
{
    public class Agent
    {
        public EFT.BotOwner Bot; public EFT.Player Player=>Bot.GetPlayer; public Squad Squad;
        public bool IsDormant=true, Scoped=true; public UnityEngine.Vector3 Position=>Player.Position;
        public override string ToString()=>Player.ProfileId;
    }
    public class Squad
    {
        public List<Agent> Members=new(); public Orbit.Systems.RushPlan Rush=new(); public float GhostFightUntil;
    }
}
namespace Orbit.Systems
{
    public class RushPlan { public SniperPlan Sniper=new(); }
    public class SniperPlan { internal Orbit.Entities.Agent ContactObserver; }
    internal static class SniperEquipment { internal static bool Eligible(Orbit.Entities.Agent a,float minimumZoom)=>a.Scoped; }
    public partial class DormancySystem
    {
        internal EFT.GameWorld _gameWorld=new();
        private const float SkirmishReachCap=400;
        private float _darkness;
        private readonly Dictionary<string,bool> _hostilityCache=new();
        internal static HashSet<string> DormantProfileIds=new();
        internal static bool IsDormantProfile(string id)=>DormantProfileIds.Contains(id);
        internal bool QueueFull; internal int Wakes; internal GhostWakeReason LastWake;
        private bool IsSquadDormant(Orbit.Entities.Squad s)=>s.Members.All(a=>a.IsDormant);
        private bool IsWaking(object key)=>Wakes>0;
        private bool IsMemberBot(Orbit.Entities.Squad s,EFT.BotOwner b)=>s.Members.Any(a=>a.Bot==b);
        private bool IsActivatedNeighbour(EFT.Player p)=>p.AIData.BotOwner is {BotState:EFT.EBotState.Active,IsDead:false} b&&b.gameObject.activeInHierarchy;
        private float CurrentDarkness()=>0;
        private (float Reach,float Acquisition) MemberVisibility(EFT.BotOwner a,EFT.BotOwner b)=>(a.Reach,1);
        private void WakeSquad(Orbit.Entities.Squad s,GhostWakeReason reason) { LastWake=reason;if(!QueueFull)Wakes++; }
        internal void Pump(List<Orbit.Entities.Squad> squads)=>PumpSniperContacts(squads);
        internal void QueuePair(Orbit.Entities.Agent a,EFT.Player p)=>QueueSniperPair(a,p);
        internal void Clear()=>ClearSniperContacts();
    }
}
namespace Orbit.Helpers
{
    public static class ServerConfig { public static RushSettings Rush=new(); }
    public class RushSettings { public bool Enabled=true; public float SniperMinZoom=4f; }
    public enum TransitionPhase { GhostContacts }
    public static class TransitionPerformance { public static IDisposable Measure(TransitionPhase p)=>null; }
}
namespace Orbit
{
    public static class Log
    {
        public static bool DebugEnabled=true;
        public static readonly List<string> Messages=new();
        public static void Info(string s)=>Messages.Add(s);
        public static void Debug(string s)=>Messages.Add(s);
        public static void Warning(string s)=>Messages.Add(s);
    }
}
namespace SAIN.Components
{
    public class BotManagerComponent { public Dictionary<string,BotComponent> Bots {get;}=new(); }
    public class BotComponent { public EnemyController EnemyController {get;}=new(); }
    public class EnemyController
    {
        public Enemy GoalEnemy {get;private set;}
        public Enemy CheckAddEnemy(EFT.IPlayer p)=>new(){Target=p};
    }
    public class Enemy
    {
        public EFT.IPlayer Target; public UnityEngine.Vector3 LastKnown; public int SeenCalls;
        public string EnemyProfileId=>Target.ProfileId;
        public bool IsVisible,CanShoot,EnemyKnown=true;
        public Vision Vision {get;}=new();
        public AimTarget AimTarget {get;}=new(); public EnemyInfo EnemyInfo {get;}=new();
        public void UpdateLastSeenPosition(UnityEngine.Vector3 p,float t) { LastKnown=p;SeenCalls++; }
    }
    public class Vision { public bool InLineOfSight {get;set;} }
    public class AimTarget { public UnityEngine.Vector3? GetPointToShoot()=>new UnityEngine.Vector3(200,32,0); }
}
public static class SimulatedSainRange
{
    public static float Value;
    public static void Postfix(ref float __result)=>__result+=Value;
}
public class ShootData {public bool Shooting;}
public class LookSensor
{
    public float VisibleDist=60;
    public UnityEngine.Vector3 HeadPoint;
    public bool Facing=true;
    public bool IsPointInVisibleSector(UnityEngine.Vector3 p)=>Facing;
}
public class EnemyPart
{
    public UnityEngine.Vector3 Position;
    public EFT.IPlayer EnemyPlayer;
    public UnityEngine.Vector3 GetPartRaycastTarget(bool has,UnityEngine.Vector3 head)=>Position;
}
namespace SPT.Reflection.Patching
{
    public abstract class ModulePatch {protected abstract System.Reflection.MethodBase GetTargetMethod();}
    public class PatchPostfix:Attribute {}
}
