using DrakiaXYZ.BigBrain.Brains;
using EFT;
using Orbit.Patches;

namespace Orbit.Brain;

// A treatment started outside patrol can finish here when combat layers decline.
// ORBIT's own patrol medicine keeps its normal layer and controls its own movement.
internal class OrbitTreatmentLayer(BotOwner bot, int priority) : CustomLayer(bot, priority)
{
    private readonly BaseBrain _brain = bot.Brain.BaseBrain;
    public override string GetName() => "ORBIT : Treatment";

    public override bool IsActive()
        => (BotOwner.Medecine?.Using == true || BotOwner.GetPlayer?.HandsController is IMedsController)
            && (Plugin.TacticalHandoff.For(BotOwner.ProfileId) & Orbit.Interop.HandoffCapabilities.Treatment) != 0
            && BypassGate.IsManaged(BotOwner, _brain);

    public override Action GetNextAction() => new(typeof(IdleAction), "Finishing treatment");
    public override bool IsCurrentActionEnding() => false;
}
