namespace Orbit.Systems;
public partial class MovementSystem
{
    // This suite isolates other movement policies. DoorRecoveryHarness compiles
    // and exercises the complete door guard with real production collision hooks.
    private bool HoldForDoorRecovery(Orbit.Entities.Agent agent)
    {
        if (UnityEngine.Time.time >= agent.Movement.DoorInteractHoldUntil) return false;
        HoldForDoorInteraction(agent);
        return true;
    }
}
