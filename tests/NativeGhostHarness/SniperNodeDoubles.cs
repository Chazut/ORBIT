using EFT;
using UnityEngine;

// Dependencies of the unmodified decompiled MarksmanTargetLayer and LayNode.
public abstract class BaseNode<T>(BotOwner owner)
{
    protected BotOwner _owner = owner;
    public abstract void UpdateNodeByBrain(T data);
}
public class Aiming { public int Calls; public void UpdateNodeByBrain(AimingResultParams data)=>Calls++; }
public class AimingToGoalTarget(BotOwner owner) : Aiming { public BotOwner Owner=owner; }
public class TestDangerPoints { public int Calls; public void CheckDangerPoints(float duration)=>Calls++; }
public class TestLookData { public int Calls; public void SetLookPointByHearing()=>Calls++; }
public class TestSteering { public void LookToDirection(Vector3 direction) { } }
public class AICoreActionEnd(string reason) { public string Reason=reason; }
public abstract class BaseLogicLayer(BotOwner owner, int priority)
{
    protected BotOwner _owner=owner;
    public int Priority=priority;
    protected AICoreActionEnd ContinueNodeLogic=new("continue");
    public bool WasHit;
    protected bool IsHit(float period)=>WasHit;
    public abstract AICoreActionResult<BotLogicDecision,CoreActionResultParams> GetDecision();
    public abstract bool ShallUseNow();
    public abstract string Name();
    public virtual AICoreActionEnd EndRunToCover()=>ContinueNodeLogic;
    public virtual AICoreActionEnd EndLayNode()=>ContinueNodeLogic;
}
