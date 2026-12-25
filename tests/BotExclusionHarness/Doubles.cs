namespace UnityEngine { public static class Time { public static float time; } public class Collider { } }
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT
{
    public enum EBotState { PreActive, Active, Disposed }
    public class BotOwner
    {
        public bool IsDead;
        public EBotState BotState = EBotState.Active;
        public Player GetPlayer = new();
        public string ProfileId = "same-profile";
        public GameObject gameObject = new();
        public Mover Mover = new();
        public Patrol PatrollingData = new();
        public Standby StandBy = new();
        public Brain Brain = new();
        public Profile Profile = new();
        public Medicine Medecine = new();
        public Memory Memory = new();
        public Btr BewareBTR = new();
        public bool ExcludedRole;
        public object Group = new();
        // Simulate a recycled identifier. The production registry must use object identity.
        public override bool Equals(object obj) => obj is BotOwner b && b.ProfileId == ProfileId;
        public override int GetHashCode() => ProfileId.GetHashCode();
    }
    public interface IPlayer { }
    public interface IMedsController { }
    public class DamageInfo { }
    public enum EBodyPart { Head }
    public class Player {
        public AiData AIData = new(); public bool IsYourPlayer; public Controller CharacterController = new();
        public Pom POM = new(); public object HandsController;
        public event Action<Player,IPlayer,DamageInfo,EBodyPart> OnPlayerDead;
        public void Die()=>OnPlayerDead?.Invoke(this,null,new(),EBodyPart.Head);
    }
    public class Pom { public UnityEngine.Collider Collider = new(); }
    public class Profile { public string Nickname="test"; public Info Info = new(); public bool WillBeAPlayerScav()=>false; }
    public class Info { public Settings Settings = new(); }
    public class Settings { public string Role="pmc"; }
    public class Medicine { public bool Using; public Kit SurgicalKit=new(),FirstAid=new(); }
    public class Kit { public bool HaveWork,Have2Do; }
    public class Memory { public object GoalEnemy; public bool IsUnderFire; }
    public class Btr { public bool Danger; public bool ShallRunAway()=>Danger; }
    // EFT assigns Agent only after its constructor has activated the strategy and BigBrain layers.
    // Keep the native accessor's null dereference so spawn tests cannot hide this ordering bug.
    public class Brain { public BaseBrain BaseBrain=new(); public NativeBrainAgent Agent; public string ActiveLayerName()=>Agent.UsingLayer; }
    public class NativeBrainAgent { public string UsingLayer; }
    public class AiData { public bool IsAI = true; }
    public class Controller { public UnityEngine.Collider Collider=new(); public UnityEngine.Collider GetCollider() => Collider; }
    public class GameObject { public bool activeSelf = true; }
    public class Mover { public bool Pause; public int Stops; public void Stop()=>Stops++; }
    public class Patrol { public int Resumes; public void Unpause() => Resumes++; }
    public class Standby { public bool CanDoStandBy = true; public int Activations; public void Activate() => Activations++; }
}
namespace Orbit.Entities
{
    public class Agent
    {
        public float PostCombatHoldUntil;
        public EFT.BotOwner Bot;
        public BaseBrain ManagedBrain;
#if SPT5
        internal Orbit.Brain.BirdEyePatrol BirdEyePatrol;
#endif
        public bool IsActive = true, IsDormant;
        public Loot LootHandler = new();
        public Squad Squad;
        public Stuck Stuck = new();
        public PatrolTreatment PatrolCare = new();
        public object Position => this;
    }
    public class PatrolTreatment
    {
        public bool OwnsTreatment;
        public void ObserveHands(bool medicine, bool hands) { }
        public void Release() => OwnsTreatment = false;
    }
    public class Squad { public List<Agent> Members=new(); }
    public class Stuck { public Recovery Recovery=new(); }
    public class Recovery { public void CancelHandoff(){} public bool TryPrepareHandoff(object position, EFT.Mover mover)=>true; }
    public class Loot { public bool Retired; public void Retire() => Retired = true; }
}
namespace Orbit
{
    public static class Log
    {
        public static readonly List<string> Messages = new();
        public static void Info(string text) => Messages.Add(text);
        public static void Warning(string text) => Messages.Add(text);
        public static void Debug(string text) => Messages.Add(text);
    }
}
namespace Orbit.Systems
{
    internal enum GhostWakeCause { GroupChanged }
    internal record struct GhostWakeReason(GhostWakeCause Cause, string Message);
    public partial class DormancySystem
    {
        internal readonly HashSet<EFT.BotOwner> _vanillaDormant = new(ReferenceEqualityComparer.Instance);
        public bool Safe = true;
        public bool ThrowWake;
        public string LastWakeDetail;
        public Action OnWake;
        public int AgentWakes, NativeWakes, CancelledShots, CancelledQueues;
        private void ForgetStagedBot(EFT.BotOwner bot) => CancelledQueues++;
        private void CancelGhostShooter(string id) => CancelledShots++;
        private void WakeAgentWithReason(Entities.Agent agent, GhostWakeReason reason)
        {
            AgentWakes++;
            LastWakeDetail = reason.Message;
            if (ThrowWake) throw new InvalidOperationException("test wake failure");
            OnWake?.Invoke();
            if (!Safe) return;
            agent.IsDormant = false;
            agent.Bot.gameObject.activeSelf = true;
            agent.Bot.BotState = EFT.EBotState.Active;
        }
        private void WakeVanillaBotWithReason(EFT.BotOwner bot, GhostWakeReason reason)
        {
            NativeWakes++;
            if (!Safe) return;
            _vanillaDormant.Remove(bot);
            bot.gameObject.activeSelf = true;
            bot.BotState = EFT.EBotState.Active;
        }
    }
    public class DoorSystem {
        public int Removed; public bool ThrowRegister;
        public readonly HashSet<object> Registered=new();
        public void UnregisterBot(object collider) { Removed++; Registered.Remove(collider); }
        public void RegisterBot(object collider,object pom) { Registered.Add(collider); if(ThrowRegister)throw new Exception("door registration failure"); }
    }
}
namespace Orbit.Core
{
    public class BotRoster
    {
        public readonly Dictionary<EFT.BotOwner, Entities.Agent> Agents = new(ReferenceEqualityComparer.Instance);
        public Entities.Agent RecycledIdLookup;
        public Entities.Agent GetAgent(EFT.BotOwner bot) => RecycledIdLookup ?? Agents.GetValueOrDefault(bot);
    }
    public class OrbitManager
    {
        public readonly BotRoster Roster = new();
        internal readonly BotExclusions BotExclusions;
        public readonly Systems.DormancySystem DormancySystem = new();
        public readonly Systems.DoorSystem DoorSystem = new();
        public int DetachedAlive, Deaths;
        public bool ThrowRemoval;
        public readonly Dictionary<object,Entities.Squad> Squads=new();
        public OrbitManager() { BotExclusions = new(this, Roster); }
        public bool HasAgent(Entities.Agent agent)=>agent!=null && ReferenceEquals(Roster.GetAgent(agent.Bot),agent);
        public Entities.Agent AddAgent(EFT.BotOwner bot)
        {
            if(BotExclusions.BlocksRegistration(bot))return null;
            var existing=Roster.GetAgent(bot);
            if(existing!=null)return ReferenceEquals(existing.Bot,bot)?existing:null;
            var agent=new Entities.Agent{Bot=bot,IsActive=false};
            if(!Squads.TryGetValue(bot.Group,out var squad))Squads[bot.Group]=squad=new();
            agent.Squad=squad; squad.Members.Add(agent); Roster.Agents.Add(bot,agent);return agent;
        }
        internal void RemoveAgent(Entities.Agent agent, AgentRemoval cause = AgentRemoval.Death)
        {
            if(!HasAgent(agent))return;
            if (ThrowRemoval) throw new InvalidOperationException("test removal failure");
            agent.Squad?.Members.Remove(agent);
            Roster.Agents.Remove(agent.Bot);
            if (cause == AgentRemoval.Detached) DetachedAlive++; else Deaths++;
        }
    }
}
public enum BotLogicDecision { Idle }
public class AICoreLayer<T>(string name) {
    public int Priority=20;
    public string Name()=>name;
    public TLayer TryCast<TLayer>() where TLayer : class => this as TLayer;
}
public class BaseBrain {
    public TBrain TryCast<TBrain>() where TBrain : class => this as TBrain;
    public AICoreLayer<BotLogicDecision> CurLayerInfo;
    public event Action<AICoreLayer<BotLogicDecision>> OnLayerChangedTo;
    public void Select(string name) { CurLayerInfo=new(name);OnLayerChangedTo?.Invoke(CurLayerInfo); }
    public string ShortName()=>"test";
    public int Subscribers=>OnLayerChangedTo?.GetInvocationList().Length??0;
}
#if SPT5
public class BirdEyePatrolLayer() : AICoreLayer<BotLogicDecision>("PtrlBirdEye") { }
public class FollowerBirdEyeLayersStrategy : BaseBrain
{
    public const int PATROL_LOGIC = 3;
    public readonly Dictionary<int, AICoreLayer<BotLogicDecision>> _layers = new() { [PATROL_LOGIC] = new BirdEyePatrolLayer() };
    public bool Active = true;
    public int Changes;
    public bool IsLayerActive(AICoreLayer<BotLogicDecision> layer) => Active && _layers[PATROL_LOGIC] == layer;
    public void DeactivateLayer(int slot) { Active = false; Changes++; }
    public void ActivateLayer(int slot) { Active = true; Changes++; }
}
#endif
namespace DrakiaXYZ.BigBrain.Brains {
    public class CustomLayer(EFT.BotOwner bot, int priority) {
        protected EFT.BotOwner BotOwner=bot;
        public int Priority=priority;
        public virtual bool IsActive()=>false;
    }
}
namespace Orbit.Tasks.Actions {
    public static class LootContainerAction { public static void ReevaluateExtractForSquad(Orbit.Entities.Squad squad){} }
}
