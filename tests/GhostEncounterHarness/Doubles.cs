using UnityEngine;
using EFT;
using Orbit.Entities;
namespace UnityEngine
{
    public static class Time { public static float time=1000,realtimeSinceStartup=1000; public static int frameCount; }
    public struct Vector3(float x,float y,float z) { public float x=x,y=y,z=z; public float magnitude=>MathF.Sqrt(sqrMagnitude); public Vector3 normalized=>this/magnitude; public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z; public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z); public static Vector3 operator /(Vector3 a,float b)=>new(a.x/b,a.y/b,a.z/b); public float sqrMagnitude=>x*x+y*y+z*z; public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude); public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z); }
    public static class Physics { public static bool Occluded; public static bool Raycast(Vector3 a,Vector3 b,float d,int mask)=>Occluded; }
    public static class Mathf { public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b); public static float Min(float a,float b)=>Math.Min(a,b); public static int Min(int a,int b)=>Math.Min(a,b); public static float Sqrt(float v)=>MathF.Sqrt(v); }
}
namespace EFT
{
    public enum WildSpawnType { assault, assaultGroup, shooterBTR, marksman, pmcBEAR, pmcUSEC, bossKnight, followerBigPipe, followerBirdEye, sectantPriest, sectantWarrior, cursedAssault, pmcBot, exUsec, arenaFighter, arenaFighterEvent, crazyAssaultEvent, bossBully, bossGluhar, bossKilla, bossKojaniy, bossSanitar, bossTagilla, bossTest, bossZryachiy, bossBoar, bossKolontay, bossPartisan,
        followerBully, bossBoarSniper, tagillaHelperAgro, bossTagillaAgro, bossKillaAgro, infectedTagilla, peacefullZryachiyEvent, ravangeZryachiyEvent,
        sectactPriestEvent, sectantPredvestnik, sectantPrizrak, sectantOni,
        blackDivision, pmcBotBlackDiv, pmcBotBlackDivSeason, bossBullyBlackDiv, followerBullyBlackDiv, vsRF, vsRFFight, vsRFSniper,
        untarSoldier = 1000, ruafSoldier, remnantSoldier, blackDivSoldier, ISBSpecialForces, CombineSoldier, bossRook, followerTombstone, customFaction }
    public class SpawnData { public SpawnParameters SpawnParams; }
    public class SpawnParameters { public string Id_spawn; }
    public enum EBotState { Active, NonActive, PreActive }
    public enum EPlayerState { Idle, Pickup }
    public class State { public EPlayerState Name; }
    public class Profile { public string Id="agent"; public string Nickname="test"; public Info Info=new(); }
    public class Info { public Settings Settings=new(); public string Nickname="test",MainProfileNickname; }
    public class Settings { public WildSpawnType Role=WildSpawnType.pmcBEAR; }
    public enum EBodyPart { Common }
    public struct BodyHealth { public float Current,Maximum; }
    public class Health { public bool IsAlive=true; public float Hp=440; public BodyHealth GetBodyPartHealth(EBodyPart p,bool rounded)=>new(){Current=Hp,Maximum=440}; }
    public class AI { public bool IsAI=true; public BotOwner BotOwner; }
    public class Inventory { public bool IsChangingWeapon; }
    public class Hands { public bool Busy; public bool IsInInteraction()=>Busy; }
    public class Context { public bool IsAnimatorInteractionOn; public float HandProgress; public float GetHandProgress()=>HandProgress; }
    public class Player { public Vector3 LookDirection=new(0,0,1); public class FirearmController:Hands { public bool IsAiming; } public string ProfileId=Guid.NewGuid().ToString(); public Vector3 Position; public AI AIData=new(); public Health HealthController=new(); public Profile Profile=new(); public Inventory InventoryController=new(); public Hands HandsController=new(); public Context MovementContext=new(); public State CurrentState=new(); }
    public class Enemy : EnemyInfo { }
    public class Brain { public Brain BaseBrain => this; public Brain CurLayerInfo => this; public string Name() => "test"; }
    public class BotMemory { public BotOwner _owner; public EnemyInfo GoalEnemy { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get; [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] set; } public bool IsUnderFire; }
    public class Medicine { public bool Using; }
    public class Grenades { public bool ThrowindNow; }
    public class Weapons { public Grenades Grenades=new(); }
    public class Group { public List<BotOwner> Members=new(); public int MembersCount=>Members.Count; public BotOwner Member(int i)=>Members[i]; }
    public class GameObject { public bool activeSelf=true, parentActive=true; public bool activeInHierarchy=>activeSelf && parentActive; public void SetActive(bool value)=>activeSelf=value; }
    public class Patrol { public void Pause() { } public void Unpause() { } }
    public class BotOwner
    {
        public SpawnData SpawnProfileData;
        public Brain Brain = new();
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void Activate() => BotState=EBotState.Active;
        public BotMemory Memory=new(); public Medicine Medecine=new(); public EBotState BotState { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get; [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] set; } = EBotState.Active;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void PreActivate() { BotState=EBotState.PreActive; }
        public bool IsDead, SleepBlocked, Excluded, InCombatLayer; public bool Eligible=true,Scoped,RetainsEnemy; public Player GetPlayer=new(); public Profile Profile=>GetPlayer.Profile;
        public string ProfileId=>GetPlayer.ProfileId; public GameObject gameObject=new(); public Vector3 Position=>GetPlayer.Position;
        public Group BotsGroup; public Weapons WeaponManager=new(); public List<object> DecisionQueue=new(); public Patrol PatrollingData=new(); public int Activations;
        public void PostActivate(){BotState=EBotState.Active;Activations++;}
    }
    public class GameWorld { public List<Player> AllAlivePlayersList=new(); }
}
namespace Orbit.Entities
{
    public class Movement { public float DoorInteractHoldUntil; }
    public sealed class PatrolCareDouble
    {
        public float FollowUpUntil = float.NegativeInfinity;
        public bool AwaitingCare(float now) => now < FollowUpUntil;
    }
    public class Agent { public PatrolCareDouble PatrolCare = new(); public Squad Squad; public BotOwner Bot=new(); public Player Player=>Bot.GetPlayer; public Vector3 Position=>Player.Position; public bool LootHandsPending; public bool IsDormant, SoloExtractRequested, SoloExtractIsEmergency, NearExfil, BusyInventory, GhostHandsResync; public float LastHpDropTime=-9999,DormantHpBaseline=440; public Movement Movement=new(); public Orbit.Looting.OrbitLootHandler LootHandler; }
    public class Squad { public List<Agent> Members=new(); public float GhostFightUntil=-9999,DormancySleepAllowedAt=-9999, DormancySleptAt=-9999; public bool ExtractRequested; }
}
namespace Orbit.Looting
{
    public partial class OrbitLootHandler
    {
        internal BotOwner _bot=new(); internal readonly HashSet<string> _swappedWeaponIds=new();
        public bool LootTaskRunning,DormantMode; public int Releases; public object CurrentTarget;
        private void UnfreezeBotAfterLootSession(){Releases++;}
        internal LootBodyGate.Lease Begin(bool animated)=>_bodyGate.Enter(animated);
    }
    public static class Log { public static void Info(string s) { } }
}
namespace Orbit.Systems
{
    // Admission settling itself is exercised against production in GhostInventoryHarness.
    public static class GhostSleepReadiness { public static bool Ready(BotOwner b)=>!b.Medecine.Using&&!GhostBodyTransition.Busy(b.GetPlayer); }
    public static class NativeAwakeGrenadeDiagnostics { public static void Forget(BotOwner b) {} public static int Observes; public static void ObserveAgent(BotOwner b,bool ghost){Observes++;} }
    public static class Log { public static void Warning(string s)=>Messages.Add(s); public static List<string> Messages=new(); public static void Info(string s)=>Messages.Add(s); public static void Error(string s)=>throw new Exception(s); }
    public static class DangerZones { public static bool IsInside(Vector3 p)=>false; }
    public static class NativePatrolDiagnostics { public static void Observe(BotOwner b,bool d,bool f) { } public static void Forget(BotOwner b) { } }
    public static class NativeGhostDiagnostics { public static string LastRefusal; public static void Forget(BotOwner b) { } public static bool Refuse(BotOwner b,string reason,float distance=-1,int groupSize=1){LastRefusal=reason;return false;} }
    public class NativeGhostSystem
    {
        public Dictionary<BotOwner,string> Reasons=new(); public HashSet<BotOwner> Sleepers=new();
        public bool CanSleep(BotOwner b,float distance,int count)=>b.Eligible && !b.Medecine.Using && !GhostBodyTransition.Busy(b.GetPlayer);
        public static bool CanRetainEnemy(BotOwner b)=>b.RetainsEnemy;
        public string WakeReason(BotOwner b)=>Reasons.GetValueOrDefault(b);
        public HashSet<BotOwner> Fighting=new(); public bool InFight(BotOwner b)=>Fighting.Contains(b);
        public Dictionary<BotOwner,int> Adds=new();
        public void Add(BotOwner b){Sleepers.Add(b);Adds[b]=Adds.GetValueOrDefault(b)+1;}
        public bool Remove(BotOwner b)=>Sleepers.Remove(b);
        public static void ResyncAfterWake(BotOwner b) { }
    }
    public class Roster { public Dictionary<BotOwner,Agent> Agents=new(); public Agent GetAgent(BotOwner bot)=>Agents.GetValueOrDefault(bot); }
    public partial class DormancySystem
    {
        private int _farBlockedCombatLayer;
        private void CancelGhostShooter(string id) { }
        internal static long VisionBlocks;
        internal static bool IsDormantProfile(string id)=>Comfort.Common.Singleton<Orbit.Core.OrbitManager>.Instance?.DormancySystem.DormantProfileIds.Contains(id)==true;
        internal bool _enabled=true,_spectatorSuspended;
        internal enum GhostFightsMode { Simulated,Real,Off }
        internal GhostFightsMode _fightsMode;
        private void UpdateScopeState() { }
        internal GameWorld _gameWorld=new(); internal Dictionary<object,List<BotOwner>> _vanillaGroups=new();
        internal readonly List<BotOwner> _nativeObservers=new();
        internal Dictionary<object,float> _vanillaGroupSleptAt=new(),_vanillaSleepAllowedAt=new();
        internal Dictionary<BotOwner,float> _vanillaHpBaseline=new(),_vanillaLastHp=new(),_vanillaHpDropAt=new();
        private Stack<List<BotOwner>> _vanillaGroupPool=new();
        private int _wakeByAwakeBot,_wakeByExtract,_wakeByTargeted,_wakeByDamage,_wakeByHuman,_wakeByScope,_windowWakes,_windowSleeps;
        private const float SleepGraceSeconds=15,HpStableSeconds=15;
        internal HashSet<BotOwner> _vanillaDormant=new(); internal HashSet<string> DormantProfileIds=new(); internal Dictionary<string,Player> _targetedBy=new();
        internal List<Vector3> _humanPositions=new();
        internal Orbit.Server.Config.GhostModeConfig _cfg=new(){GhostLooting=true,NativeGhostMovement=true};
        internal bool GhostMovementEnabled=true;
        internal NativeGhostSystem _nativeGhosts=new(); internal Roster _botRoster=new();
        internal int _minAwakeBots,_blockedFloor,_blockedProximity,_lastAwakeStandard;
        private int _farBlockedLoot,_farBlockedDoor,_farBlockedCombat,_farBlockedState,_farBlockedCooldown,_farBlockedExtract,_farBlockedHealing,_farBlockedHands,_farBlockedBleeding;
        private float _scavSleepDistanceSqr=220*220,_sleepDistanceSqr=250*250,_wakeDistanceSqr=200*200,_hostileWakeDistanceSqr=75*75;
        internal List<string> Events=new(); private List<Agent> _dormantAgents=new(); private List<Squad> _sleepCandidates=new(),_wakeQueue=new(); private List<GhostWakeReason> _wakeReasons=new();
        internal void Run(List<Agent> agents,List<Squad> squads,bool wakePreferred=false){if(wakePreferred)UpdateWakePreferred(agents,squads);else UpdateSleepPreferred(agents,squads);}
        private bool IsDefaultDormantSquad(Squad s)=>s.Members.All(a=>IsDefaultDormant(a.Bot));
        private float MinSqrDistanceToHumans(Vector3 p)=>p.sqrMagnitude;
        private bool InScopedView(Vector3 p,out float distance){distance=0;return _gameWorld.AllAlivePlayersList.Any(x=>x.Position.x==p.x && x.AIData.BotOwner?.Scoped==true);}
        private bool NearOwnExfil(Agent a)=>a.NearExfil;
        private string ExtractProximityWake(Squad s)=>s.Members.Any(a=>a.NearExfil)?"extract":null;
        private bool InventoryOperationInFlight(Agent a)=>a.BusyInventory;
        private void TryGhostPatchUp(Agent a) { }
        private void TryGhostPatchUpVanilla(BotOwner b) { }
        private void UpdateHpTracking(Squad s) { }
        private float TotalHp(Agent a)=>a.Player.HealthController.Hp;
        private float VanillaHp(BotOwner b)=>b.GetPlayer.HealthController.Hp;
        private void ThrottleBrain(BotOwner b) { }
        private void UnthrottleBrain(BotOwner b) { }
        internal readonly List<(Player player, GhostWakeReason reason)> WakeEvents = new();
        private void RecordWakeEvent(Player player, GhostWakeReason reason) => WakeEvents.Add((player, reason));
        internal readonly HashSet<BotOwner> UnsafeGround = new();
        private void WakeAgentWithReason(Agent a, GhostWakeReason reason) { if(UnsafeGround.Contains(a.Bot)) return; if(a.IsDormant)RecordWakeEvent(a.Player,reason); WakeAgent(a); }
        private static GhostWakeReason NeighbourWake(Player member, Player neighbour) => new(GhostWakeCause.BotProximity, "neighbour", neighbour, member.ProfileId, Vector3.Distance(member.Position, neighbour.Position));
        private void WakeAgent(Agent a){a.IsDormant=false;DormantProfileIds.Remove(a.Player.ProfileId);_dormantAgents.Remove(a);a.Bot.gameObject.SetActive(true);a.Bot.PostActivate();}
        internal Dictionary<Agent,int> SleepCalls=new();
        private void SleepAgent(Agent a){SleepCalls[a]=SleepCalls.GetValueOrDefault(a)+1;a.IsDormant=true;a.Bot.gameObject.SetActive(false);a.Bot.BotState=EBotState.NonActive;a.DormantHpBaseline=TotalHp(a);DormantProfileIds.Add(a.Player.ProfileId);FinishSpawnProtection(a.Bot);if(!_dormantAgents.Contains(a))_dormantAgents.Add(a);}
        internal void Add(Agent a){a.Player.AIData.BotOwner=a.Bot;_gameWorld.AllAlivePlayersList.Add(a.Player);_botRoster.Agents[a.Bot]=a;if(a.IsDormant){DormantProfileIds.Add(a.Player.ProfileId);_dormantAgents.Add(a);}}
        internal void AddNative(BotOwner b,bool dormant=false){b.GetPlayer.AIData.BotOwner=b;_gameWorld.AllAlivePlayersList.Add(b.GetPlayer);if(dormant){_vanillaDormant.Add(b);DormantProfileIds.Add(b.GetPlayer.ProfileId);_nativeGhosts.Add(b);_vanillaHpBaseline[b]=440;}}
        internal GhostWakeReason? Reason(Squad s)=>WakeReason(s);
        internal GhostWakeReason? NativeReason(BotOwner b)=>VanillaWakeReason(b,new(){b});
        internal void Wake(Squad s,GhostWakeReason reason)=>WakeSquad(s,reason);
        internal void WakeNative(BotOwner b,GhostWakeReason reason)=>WakeVanillaGroup(b,new(){b},reason);
        internal bool Eligible(Squad s)=>CanSleep(s);
        internal bool NativeEligible(BotOwner b)=>CanVanillaSleep(b,new(){b});
        internal int Pending=>_stagedWakes.Count;
        internal int Spare(List<Squad> squads) => SpareAwakeSlots(squads);
        internal void Pump()=>PumpStagedWakes();
        internal void ClearPending()=>ClearStagedWakes();
        internal void Human(Player p) { BeginWakeHumanScan(); TrackWakeHuman(p); }
        internal void Humans(params Player[] players) { BeginWakeHumanScan(); foreach(var p in players)TrackWakeHuman(p); }
        internal bool CanStage(Vector3 p)=>CanStageAt(p);
        internal GhostWakeReason? PreWake(Squad s)=>PreWakeReason(s);
        internal void WakeNativeGroup(object key,List<BotOwner> group,GhostWakeReason reason)=>WakeVanillaGroup(key,group,reason);
        internal void TrySleep(Squad s)=>SleepSquad(s);
        internal void TrySleepNative(object key,List<BotOwner> group)=>SleepVanillaGroup(key,group);
        internal void Collect()=>CollectVanillaGroups();
        internal void Scan()=>ScanWorld();
    }
}
public class EnemyInfo
{
    public EFT.BotOwner Owner; public EFT.Player Person; public bool HaveSeenPersonal,IsVisible,CanShoot; public int PersonalShoot; public float PersonalLastSeenTime;
    public int SightWrites, VisionEvaluations;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void SetVisible(bool value) { SightWrites++;IsVisible=value;if(value){HaveSeenPersonal=true;Owner.Memory.GoalEnemy=this;} }
    public void SetCanShoot(bool can)=>CanShoot=can;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void CheckLookEnemy() { VisionEvaluations++;SetCanShoot(true);SetVisible(true); }
}

public static class LayersMaskController { public const int HighPolyWithTerrainMask=1; }

namespace Orbit.Api
{
    internal static class OrbitBotControl
    {
        internal static bool IsBotSleepBlocked(EFT.BotOwner bot) => bot.SleepBlocked || bot.Excluded;
        internal static bool IsBotExcluded(EFT.BotOwner bot) => bot.Excluded;
    }
}
namespace Orbit.Brain
{
    internal static class OrbitBrainLayer
    {
        internal static bool LegacyUntarHunts;
        internal static bool InCombatLayer(EFT.BotOwner bot) => bot.InCombatLayer;
    }
}
namespace Orbit.Core { public sealed class BotRoster { public Orbit.Entities.Agent GetAgent(EFT.BotOwner bot) => null; } }
namespace Orbit.Patches { internal static class Log { public static void Warning(string text) => Orbit.Systems.Log.Warning(text); } }
namespace Orbit.Systems
{
    partial class DormancySystem
    {
        private List<UnityEngine.Vector3> TestViewers => null;
        private void AddFreecamViewer() { }
        private void UnpausePatrol(EFT.BotOwner bot) => bot.PatrollingData.Unpause();
    }
}
