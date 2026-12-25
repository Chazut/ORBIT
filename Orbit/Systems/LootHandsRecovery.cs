using EFT;
using EFT.InventoryLogic;
using Orbit.Entities;
using Orbit.Looting;
using UnityEngine;

namespace Orbit.Systems;

// Only repairs equipment changed by our own looting. Never takes control of arbitrary melee AI.
internal static class LootHandsRecovery
{
    internal static void Queue(Agent agent)
    {
        if (agent == null || agent.IsDormant) return;
        if (!agent.LootHandsPending)
        {
            agent.LootHandsAttempts = 0;
            agent.LootHandsRetryAt = Time.time;
#if SPT5
            agent.LootHandsBlockedSince = -1f;
            agent.LootHandsBlockReason = null;
#endif
            Log.Debug($"LOOT HANDS: {agent} reconciliation queued");
        }
        agent.LootHandsPending = true;
    }

    internal static void Tick(Agent agent)
    {
        // The hands of a bot another layer took (SAIN's combat layer, a heal layer) are that layer's: the
        // reconciliation waits until ORBIT owns the body again (LootActorGuard.OrbitOwnsBody).
#if SPT5
        if (!agent.LootHandsPending || Time.time < agent.LootHandsRetryAt) return;
#else
        if (!agent.LootHandsPending || agent.IsDormant || !agent.IsActive || Time.time < agent.LootHandsRetryAt) return;
#endif
        agent.LootHandsRetryAt = Time.time + .5f;
        var bot = agent.Bot;
        var player = agent.Player;
#if SPT5
        // Logged once per reason (Blocked); these waits are unbounded by design.
        if (Blocked(agent, agent.IsDormant ? "asleep" : !agent.IsActive ? "another layer owns the bot"
            : !LootActorGuard.IsCurrent(bot, player) ? "bot replaced" : bot.BotState != EBotState.Active ? "bot not active"
            : !bot.gameObject.activeInHierarchy ? "body inactive" : null))
            return;
#else
        if (!LootActorGuard.IsCurrent(bot, player) || bot.BotState != EBotState.Active
            || !bot.gameObject.activeInHierarchy) return;
#endif
        try
        {
#if SPT5
            var hands = player.HandsController;
#endif
            // Cancellation only releases the waiter, not EFT/Fika's pending transaction.
#if SPT5
            if (Blocked(agent, agent.LootHandler?.LootTaskRunning == true ? "loot task running"
                : agent.LootHandler?.CanEnterGhost == false ? "loot handler busy"
                : GhostBodyTransition.Busy(player) ? "body busy"
                : bot.Medecine?.Using == true ? "healing"
                : bot.WeaponManager?.Reload?.Reloading == true ? "reloading"
                : bot.WeaponManager?.Grenades?.ThrowindNow == true ? "throwing" : null))
                return;
            // SPT 5.0 [2026-12-09]: a weapon swap that timed out on a Fika host left its inventory event pending for the
            // rest of the raid, with the bot holding nothing or a knife (raids 13, 15). Waiting for that event forever
            // meant never redrawing. Without a firearm in hands, stop waiting for it after 5 s.
            var eventPending = false;
            foreach (var operation in player.InventoryController.SelectEvents<ItemEventArgs>()) { eventPending = true; break; }
            var noFirearm = hands is not Player.FirearmController;
            if (eventPending && Blocked(agent, "inventory event pending", noFirearm ? 5f : float.MaxValue)) return;
            if (!eventPending) Unblocked(agent);
#else
            if (agent.LootHandler?.LootTaskRunning == true || agent.LootHandler?.CanEnterGhost == false
                || GhostBodyTransition.Busy(player) || bot.Medecine?.Using == true
                || bot.WeaponManager?.Reload?.Reloading == true || bot.WeaponManager?.Grenades?.ThrowindNow == true)
                return;
            foreach (var operation in player.InventoryController.SelectEvents<ItemEventArgs>()) return;
#endif
            var selector = bot.WeaponManager?.Selector;
#if SPT5
            // With no controller the selector's ready flags can't clear on their own: don't wait for them.
            if (selector == null || (hands != null && (!selector.IsWeaponReady || selector.IsChanging))) return;
#else
            if (selector == null || !selector.IsWeaponReady || selector.IsChanging) return;
            var hands = player.HandsController;
#endif
            // Respect medical/grenade/unknown controllers, firing, reloads and underbarrel actions.
            if (hands is Player.FirearmController firearm)
            {
                if (bot.ShootData?.Shooting == true || firearm.IsInReloadOperation() || firearm.Item.IsUnderBarrelDeviceActive) return;
                foreach (var slot in Slots)
#if SPT5
                    if (Orbit.Helpers.Same.Ref(player.Inventory.Equipment.GetSlot(slot)?.ContainedItem, firearm.Item))
#else
                    if (ReferenceEquals(player.Inventory.Equipment.GetSlot(slot)?.ContainedItem, firearm.Item))
#endif
                    {
                        // A combat-selected pistol/secondary is just as valid as the primary.
                        selector.UpdateWeaponsList();
                        agent.LootHandsPending = false;
                        Log.Debug($"LOOT HANDS: {agent} owned firearm confirmed attempts={agent.LootHandsAttempts}");
                        return;
                    }
            }
#if SPT5
            // No controller at all: a draw that failed natively (ObjectsFactory.CreateItem) can leave none, and the bot
            // then throws in DoorInteractState every frame at the next door. A redraw is the way back.
            else if (hands != null && hands is not Player.KnifeController && hands is not Player.EmptyHandsController) return;
#else
            else if (hands is not Player.KnifeController && hands is not Player.EmptyHandsController) return;
#endif
            if (agent.LootHandsAttempts >= 3)
            {
                agent.LootHandsPending = false;
                Log.Warning($"LOOT HANDS: {agent} recovery exhausted attempts={agent.LootHandsAttempts}");
                return;
            }
            selector.UpdateWeaponsList();
            var target = selector._mainWeapon;
#if SPT5
            if (player.Inventory.Equipment.GetSlot(target)?.ContainedItem?.TryCast<Weapon>() == null)
#else
            if (player.Inventory.Equipment.GetSlot(target)?.ContainedItem is not Weapon)
#endif
                foreach (var slot in Slots)
#if SPT5
                    if (player.Inventory.Equipment.GetSlot(slot)?.ContainedItem?.TryCast<Weapon>() != null) { target = slot; break; }
            if (player.Inventory.Equipment.GetSlot(target)?.ContainedItem?.TryCast<Weapon>() == null)
#else
                    if (player.Inventory.Equipment.GetSlot(slot)?.ContainedItem is Weapon) { target = slot; break; }
            if (player.Inventory.Equipment.GetSlot(target)?.ContainedItem is not Weapon)
#endif
            {
                agent.LootHandsPending = false;
                Log.Debug($"LOOT HANDS: {agent} no owned firearm to restore");
                return;
            }
            agent.LootHandsAttempts++;
            agent.LootHandsRetryAt = Time.time + 5f;
            bool accepted = selector.TryChangeToSlot(target, true);
#if SPT5
            Log.Info($"LOOT HANDS: {agent} redraw requested slot={target} accepted={accepted} attempt={agent.LootHandsAttempts} hands={(hands == null ? "none" : hands.GetType().Name)}");
#else
            Log.Debug($"LOOT HANDS: {agent} redraw requested slot={target} accepted={accepted} attempt={agent.LootHandsAttempts}");
#endif
            // Confirmation on a later tick, never from a request acknowledgement.
        }
        catch (System.Exception e)
        {
            agent.LootHandsRetryAt = Time.time + 5f;
            if (++agent.LootHandsAttempts >= 3) agent.LootHandsPending = false;
            Log.Warning($"LOOT HANDS: {agent} recovery deferred: {e.Message}");
        }
    }

#if SPT5
    // True while the reason holds and has held for less than `limit` seconds. Logs each new reason once.
    private static bool Blocked(Agent agent, string reason, float limit = float.MaxValue)
    {
        // No reason: not blocked here. The timer is cleared only when nothing blocks (Unblocked), so a pending event's
        // 5 s are not restarted by the other checks on every tick.
        if (reason == null) return false;
        if (agent.LootHandsBlockReason != reason)
        {
            agent.LootHandsBlockReason = reason;
            agent.LootHandsBlockedSince = Time.time;
            Log.Info($"LOOT HANDS: {agent} recovery waiting: {reason}");
        }
        if (Time.time - agent.LootHandsBlockedSince < limit) return true;
        Log.Info($"LOOT HANDS: {agent} {reason} for {Time.time - agent.LootHandsBlockedSince:F0}s with no firearm in hands, redrawing anyway");
        agent.LootHandsBlockedSince = Time.time;
        return false;
    }

    private static void Unblocked(Agent agent)
    {
        agent.LootHandsBlockReason = null;
        agent.LootHandsBlockedSince = -1f;
    }

#endif
    private static readonly EquipmentSlot[] Slots =
        { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster };
}
