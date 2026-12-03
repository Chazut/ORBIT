using EFT;
using UnityEngine;
using System.Runtime.CompilerServices;

public enum PatrolStatus { go, pause, stay }
public enum PatrolType { patrolling, reserved, boss }
public enum ReserveWayResult { stay, move, shoot, looting, drop }
public class AimingResultParams : CoreActionResultParams { }
public class MoveNode<T> : BotData
{
    public MoveNode(BotOwner bot) { _owner = bot; }
    public virtual void UpdateNodeByBrain(T data) { }
    public void DoorOpen() { }
}
public class StayNode(BotOwner bot) : MoveNode<CoreActionResultParams>(bot)
{
    public override void UpdateNodeByBrain(CoreActionResultParams data) { Calls++; _owner.Mover.Stop(); }
}
public class GoToResrevPlace(BotOwner bot) : MoveNode<CoreActionResultParams>(bot)
{
    public override void UpdateNodeByBrain(CoreActionResultParams data) { Calls++; _owner.Mover.GoToPoint(_owner.PatrollingData.CurPatrolPoint.ActionData.GoTo, false, .1f); }
}
public class PatrolTakeItemsNode(BotOwner bot) : MoveNode<CoreActionResultParams>(bot)
{
    [MethodImpl(MethodImplOptions.NoInlining)] public override void UpdateNodeByBrain(CoreActionResultParams data) => Calls++;
}
public class PatrolDropItemsNode(BotOwner bot) : MoveNode<CoreActionResultParams>(bot)
{
    [MethodImpl(MethodImplOptions.NoInlining)] public override void UpdateNodeByBrain(CoreActionResultParams data) => Calls++;
}
public class AimingToReservWay(BotOwner bot) : MoveNode<CoreActionResultParams>(bot)
{
    [MethodImpl(MethodImplOptions.NoInlining)] public override void UpdateNodeByBrain(CoreActionResultParams data) => Calls++;
}
public abstract class AReserveWayAction
{
    protected ReserveWayResult _cuResult;
    public int Updates, Arrivals, PhysicalOperations;
    public virtual bool Pending { get; set; }
    public Vector3 GoTo = new(10, 0, 0);
    public virtual void ComeTo(BotOwner bot) { Arrivals++; Pending = true; }
    public abstract ReserveWayResult ManualUpdate(BotOwner bot);
}
public class WalkReservWay : AReserveWayAction
{
    public float WaitUntil = 2f;
    public override ReserveWayResult ManualUpdate(BotOwner bot)
    {
        Updates++;
        return _cuResult = Time.time < WaitUntil ? ReserveWayResult.stay : ReserveWayResult.move;
    }
}
public class SitReservWay : AReserveWayAction
{
    public bool ShallLoot = true;
    public override void ComeTo(BotOwner bot) { Arrivals++; _cuResult = ShallLoot ? ReserveWayResult.looting : ReserveWayResult.stay; }
    public override ReserveWayResult ManualUpdate(BotOwner bot)
    {
        Updates++;
        return _cuResult = bot.PatrollingData.Status == PatrolStatus.stay ? ReserveWayResult.stay : ReserveWayResult.move;
    }
}
public class PhysicalReservWay : AReserveWayAction
{
    private bool _shallStartInteract;
    public override bool Pending { get => _shallStartInteract; set => _shallStartInteract = value; }
    public override ReserveWayResult ManualUpdate(BotOwner bot)
    {
        Updates++;
        if (Pending) { Pending = false; PhysicalOperations++; }
        return _cuResult = ReserveWayResult.stay;
    }
}
public class DropItemReservWay : PhysicalReservWay { }
public class DropItemAndHealReservWay : PhysicalReservWay { }
public class UseSurgeKitReservWay : PhysicalReservWay { }
public class ShootReservWay : PhysicalReservWay { }
public class UnknownReservWay : PhysicalReservWay { }
public class ModifiedWalkReservWay : WalkReservWay { }
