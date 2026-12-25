using EFT;
using EFT.Interactive;
using Orbit.Helpers;

namespace Orbit.Looting;

internal static class LootContainerInteraction
{
    internal static void Close(BotOwner bot, LootableContainer container, bool dormant)
    {
        if (container == null || container.DoorState == EDoorState.Locked || !LootActorGuard.IsCurrent(bot, bot?.GetPlayer)) return;
#if SPT5
        // SPT 5.0: the container's open/close runs a coroutine on its own GameObject; on an inactive (culled) container
        // Unity refuses it ("Coroutine couldn't be started ... is inactive"). Nothing to animate there.
        if (!container.gameObject.activeInHierarchy) return;
#endif
        if (!dormant && bot.gameObject.activeInHierarchy)
            bot.LootOpener?.Interact(container, EInteractionType.Close);
        else if (container.DoorState == EDoorState.Open)
        {
            // No interaction animation can finish on an inactive body. Preserve Fika replication.
            if (FikaDetection.FikaLoaded)
                bot.GetPlayer.ExecuteInteraction(container, new InteractionResult(EInteractionType.Close));
            else container.Close();
        }
    }
}
