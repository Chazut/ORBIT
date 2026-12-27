using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Orbit.Entities;

public enum EBodyPart { Head, Chest, Stomach, LeftArm, RightArm, LeftLeg, RightLeg }
namespace EFT.Ballistics { public interface IMedsController { } }

namespace EFT.HealthSystem
{
    public enum EDamageEffectType { DestroyedPart, Fracture, HeavyBleeding, LightBleeding }
    public enum EStimulatorBuffType { HealthRate, RemoveAllBloodLosses, Other }
    public interface IHeavyBleeding { }
    public interface ILightBleeding { }
    public interface IFracture { }
    public class Health
    {
        public bool IsAlive = true;
        public (float Current, float Maximum)[] Parts = Enumerable.Repeat((50f,50f),7).ToArray();
        public HashSet<(Type,EBodyPart)> Effects = new();
        public bool Refuse;
        public object FindActiveEffect<T>(EBodyPart? part = null) =>
            Effects.Any(e => e.Item1 == typeof(T) && (part == null || e.Item2 == part)) ? this : null;
        public bool IsBodyPartDestroyed(EBodyPart p) => Parts[(int)p].Current == 0;
        public (float Current,float Maximum) GetBodyPartHealth(EBodyPart p, bool _) => Parts[(int)p];
        public bool CanApplyItem(Meds item, EBodyPart p) => !Refuse;
    }
}
namespace EFT.InventoryLogic
{
    public class Effects
    {
        public Dictionary<EDamageEffectType, CostSpec> DamageEffects = new();
        public string StimulatorBuffs = "";
        public List<Buff> BuffSettings = new();
    }
    public record Buff(EStimulatorBuffType BuffType, float Duration, float Value, float Chance = 1, float Delay = 0);
    public record CostSpec(float Cost);
    public record Kit(float HpResource, float HpResourceRate);
    public class Meds { public string TemplateId = "test"; public Kit MedKitComponent; public int StackObjectsCount = 1; public Effects HealthEffectsComponent = new(); }
    public class Stimulator : Meds { }
    public class Inventory
    {
        public bool Blocked, HasEvents;
        public bool IsInventoryBlocked() => Blocked;
        public Inventory Equipment => this;
        public Inventory GetSlot(int slot) => this;
        public Weapon ContainedItem = new();
        public List<Meds> Items = new();
        public int Scans;
        public void GetAcceptableItemsNonAlloc<T>(int[] slots, IList<Meds> target)
        { if (target.Count != 0) throw new Exception("Stale items"); Scans++; foreach (var med in Items) target.Add(med); }
    }
    public class Weapon { }
}
namespace EFT
{
    public enum EBotState { Active, Disposed }
    public class Sensor { public UnityEngine.Vector3 HeadPoint = UnityEngine.Vector3.up * 1.55f; }
    public class Hands { public bool IsHandsProcessing() => false; }
    public class Player
    {
        public UnityEngine.Vector3 Velocity;
        public Health HealthController = new();
        public Inventory InventoryController = new();
        public Inventory Inventory => InventoryController;
        public Hands HandsController = new();
        public class MedsController : Hands, Ballistics.IMedsController
        {
            public bool Destroyed;
            public object CurrentHandsOperation = new(), Callback;
            public Meds Item;
            public object GetOnUsedCallback() => Callback;
        }
    }
    public class MedAction
    {
        public bool Ready = true, Using;
        public bool CanUseByTime() => Ready;
        public bool CanUseNow() => Ready;
        public float _nextPosibleUseTime;
        public Meds CurUsingMeds, _stimulator;
        public EBodyPart _bodyPartToHeal;
        public int Calls;
        public void TryApplyToCurrentPart(Il2CppSystem.Nullable<int> seed) { ArgumentNullException.ThrowIfNull(seed); Calls++; Using = true; }
        public void TryApplyToCurrentPart() { Calls++; Using = true; }
        public void ApplyToCurrentPart() { Calls++; Using = true; }
        public void TryApply(bool force, Il2CppSystem.Nullable<int> seed) { ArgumentNullException.ThrowIfNull(seed); Calls++; Using = true; }
        public void TryApply() { Calls++; Using = true; }
    }
    public class Node
    {
        public bool HaveEnemy, IsChanging, IsWeaponReady = true;
        public int _mainWeapon, Draws;
        public Node Selector => this;
        public void UpdateWeaponsList() { }
        public bool TryChangeToSlot(int slot, bool main) { Draws++; return true; }
        public Node FileSettings => this; public Node Mind => this;
        public bool CAN_USE_MEDS = true, Using, IsVisible, Shooting, IsUnderFire, Reloading, ThrowindNow, Interacting;
        public bool HaveSeen;
        public float TimeLastSeenReal;
        public UnityEngine.Vector3 EnemyLastPositionReal;
        public Node GoalEnemy; public Node Reload => this; public Node Grenades => this;
        public MedAction FirstAid = new(), SurgicalKit = new(), Stimulators = new();
    }
    public class Bot
    { public Sensor LookSensor = new();
      public EBotState BotState = EBotState.Active;
      public Bot gameObject => this;
      public bool activeInHierarchy = true;
      public void SetPose(float pose) { LookSensor.HeadPoint = UnityEngine.Vector3.up * 1.05f; }
      public Node Settings = new(), Medecine = new(), Memory = new(), ShootData = new(), WeaponManager = new(), DoorOpener = new(); }
}
namespace Orbit.Entities
{
    public enum ObjectiveStatus { Moving, Extracting }
    public class Objective { public ObjectiveStatus Status; }
    public class Loot { public bool LootTaskRunning, CanEnterGhost = true; }
    public class Grenades { public bool Armed(float _) => false; }
    public enum MovementStatus { Moving, Stopped, Failed }
    public class Movement { public int PathRevision; public MovementStatus Status; }
    public class Agent { public bool IsActive=true, IsDormant, SoloExtractIsEmergency;
        public float EmergencyHpLow, EmergencyHpLowTime;
        public UnityEngine.Vector3 Position;
        public Movement Movement = new();
        internal Orbit.Brain.PatrolMedicalCare PatrolCare = new(); public Bot Bot=new(); public Player Player=new(); public Objective Objective=new(); public Grenades GrenadeInterruptions; public Loot LootHandler; }
}
namespace Orbit.Looting { internal static class MedicalLootReserve { internal static readonly int[] Carried = {1,2,3}; } }
namespace Orbit.Systems { internal static class GhostBodyTransition { internal static bool Busy(Player _) => false; } }
namespace Orbit.Helpers { internal static class InventoryEvents { internal static bool Any(Inventory inv) => inv.HasEvents; } }
namespace Orbit.Looting { internal static class LootActorGuard { internal static bool IsCurrent(Bot bot, Player p) => bot.BotState == EBotState.Active; } }
namespace Orbit { internal static class Log { internal static bool DebugEnabled = true; internal static void Debug(string _) { } internal static void Info(string _) { } internal static void Warning(string _) { } } }

namespace Il2CppSystem { public sealed class Nullable<T> where T : struct { } }
namespace Orbit.Helpers
{
    internal static class NavMeshCompat
    {
        internal static bool Raycast(UnityEngine.Vector3 a, UnityEngine.Vector3 b, out UnityEngine.AI.NavHit hit, int mask)
            => UnityEngine.AI.NavMesh.Raycast(a, b, out hit, mask);
    }
}
