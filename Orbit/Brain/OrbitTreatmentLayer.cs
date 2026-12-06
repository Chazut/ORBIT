using DrakiaXYZ.BigBrain.Brains;
using EFT;
using Orbit.Patches;

namespace Orbit.Brain;

// Keep the patrol mover released while the game's medical operation finishes, even if all combat
// layers decline. The normal ORBIT layer takes over as soon as the hands are free.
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
