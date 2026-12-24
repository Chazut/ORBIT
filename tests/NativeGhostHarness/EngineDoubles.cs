using System.Reflection;

namespace UnityEngine
{
    public static class Time { public static float time, deltaTime; public static int frameCount; }
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public static Vector3 up => new(0, 1, 0);
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this * (1f / magnitude) : default;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object obj) => obj is Vector3 v && this == v;
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public override string ToString() => $"({x:F2}, {y:F2}, {z:F2})";
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 MoveTowards(Vector3 a, Vector3 b, float delta) => Distance(a, b) <= delta ? b : a + (b - a).normalized * delta;
    }
    public static class Mathf
    { public static float Sign(float v)=>MathF.Sign(v);public static float Pow(float a,float b)=>MathF.Pow(a,b);
        public static int FloorToInt(float v) => (int)MathF.Floor(v);
        public static float DeltaAngle(float a, float b) => b - a;
        public const float PI = MathF.PI;
        public static float Abs(float n) => Math.Abs(n);
        public static float Cos(float n) => MathF.Cos(n);
        public static float Sin(float n) => MathF.Sin(n);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
    }
    public class Transform { public Vector3 position; }
    public class GameObject { public bool activeSelf = true; }
    public class Behaviour
    {
        public bool enabled = true;
        public GameObject gameObject = new();
        public bool isActiveAndEnabled { [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get => enabled && gameObject.activeSelf; }
    }
    public struct Ray(Vector3 origin, Vector3 direction) { public Vector3 origin = origin, direction = direction; }
    public struct Bounds
    {
        public bool ContainsPoint;
        public void Expand(float value) { }
        public bool Contains(Vector3 value) => ContainsPoint;
        public bool IntersectRay(Ray ray, out float distance) { distance = 0.8f; return true; }
    }
    public class Collider { public Bounds bounds; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static bool CapsuleBlocked, SweepBlocked;
        public static Func<Vector3, Vector3, bool> SweepTest;
        public static Func<Vector3, Vector3, bool> Occluded = (a, b) => true;
        public static bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask, QueryTriggerInteraction q) => CapsuleBlocked;
        public static bool SphereCast(Vector3 a, float radius, Vector3 dir, out int hit, float len, int mask, QueryTriggerInteraction q)
        { hit = 0; return SweepBlocked || SweepTest?.Invoke(a, a + dir * len) == true; }
        public static bool Linecast(Vector3 a, Vector3 b, int mask) => Occluded(a, b);
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathPartial, PathInvalid }
    public class NavMeshPath { public UnityEngine.Vector3[] corners = []; public NavMeshPathStatus status; }
    public struct NavMeshHit { public UnityEngine.Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool Passable = true;
        public static int Queries;
        public static Func<UnityEngine.Vector3, UnityEngine.Vector3, (NavMeshPathStatus, UnityEngine.Vector3[])> Planner;
        public static Func<UnityEngine.Vector3, UnityEngine.Vector3?> Sampler;
        public static Func<UnityEngine.Vector3, UnityEngine.Vector3, bool> Edge;
        public static bool CalculatePath(UnityEngine.Vector3 from, UnityEngine.Vector3 to, int mask, NavMeshPath path)
        {
            Queries++;
            var result = Planner?.Invoke(from, to) ?? (NavMeshPathStatus.PathComplete, new[] { from, to });
            path.status = result.Item1; path.corners = result.Item2;
            return result.Item1 != NavMeshPathStatus.PathInvalid;
        }
        public static bool SamplePosition(UnityEngine.Vector3 p, out NavMeshHit hit, float radius, int areas)
        { UnityEngine.Vector3? sample = Sampler == null ? p : Sampler(p); hit = new() { position = sample ?? p }; return Passable && sample.HasValue; }
        public static bool Raycast(UnityEngine.Vector3 a, UnityEngine.Vector3 b, out NavMeshHit hit, int areas)
        { hit = new(); return !Passable || Edge?.Invoke(a, b) == true; }
    }
}
public enum BotLogicDecision { simplePatrol, followerPatrol, alternativePatrol, holdPosition, shootFromPlace, goToPointTactical, goToCoverPointTactical, plantMine, goToCoverPoint, runToCover, lay, heal, crawl, teleportToCover, standBy, goToLootPointNode, warnPlayer, deadBody }
public enum BotStandByType { none, paused, goToSave, active }
public class CoreActionResultParams { }
public enum EZigZAgType { allSteps, percentOffset }
public class BotRun
{
    public static Action<EFT.BotOwner> BeforeWay;
    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static bool CalcPathToMoveZigZagAndGo(UnityEngine.Vector3 target, EFT.BotOwner bot, EZigZAgType type)
    {
        BeforeWay?.Invoke(bot);
        var path = new UnityEngine.AI.NavMeshPath();
        if (!UnityEngine.AI.NavMesh.CalculatePath(bot.Position, target, -1, path)
            || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) return false;
        bot.Mover.GoToByWay(path.corners, bot.Settings.FileSettings.Move.REACH_DIST);
        return true;
    }
}
public struct AICoreActionResult<T, U> { public T Action; public AICoreActionResult(T action, string reason) { Action=action; } }
public class AICoreStrategy<T> { }
public class AICoreAgent<T> { public AICoreStrategy<T> _strategy; }
public class BaseBrain : AICoreStrategy<BotLogicDecision> { public EFT.BotOwner _owner; public object CurLayerInfo; public string ShortName() => GetType().Name; }
public class PartisanPlantingTargetLayer { }
public class PartisanFightLayer { }
public class AIPeriodAction { public int Updates; public Action OnUpdate; public void Update() { Updates++; OnUpdate?.Invoke(); } }
public class BossPartisan { public AIPeriodAction _period = new(); public List<object> _listOfPrewarms = new(); }
public class BotMinesData
{
    public bool Planting, HasGrenade = true;
    public AIMinePoint Mine = new() { Position = new(20, 0, 0) }, Active;
    public AIMinePoint FindClosestsUnplanted(UnityEngine.Vector3 pos) => Mine;
    public bool GetFirstFragGrenade(out object grenade) { grenade=null; return HasGrenade; }
    public void SetActive(AIMinePoint mine) => Active=mine;
}
public class BotVoxelesPersonalData { public UnityEngine.Vector3 Position; public int Refreshes; public object CurVoxel = new(); public object GetVoxelSafe(UnityEngine.Vector3 p) { Position = p; return CurVoxel; } public void SetCurrectVoxel(object v) { CurVoxel = v; Refreshes++; } }
public class BotWeaponManager { public bool IsMelee, HaveBullets = true; public EFT.InventoryLogic.Weapon CurrentWeapon; public EFT.Player.FirearmController ShootController; public Reload Reload = new(); public Underbarrel UnderbarrelLauncherController = new(); public BotWeaponSelector Selector = new(); public BotGrenadeController Grenades = new(); }
public class Reload : BotReload { public int BulletCount = 30, MaxBulletCount = 30; }
public class Underbarrel : BotUnderbarrelLauncherController { public bool IsActive, SwitchInFight; public bool CanSwitchInFight(EFT.BotOwner bot)=>SwitchInFight; public bool NeedsReload; public bool NeedToReload() => NeedsReload; }
public delegate bool PatrolPointFilterDelegate(EFT.PatrolTarget point);
public class PatrolPointChooserBasic
{
    public float _nextChangeWay = 90f;
    public int Selections;
    public bool SelectionWithSetting, SelectionWithoutNext;
    public PatrolPointFilterDelegate Filter;
    public PatrolPointContainer Alternative;
    public virtual PatrolPointContainer FindNextPoint(bool withSetting, bool withoutNext, int minSubTargets = -1,
        bool canCut = true, PatrolPointFilterDelegate pointFilter = null)
    {
        Selections++; SelectionWithSetting = withSetting; SelectionWithoutNext = withoutNext; Filter = pointFilter;
        return Alternative;
    }
}
public class PatrolPointChooserByData : PatrolPointChooserBasic { }
public class PatrolPointChooserBoss : PatrolPointChooserBasic { }
public class PatrolPointChooserFollower : PatrolPointChooserBasic { }
public class PatrolPointContainer { public EFT.PatrolTarget TargetPoint; public UnityEngine.Vector3 Position => TargetPoint.Position; }
public class PatrolMoveSimple(EFT.BotOwner owner)
{
    public EFT.BotOwner _owner = owner;
    public int Calls;
    public bool Arrived;
    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public bool IsCome() { Calls++; return Arrived; }
    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static bool IsCome(EFT.BotOwner bot, UnityEngine.Vector3? target, bool extraTarget, out float dist)
    {
        var offset = target.HasValue ? target.Value - bot.Position : default;
        if (!extraTarget && Math.Abs(offset.y) <= bot.Settings.FileSettings.Move.Y_APPROXIMATION) offset.y = 0;
        dist = offset.magnitude;
        return !target.HasValue || dist < (extraTarget ? 1f : bot.Settings.FileSettings.Move.REACH_DIST);
    }
}
public class PatrolPointChooserBossGluhar(EFT.BotOwner owner) : PatrolPointChooserBasic
{
    public EFT.BotOwner _owner = owner;
    public int Calls;
    public PatrolPointContainer Next;
    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public override PatrolPointContainer FindNextPoint(bool withSetting, bool withoutNext, int minSubTargets = -1,
        bool canCut = true, PatrolPointFilterDelegate pointFilter = null) { Calls++; return Next; }
}
public static class LayersMaskController { public const int HighPolyWithTerrainMask = 1; }
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT
{
    using UnityEngine;
    public enum WildSpawnType { assault = 1, pmcBot = 9, exUsec = 24, bossGluhar = 27, bossPartisan = 47, bossZryachiy = 30, followeruntar = 1170, ruafRifleman = 2001 , arenaFighter = 3000, arenaFighterEvent = 3001, assaultGroup = 3002, bossBoar = 3003, bossBully = 3004, bossKilla = 3005, bossKnight = 3006, bossKojaniy = 3007, bossKolontay = 3008, bossSanitar = 3009, bossTagilla = 3010, bossTest = 3011, crazyAssaultEvent = 3012, cursedAssault = 3013, followerBigPipe = 3014, followerBirdEye = 3015, marksman = 0, pmcBEAR = 3017, pmcUSEC = 3018, sectantPriest = 3019, sectantWarrior = 3020, followerSanitar = 3021 }
    public enum EBotState { Active, NonActive }
    public enum PatrolMode { simple, follower }
    public class BotsGroup
    { public CorpseController DeadBodiesController=new();
        public BotGroupWarnData BotGroupWarnData = new();
        public int MembersCount = 4;
        public List<BotOwner> Members = new();
        public BotOwner Member(int index) => index < Members.Count ? Members[index] : null;
        public HashSet<Player> Enemies = new();
        public bool IsEnemy(Player player) => Enemies.Contains(player);
    }
    public partial class BotOwner : Behaviour
    {
        public BotWarnData WarnData = new();
        public TestCovers Covers = new();
        public TestGoPoint GoToSomePointData = new();
        public float SDistTo(Vector3 p) => (p-Position).sqrMagnitude;
        public BotOwner() { BotLay=new(){_owner=this}; WeaponManager.Reload._owner=this; WeaponManager.UnderbarrelLauncherController._owner=this; DoorOpener._owner = this; Mover.Owner = this; Mover.ActualPathController.Owner = this; PatrollingData._owner = this; GetPlayer.AIData = new() { BotOwner = this }; }
        public BotLay BotLay; public TestDangerPoints DangerPointsData=new(); public TestLookData LookData=new(); public TestSteering Steering=new();
        public void StopMove()=>Mover.Stop();
        public void SetPose(float pose) { }
        public Boss Boss = new();
        public BotMinesData MinesData = new();
        public BotWeaponManager WeaponManager = new();
        public BotVoxelesPersonalData VoxelesPersonalData = new();
        public EBotState BotState = EBotState.Active;
        public Follower BotFollower = new();
        public int Id;
        public string ProfileId = Guid.NewGuid().ToString();
        public Profile Profile = new();
        public SpawnData SpawnProfileData = new();
        public Settings Settings = new();
        public Memory Memory = new();
        public Brain Brain = new();
        public BotMover Mover = new();
        public StandBy StandBy = new();
        public Medecine Medecine = new();
        public BotDoorOpener DoorOpener = new();
        public PatrollingData PatrollingData = new();
        public Player GetPlayer = new();
        public Inventory Inventory => GetPlayer.InventoryController;
        public Vector3 Position => GetPlayer.Transform.position;
        public bool IsDead;
        public MoreBotsAPI.Components.BotHuntManager Hunt;
        public BotsGroup BotsGroup;
        public readonly Dictionary<Type, object> Components = new();
        public object GetComponent(Type type) => Components.TryGetValue(type, out var c) ? c : type.IsInstanceOfType(Hunt) ? Hunt : null;
    }
    public class CustomNavigationPoint { public Vector3 Position; }
    public class Boss : Leader
    {
        public bool IamBoss, RefuseFollowers; public object BossLogic; public List<BotOwner> Followers = new();
        public int PatrolResets;
        public void SetPatrolMode() => PatrolResets++;
        public bool OfferSelf(BotOwner bot)
        {
            if (RefuseFollowers) return false;
            if (bot.BotFollower.BossToFollow != null || bot.Boss.IamBoss) return true;
            Followers.Add(bot); bot.BotFollower.SetToFollow(this, Followers.Count - 1); return true;
        }
    }
    public class Follower
    {
        public Leader BossToFollow; public PatrolDataFollower PatrolDataFollower = new(); public int Index;
        public void SetToFollow(Leader boss, int index, bool changeLogicMode = false)
        {
            Index=index; if (BossToFollow != null && !changeLogicMode) return;
            BossToFollow=boss; PatrolDataFollower.Activate();
        }
    }
    public class PatrolDataFollower
    {
        public object followerAIBase; public bool IsInited, Disposed;
        public PatrolDataFollower() { }
        public PatrolDataFollower(BotOwner bot, int index) { }
        public void Dispose() { Disposed=true; }
        public void Activate() { IsInited=true; followerAIBase=new object(); }
    }
    public class Leader { public bool IsAlive = true, IsAI = true; public Vector3 Position; public Player Pawn = new(); public Player Player() => Pawn; }
    public class Profile { public string Nickname = "Test"; public Info Info = new(); }
    public class SpawnData { public SpawnParams SpawnParams = new(); }
    public class SpawnParams { public string Id_spawn; }
    public class Info { public Settings Settings = new(); public string Nickname="Test", MainProfileNickname; }
    public class Settings { public WildSpawnType Role; public FileSettings FileSettings = new(); }
    public class FileSettings { public NativeLootMind Mind = new(); public PatrolSettings Patrol = new(); public MoveSettings Move = new(); }
    public class MoveSettings { public float REACH_DIST = 0.5f, Y_APPROXIMATION = 0.2f; }
    public class PatrolSettings { public bool CAN_LOOK_TO_DEADBODIES=true;public float DEAD_BODY_LOOK_PERIOD=.1f,DEAD_BODY_LEAVE_DIST=100,DEAD_BODY_SEE_DIST=80,DEAD_BODY_DROP_ITEM_PROBABILITY; public float STAY_AFTER_LOOT_TIME_MIN = 2f, STAY_AFTER_LOOT_TIME_MAX = 4f; public bool USE_REAL_LOOTING; public float GO_TO_NEXT_POINT_DELTA = 30f, GO_TO_NEXT_POINT_DELTA_RESERV_WAY = 45f; }
    public class EnemyInfo { public Player Person = new(); public Vector3 CurrPosition, Direction; public bool IsVisible, CanShoot; public float PersonalLastSeenTime = -1000, TimeLastSeenReal = -1000; }
    public class Memory
    {
        public EnemyInfo GoalEnemy;
        public TestGoalTarget GoalTarget = new();
        public bool IsUnderFire, IsInCover, HaveGoal=true;
        public CustomNavigationPoint CurCustomCoverPoint;
        public void SetCoverPoints(CustomNavigationPoint point) => CurCustomCoverPoint=point;
    }
    public class Brain { public BaseBrain BaseBrain => Agent._strategy as BaseBrain; public BotLogicDecision? LastDecision; public AICoreAgent<BotLogicDecision> Agent = new(); }
    public class TestGoalTarget { public bool HaveMainTarget() => true; }
    public class StandBy
    {
        public bool CanDoStandBy = true;
        public BotStandByType StandByType = BotStandByType.active;
        public Vector3? CurPoint;
        public bool FailActivation;
        public int Activations, PhysicalNodeCalls;
        public void Activate()
        {
            Activations++;
            if(FailActivation) throw new InvalidOperationException("standby activation failed");
            if(StandByType == BotStandByType.active) return;
            CurPoint=null;
            StandByType=BotStandByType.active;
        }
        public void UpdateNode()
        {
            if(!CanDoStandBy || StandByType!=BotStandByType.goToSave) return;
            PhysicalNodeCalls++;
        }
    }
    public class Medecine { public bool Using; public TestFirstAid FirstAid = new(), SurgicalKit = new(), Stimulators = new(); }
    public class DoorOpener { public bool Interacting; }
    public class PatrollingData : BotData
    {
        public PatrolMode Mode;
        public static PatrolPointChooserBasic GetPointChooser(BotOwner bot, PatrolMode mode, SpawnData data) => new();
        public void SetMode(PatrolMode mode, PatrolPointChooserBasic chooser) { Mode=mode; PointChooser=chooser; }
        public PatrolLootPointsData LootData;
        public PatrolPoint CurPatrolPoint;
        public BotPointControl PointControl = new();
        public PatrolWay Way = new();
        public PatrolPointChooserBasic PointChooser = new();
        public object PatrolMove;
        public Vector3 CurTargetPoint;
        public PatrolStatus Status = PatrolStatus.stay;
        public float _comeTime;
        public float _reservChoosedTime;
        public int Arrivals;
        public Action OnChoose;
        public void FindNextPoint(bool withSetting, bool withoutNext) => OnChoose?.Invoke();
        public void ReserveGoNextPoint() => OnChoose?.Invoke();
        public void ManualUpdate(bool look) { }
        public void MoveUpdate() => _owner.Mover.GoToPoint(CurPatrolPoint.Position, false, .1f);
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void ComeToPoint()
        {
            Arrivals++;
            if (PointControl.Way.PatrolType == PatrolType.reserved) CurPatrolPoint.ActionData?.ComeTo(_owner);
            Status = PatrolStatus.stay;
            _comeTime = Time.time;
        }
    }
    public class BotPointControl
    {
        public PatrolWay Way = new() { PatrolType = PatrolType.reserved };
        public Action<PatrolPointContainer> OnSetTarget;
        public int SetTargets;
        public void SetTarget(PatrolPointContainer next) { SetTargets++; OnSetTarget?.Invoke(next); }
    }
    public class PatrolWay { public string name = "KillaWay"; public PatrolType PatrolType = PatrolType.boss; }
    public class PatrolPoint { public PatrolTarget TargetPoint; public Vector3 Position; public AReserveWayAction ActionData => TargetPoint?.ActionData; }
    public class PatrolTarget { public AReserveWayAction ActionData; public Vector3 Position; public BotOwner Owner; public int SubPointsCount = 10; public bool Free = true; public bool IsFreeFor(BotOwner bot) => Free; public int Id = 123; public string name = "KillaPoint", PatrolPointType = "stayPoint"; }
    public class Inventory : InventoryLogic.InventoryController { }
    public partial class Player
    {
        public AbstractHandsController HandsController;
        public class AbstractHandsController
        {
            public bool Destroyed;
            public virtual EFT.InventoryLogic.Item Item { get; set; }
        }
        public class ItemHandsController : AbstractHandsController
        {
            public HandsOperation CurrentHandsOperation;
        }
        public class HandsOperation { public string State = "Executing"; }
        public class FirearmController : ItemHandsController
        {
            public new InventoryLogic.Weapon Item { get; set; }
            public FirearmOperation CurrentOperation => CurrentHandsOperation as FirearmOperation;
            public bool Processing, Interaction, Launcher, ReloadActive, ThrowSnapshot;
            public bool IsHandsProcessing() { if(ThrowSnapshot)throw new InvalidOperationException();return Processing; }
            public bool IsInInteractionStrictCheck() => Interaction;
            public bool IsInLauncherMode() => Launcher;
            public bool IsInReloadOperation() => ReloadActive || CurrentOperation is BaseReloadOperation;
            public class FirearmOperation : HandsOperation { public new int State; public virtual bool CanStartReload()=>false; }
            public class Idling : FirearmOperation { public bool Pending; public override bool CanStartReload()=>!Pending; }
            public class BaseReloadOperation : FirearmOperation { }
        }
        public AIData AIData;
        public float PoseLevel;
        public int NetworkOpens;
        public void ExecuteInteraction(EFT.Interactive.Door door, InteractionResult result) { NetworkOpens++; door.Open(); }
        public string ProfileId = Guid.NewGuid().ToString();
        public bool IsAI;
        public GameObject gameObject = new();
        public Health HealthController = new();
        public Health ActiveHealthController => HealthController;
        public Bones PlayerBones = new();
        public Profile Profile = new();
        public Transform Transform = new();
        public Vector3 Position => Transform.position;
        public MovementContext MovementContext = new();
        public Inventory InventoryController = new();
        public void Teleport(Vector3 p) => Transform.position = p;
    }
    public class AIData { public BotOwner BotOwner; public bool IsAI; }
    public partial class Health
    {
        public bool IsAlive = true;
        public readonly ValueStruct[] Parts = { new(35,35), new(85,85), new(70,70), new(60,60), new(60,60), new(65,65), new(65,65) };
        public ValueStruct GetBodyPartHealth(EBodyPart part, bool rounded = false)
        {
            if (part != EBodyPart.Common) return Parts[(int)part];
            float hp = 0, maximum = 0;
            foreach (var p in Parts) { hp += p.Current; maximum += p.Maximum; }
            return new(hp, maximum);
        }
        public void ChangeHealth(EBodyPart part, float amount, object damage)
        {
            var p = Parts[(int)part]; p.Current = Math.Clamp(p.Current + amount, 0, p.Maximum); Parts[(int)part] = p;
        }
    }
    public class Bones { public Bone Head = new(); }
    public class Bone { public Transform Original = new(); }
    public class GameWorld
    {
        public readonly Dictionary<Type, object> Components = new();
        public object GetComponent(Type type) => Components.TryGetValue(type, out var value) ? value : null;
        public List<Player> AllAlivePlayersList = [];
        public bool MissingBridge;
        public Bridge GetAlivePlayerBridgeByProfileID(string id) => MissingBridge ? null
            : new() { iPlayer=AllAlivePlayersList.Find(p=>p.ProfileId==id) };
    }
    public class Bridge { public Player iPlayer; }
    public class MovementContext { public bool IsInPronePose; public void ResetFlying() { } }
    public class BotMover
    {
        public BotOwner Owner; public EBotMoverState CurrentState;
        public int OriginalRequests;
        public Vector3[] AwakeRoute;
        public UnityEngine.AI.NavMeshPathStatus AwakeStatus = UnityEngine.AI.NavMeshPathStatus.PathComplete;
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void SetReachDist(float reach) => ActualPathController.SetReachDist(reach);
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public UnityEngine.AI.NavMeshPathStatus GoToPoint(Vector3 target, bool slow, float reach, bool up = false, bool must = true, bool only = false, bool force = false)
        { OriginalRequests++; ActualPathController.GoToByWay(AwakeRoute ?? [Owner.Position, target], reach); return AwakeStatus; }
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public UnityEngine.AI.NavMeshPathStatus GoToPoint(CustomNavigationPoint target, bool slow = false, bool up = false)
        { OriginalRequests++; ActualPathController.GoToByWay([Owner.Position, target.Position], 0.5f); return UnityEngine.AI.NavMeshPathStatus.PathComplete; }
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void GoToByWay(Vector3[] way, float reach) => ActualPathController.GoToByWay(way, reach);
        public bool Pause, Sprinting, NoSprint, IsMoving;
        public float RemainPause, TargetPose = 1f, DestMoveSpeed = 1f;
        public Vector3 _lastGoodCastPoint, _prevSuccessLinkedFrom, _prevLinkPos, PositionOnWayInner, NormDirCurPoint, _dirCurPoint;
        public BotPathController ActualPathController = new();
        public Vector3? TargetPoint => ActualPathController.HavePath ? ActualPathController.TargetPoint.Position : null;
        public bool HasPathAndNoComplete => ActualPathController.HavePath;
        public void MovementResume() => Pause = false;
        public void RecalcWay() { }
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void Stop() { IsMoving = false; ActualPathController.Stop(); }
    }
    public class BotPathController
    {
        public class PathData(BotPathController controller)
        {
            public int CurIndex => controller.CurIndex;
            public int Length => controller.Length;
            public Vector3 GetPoint(int index) => controller.points[index];
            public float ReachDist => controller.ReachDist;
            public void SetReachDist(float reach) => controller.SetReachDist(reach);
            public CustomNavigationPoint TargetPoint => controller.TargetPoint;
        }
        private PathData identity;
        private Vector3[] points;
        private int index;
        public BotOwner Owner; public EBotMoverState CurrentState;
        private float reach = 0.1f;
        public void SetReachDist(float value) => reach = value;
        public int Completions;
        public Vector3? TargetOverride;
        public PathData CurPath => HavePath ? identity : null;
        public float ReachDist => reach;
        private readonly CustomNavigationPoint targetPoint = new();
        public CustomNavigationPoint TargetPoint
        {
            get
            {
                if (!HavePath) return null;
                targetPoint.Position = TargetOverride ?? points[^1];
                return targetPoint;
            }
        }
        public int CurIndex => index;
        public int Length => points.Length;
        public bool HavePath => points != null;
        public void SetPath(BotOwner bot, params Vector3[] route) { Owner = bot; points = route; index = 0; identity = new(this); }
        public void GoToByWay(Vector3[] route, float reachDist) { reach = reachDist; SetPath(Owner, route); }
        public void Stop() => points = null;
        public Vector3 CurrentCorner() => points[index];
        public bool IsLast() => index >= points.Length;
        public bool CheckShouldMove()
        {
            if (Vector3.Distance(Owner.Position, TargetOverride ?? points[^1]) > reach) return true;
            points = null; Completions++; return false;
        }
        public void IncCornerIndex()
        {
            index++;
            if (IsLast()) { points = null; Completions++; }
        }
    }
}
namespace EFT.InventoryLogic { public class ItemEventArgs { public Item Item; } }
namespace EFT.Interactive
{
    public enum EDoorState { Open, Shut, Locked, Interacting, Breaching }
    public class WorldInteractiveObject
    {
        public class InteractionState { public bool Break {get;set;} public EDoorState ResultState {get;set;} public float Duration, ResultAngle; }
        protected InteractionState _interaction = new();
    }
    public class Door : WorldInteractiveObject
    {
        public bool IsBroken;
        public EDoorState DoorState;
        public string Id = "test-door";
        public bool enabled = true, Operatable = true;
        public object InteractingPlayer;
        public float CurrentAngle;
        public int Opens;
        public Action OnOpen;
        public float GetAngle(EDoorState state) => state == EDoorState.Open ? 90 : 0;
        public void Open() { Opens++; if (OnOpen != null) OnOpen(); else DoorState = EDoorState.Interacting; }
        public UnityEngine.Collider Collider = new();
        public UnityEngine.Transform transform = new();
    }
}
namespace SPT.Reflection.Patching
{
    [AttributeUsage(AttributeTargets.Method)] public class PatchPrefixAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class PatchPostfixAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class PatchFinalizerAttribute : Attribute { }
    public abstract class ModulePatch
    {
        protected abstract MethodBase GetTargetMethod();
        public void Enable()
        {
            var methods = GetType().GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var prefix = methods.SingleOrDefault(x => x.GetCustomAttribute<PatchPrefixAttribute>() != null);
            var finalizer = methods.SingleOrDefault(x => x.GetCustomAttribute<PatchFinalizerAttribute>() != null);
            var postfix = methods.SingleOrDefault(x => x.GetCustomAttribute<PatchPostfixAttribute>() != null);
            new HarmonyLib.Harmony(GetType().FullName).Patch(GetTargetMethod(),
                prefix: prefix == null ? null : new HarmonyLib.HarmonyMethod(prefix),
                postfix: postfix == null ? null : new HarmonyLib.HarmonyMethod(postfix),
                finalizer: finalizer == null ? null : new HarmonyLib.HarmonyMethod(finalizer));
        }
    }
}
namespace MoreBotsAPI.Components
{
    public class BotHuntManager
    {
        public EFT.BotOwner botOwner;
        public bool active, shouldRegroup, isRegrouping, ignoreRegroup, regroupPointDirty;
        public UnityEngine.Vector3 regroupPoint, NextRegroupPoint;
        public int Updates, Selections;
        public Func<UnityEngine.Vector3> Select;
        public void Update() => Updates++;
        public UnityEngine.Vector3 GetRegroupPoint() { Selections++; return Select?.Invoke() ?? NextRegroupPoint; }
    }
}
namespace MoreBotsAPI.Behavior.Actions
{
    public class HuntTargetAction { }
    public class HuntRegroupAction { }
    public class SearchForTargetAction { }
    public class UnknownAction { }
}
namespace DrakiaXYZ.BigBrain.Brains
{
    public static class BrainManager
    {
        public static Dictionary<Type, int> CustomLogicsReadOnly { get; } = new()
        {
            [typeof(MoreBotsAPI.Behavior.Actions.HuntTargetAction)] = 9001,
            [typeof(MoreBotsAPI.Behavior.Actions.HuntRegroupAction)] = 9002,
            [typeof(MoreBotsAPI.Behavior.Actions.SearchForTargetAction)] = 9003,
            [typeof(MoreBotsAPI.Behavior.Actions.UnknownAction)] = 9004,
            [typeof(TacticalToasterUNTARGH.Behavior.Actions.GoToCheckpoint)] = 9010,
            [typeof(TacticalToasterUNTARGH.Behavior.Actions.SitAtCheckpoint)] = 9011,
            [typeof(TacticalToasterUNTARGH.Behavior.Actions.SwitchCheckpointCover)] = 9012,
            [typeof(RUAFComeHome.Behavior.Actions.GoToCheckpoint)] = 9020,
            [typeof(RUAFComeHome.Behavior.Actions.SitAtCheckpoint)] = 9021,
            [typeof(RUAFComeHome.Behavior.Actions.SwitchCheckpointCover)] = 9022,
            [typeof(RoguesVRaiders.Objective.TravelLogic)] = 9030,
            [typeof(RoguesVRaiders.Objective.PatrolLogic)] = 9031,
            [typeof(RoguesVRaiders.Objective.LockdownLogic)] = 9032,
            [typeof(RoguesVRaiders.Objective.HuntLogic)] = 9033,
            [typeof(ISBSpecialForces.Behavior.Actions.GoToCheckpoint)] = 9040,
            [typeof(ISBSpecialForces.Behavior.Actions.SitAtCheckpoint)] = 9041,
            [typeof(ISBSpecialForces.Behavior.Actions.SwitchCheckpointCover)] = 9042,
            [typeof(ISBSpecialForces.Behavior.BlackDivision.ISBTacticalMove)] = 9050,
        };
    }
}
namespace Orbit.Navigation
{
    public static class DangerZones { public static bool Inside; public static bool IsInside(UnityEngine.Vector3 p) => Inside; }
}
namespace Orbit.Systems
{
    public class DoorSystem
    {
        private EFT.Interactive.Door[] _doors = [];
        private DoorSpatialIndex _index = new();
        public int Queries;
        public EFT.Interactive.Door[] Doors { get => _doors; set { _doors = value; _index = new(); foreach(var d in value) _index.Update(d); } }
        internal void Nearby(UnityEngine.Vector3 position, float radius, List<EFT.Interactive.Door> result)
        { Queries++; _index.Query(position, radius, result); }
    }
    public static class Log
    {
        public static readonly List<string> Messages = [];
        public static void Always(string message) => Messages.Add(message);
        public static void Info(string message) => Messages.Add(message);
        public static bool CaptureDebug;
        public static void Debug(string message) { if(CaptureDebug) Messages.Add(message); }
        public static void Warning(string message) { Messages.Add(message); }
    }
}

public enum EBotMoverState { Default, NearDoor }
public enum DoorInteractionStatus { CanRun, OpeningDoor }
public enum EInteractionType { Open, Close, Breach }
public class InteractionResult(EInteractionType type) { public EInteractionType Type = type; }
public class NavMeshDoorLink { public EFT.Interactive.Door Door; }
namespace Orbit.Helpers { public static class FikaDetection { public static bool FikaLoaded; } }

public static class LayerDecisionDouble {
 public static BotLogicDecision Next=BotLogicDecision.followerPatrol;
 public static int Calls;
 public static AICoreActionResult<BotLogicDecision,CoreActionResultParams> GetDecision(this object layer) { Calls++; return new(Next,"native decision"); }
}
