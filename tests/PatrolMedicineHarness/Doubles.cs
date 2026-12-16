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
        public List<Meds> Items = new();
        public int Scans;
        public void GetAcceptableItemsNonAlloc<T>(int[] slots, List<Meds> target)
        { if (target.Count != 0) throw new Exception("Stale items"); Scans++; target.AddRange(Items); }
    }
}
namespace EFT
{
    public class Sensor { public UnityEngine.Vector3 HeadPoint = UnityEngine.Vector3.up * 1.55f; }
    public class Hands { public bool IsHandsProcessing() => false; }
    public class Player { public UnityEngine.Vector3 Velocity; public Health HealthController = new(); public Inventory InventoryController = new(); public Hands HandsController = new(); }
    public class MedAction
    {
        public bool Ready = true, Using;
        public bool CanUseByTime() => Ready;
        public bool CanUseNow() => Ready;
        public float _nextPosibleUseTime;
        public Meds CurUsingMeds, _stimulator;
        public EBodyPart _bodyPartToHeal;
        public int Calls;
        public void TryApplyToCurrentPart() { Calls++; Using = true; }
        public void ApplyToCurrentPart() { Calls++; Using = true; }
        public void TryApply() { Calls++; Using = true; }
    }
    public class Node
    {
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
        public UnityEngine.Vector3 Position;
        public Movement Movement = new();
        internal Orbit.Brain.PatrolMedicalCare PatrolCare = new(); public Bot Bot=new(); public Player Player=new(); public Objective Objective=new(); public Grenades GrenadeInterruptions; public Loot LootHandler; }
}
namespace Orbit.Looting { internal static class MedicalLootReserve { internal static readonly int[] Carried = {1,2,3}; } }
namespace Orbit.Systems { internal static class GhostBodyTransition { internal static bool Busy(Player _) => false; } }
namespace Orbit { internal static class Log { internal static void Debug(string _) { } } }
