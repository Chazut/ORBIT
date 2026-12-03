using EFT;
using UnityEngine;
using System.Runtime.CompilerServices;

public class BotData { public BotOwner _owner; public int Calls; }
public class BotReload : BotData
{
    public enum EReloadType { MagReload, AmmoReload }
    public bool _reloading, _reloadFailDebug;
    public float _reloadStartTime, _nextReloadTime;
    public EReloadType _reloadType;
    public EFT.InventoryLogic.Weapon _weapon;
    public int WatchdogCalls;
    public bool Reloading { get => _reloading; set { _reloading=value; if(value)_reloadStartTime=Time.time; } }
    public void CheckReloadLongTime()
    {
        WatchdogCalls++;
        if(Reloading && Time.time-_reloadStartTime > (_reloadType==EReloadType.MagReload?16:40) && !_reloadFailDebug)
        { _reloadFailDebug=true;Reloading=false; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public bool TryReload() { Calls++; return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void Reload() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void ReloadMagazine(object mag) => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void ReloadAmmo(object ammo) => Calls++;
}
public class BotWeaponSelector : BotData
{
    public bool IsWeaponReady = true;
    public int WeaponReturns;
    public void TakePrevWeapon() => WeaponReturns++;
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual bool TryChangeToSlot(int slot, bool main, Action callback = null) { Calls++; return true; }
}
public class BotGrenadeController : BotData
{
    public bool ThrowindNow;
    [MethodImpl(MethodImplOptions.NoInlining)] public bool DoThrow() { Calls++; return true; }
}
public class SpecializedSelector : BotWeaponSelector
{
    [MethodImpl(MethodImplOptions.NoInlining)] public override bool TryChangeToSlot(int slot, bool main, Action callback = null) { Calls++; return true; }
}
public class BotUnderbarrelLauncherController : BotData
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void TryEnableReloadDisable(Action callback = null) => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public bool TryEnable(Action callback = null) { Calls++; return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public bool TryDisable(Action callback = null) { Calls++; return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public bool TryReload(Action callback = null) { Calls++; return true; }
}
public class BotDoorOpener
{
    public BotOwner _owner; public int Calls;
    public bool Interacting, _enteringDoorSequence, _doBreach;
    public NavMeshDoorLink _currentDoorLink;
    [MethodImpl(MethodImplOptions.NoInlining)] public bool TryPassCurrentDoor() { Calls++; return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Interact(EFT.Interactive.Door door, EInteractionType interaction) => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void RunEnteringDoorSequence() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ManualUpdate() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void WaitForDoorOpen() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void InteractionWithDoor() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public DoorInteractionStatus UpdateDoorInteractionStatus() { Calls++; return DoorInteractionStatus.CanRun; }
}
public class BotAbstractMedsToPart : BotData
{
    public bool _using, _lastIsCanceled, HaveSmth2Use = true;
    public bool Using { get => _using; set => _using = value; }
    public EBodyPart? _bodyPartToHeal = EBodyPart.RightLeg;
    public EFT.InventoryLogic.Item CurUsingMeds = new();
    public int Refreshes, DamagedPartChecks;
    public string Name() => "test medicine";
    public void FindDamagedPart() => DamagedPartChecks++;
    public void RefreshMeds() => Refreshes++;
}
public class BotFirstAid : BotAbstractMedsToPart
{
    public Action<BotOwner> _onStartApply, _onEndApply;
    public float _lastEndTime;
    public int Applications;
    public void FirstAidApplied() => Applications++;
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void SetRandomPartToHeal() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void TryApplyToCurrentPart(int? animation = null, Action callback = null) => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ApplyToSelf(int? animation = null, Action callback = null) => Calls++;
}
public class BotSurgicalKit : BotAbstractMedsToPart
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void SetRandomPartToHeal() => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ApplyToCurrentPart(Action callbackEndUse = null) => Calls++;
}
public class BotStimulators : BotData
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void StartApplyToTarget(Action<bool> callback = null) => Calls++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void TryApply(bool noCheckDelay = false, int? animVarian = null, Action<bool> callback = null) => Calls++;
}
public class BirdEyePatrolLayer { }
public class PatrolStayAtPositionLayer { }
public class PatrolStayAtPositionLayerWithIndoor { }
public class BoarClosePatrolLayer { }
public class BoarPatrolLayer { }
public class BossBoarPatrolLayer { }
public class HoldNearBossLayer { }
public class KolontayHoldNearBossLayer { }
public class PatrolAssaultLayer { }
public class FullMapPatrolLayer { }
public class FollowerPatrolLayer { }
public class CombatCoverLayer { }

namespace ISBSpecialForces.Behavior.BlackDivision
{
    public class ISBTacticalMove { }
    public class ISBTacticalAgent : Behaviour
    {
        public BotOwner Bot { get; set; }
        public bool HasDestination { get; set; }
        public Vector3 Destination;
        public bool _running, MissionAllowed = true;
        public float MoveUntil = 4.5f;
        public int Disables, Destroys;
        public bool Registered = true;
        public bool Alive
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => Bot != null && ((Behaviour)Bot).isActiveAndEnabled && !Bot.IsDead && Bot.GetPlayer.HealthController.IsAlive && ((Behaviour)this).isActiveAndEnabled;
        }
        public bool CanRunMission() => Alive && MissionAllowed;
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnDisable() { Disables++; _running = false; Registered = false; }
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnDestroy() { Destroys++; _running = false; Registered = false; }
    }
}
namespace ISBSpecialForces.Components
{
    public class BotISBManager : RUAFComeHome.Components.BotRuafManager { }
    public class ISBCameraHuntController
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool EligibleHunter(BotOwner bot) => bot != null && !bot.IsDead && ((Behaviour)bot).isActiveAndEnabled
            && bot.GetPlayer.HealthController.IsAlive && bot.BotsGroup != null && (int)bot.Profile.Info.Settings.Role == 3001
            && bot.GetComponent(typeof(BotISBManager)) is BotISBManager { Assigned: false };
    }
}
namespace ISBSpecialForces.Behavior.Actions
{
    public class GoToCheckpoint { }
    public class SitAtCheckpoint { }
    public class SwitchCheckpointCover { }
}

public class BotLay : BotData { public bool CanProne=true; [MethodImpl(MethodImplOptions.NoInlining)] public bool TryLay() { Calls++; _owner.GetPlayer.MovementContext.IsInPronePose=true; _owner.GetPlayer.PoseLevel=0; return true; } }
public class ZryachiyPatrolLayer { }
