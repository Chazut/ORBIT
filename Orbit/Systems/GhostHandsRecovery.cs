using EFT;
using EFT.InventoryLogic;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Looting;
using Orbit.Looting.WeaponSwap;
using UnityEngine;

namespace Orbit.Systems;

internal static class GhostHandsRecovery
{
#if SPT5
    // SPT 5.0 [2026-12-09, RaidTest SwapProbe, raid 38]: a weapon change asked for while the body was asleep (its
    // GameObject off) never gets past its first step: the body's animator is frozen, so the old weapon's "put away"
    // never ends (RemoveFromHandsEventArgs at Begin forever, the inventory blocked, the bot unable to switch guns or
    // loot for the rest of the raid). Once the body is awake and such a change has stood still for StuckSeconds (a
    // live one takes about a second), push it through: FastForwardCurrentOperations completes the stuck step, and
    // with the animator running again the rest of the change goes on by itself. At most MaxPushes per episode.
    private const float StuckSeconds = 6f;
    private const int MaxPushes = 3;

    internal static void FinishStuckChange(Agent agent)
    {
        if (Time.time < agent.StuckHandsCheckAt) return;
        agent.StuckHandsCheckAt = Time.time + 1f;
        var bot = agent.Bot;
        var player = agent.Player;
        if (agent.IsDormant || bot == null || player == null || bot.IsDead || !bot.gameObject.activeInHierarchy)
        {
            agent.StuckHandsSince = -1f;
            return;
        }
        try
        {
            var controller = player.InventoryController;
            // (a heal, reload or throw runs its own hands events for longer than a draw: never cut those short)
            var busy = bot.Medecine?.Using == true || bot.WeaponManager?.Reload?.Reloading == true
                || bot.WeaponManager?.Grenades?.ThrowindNow == true || GhostBodyTransition.Busy(player);
            if (busy || controller == null || !controller.IsInventoryBlocked() || !HandsChangePending(controller, out var what, out var key))
            {
                if (agent.StuckHandsSince >= 0f && agent.StuckHandsPushes > 0)
                    Log.Info($"WAKE HANDS: {agent} weapon change finished after {agent.StuckHandsPushes} push(es)");
                agent.StuckHandsSince = -1f;
                agent.StuckHandsPushes = 0;
                agent.StuckHandsKey = null;
                return;
            }
            // only the same operation at the same step for the whole wait (a chain of normal draws is not a stall)
            if (agent.StuckHandsSince < 0f || agent.StuckHandsKey != key)
            {
                agent.StuckHandsSince = Time.time;
                agent.StuckHandsKey = key;
                return;
            }
            if (Time.time - agent.StuckHandsSince < StuckSeconds || agent.StuckHandsPushes >= MaxPushes) return;
            agent.StuckHandsPushes++;
            agent.StuckHandsSince = Time.time;
            player.FastForwardCurrentOperations();
            Log.Info($"WAKE HANDS: {agent} weapon change stuck at {what} for {StuckSeconds:F0}s with the body awake, pushed through (push {agent.StuckHandsPushes}/{MaxPushes})");
        }
        catch (System.Exception e)
        {
            agent.StuckHandsCheckAt = Time.time + 5f;
            Log.Warning($"WAKE HANDS: {agent} check failed: {e.Message}");
        }
    }

    private static bool HandsChangePending(ItemController controller, out string what, out string key)
    {
        what = key = null;
        var events = controller.ActiveEvents;
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e == null) continue;
            string type;
            try { type = e.GetIl2CppType().Name; } catch { continue; }
            if (type.IndexOf("Hands", System.StringComparison.Ordinal) < 0) continue;
            what = type + ":" + e.Status;
            key = e.Pointer.ToInt64() + ":" + what;
            return true;
        }
        return false;
    }

#endif
    internal static void Tick(Agent agent)
    {
#if SPT5
        FinishStuckChange(agent);
#endif
        if (!agent.GhostHandsResync || agent.IsDormant || !agent.IsActive || Time.time < agent.GhostHandsRetryAt) return;
        agent.GhostHandsRetryAt = Time.time + 1f;
        var bot = agent.Bot;
        var player = agent.Player;
        if (!LootActorGuard.IsCurrent(bot, player) || bot.BotState != EBotState.Active
            || !bot.gameObject.activeInHierarchy) return;
        try
        {
            // A retained Ghost loot session can finish after the wake. Let it settle first.
            if (agent.LootHandler?.LootTaskRunning == true || agent.LootHandler?.CanEnterGhost == false
                || GhostBodyTransition.Busy(player) || bot.Medecine?.Using == true
                || bot.WeaponManager?.Reload?.Reloading == true || bot.WeaponManager?.Grenades?.ThrowindNow == true)
                return;
            if (InventoryEvents.Any(player.InventoryController)) return;
            var selector = bot.WeaponManager?.Selector;
            if (selector == null || !selector.IsWeaponReady) return;
            if (agent.GhostHandsDrawPending)
            {
                // Native completion must leave real, owned equipment in the hands. A successful
                // request alone is insufficient: its asynchronous animation can still fail.
                var held = player.HandsController?.Item;
                var slot = player.Inventory?.Equipment?.GetSlot(selector.LastEquipmentSlot);
#if SPT5
                if (held != null && Orbit.Helpers.Same.Ref(held, slot?.ContainedItem))
#else
                if (held != null && ReferenceEquals(held, slot?.ContainedItem))
#endif
                {
                    agent.GhostHandsResync = agent.GhostHandsDrawPending = false;
                    Log.Debug($"GHOST HANDS: {agent} weapon redraw confirmed");
                    return;
                }
                agent.GhostHandsDrawPending = false;
            }
            // Do not start another draw while the combat controller needs the current hands.
            if (bot.Memory?.HaveEnemy == true || bot.Memory?.IsUnderFire == true) return;
            agent.GhostHandsDrawPending = WeaponSwapper.ResyncHandsAfterWake(bot, agent.ToString());
        }
        catch (System.Exception e)
        {
            agent.GhostHandsRetryAt = Time.time + 5f;
            Log.Warning($"GHOST HANDS: {agent} recovery deferred: {e.Message}");
        }
    }
}
