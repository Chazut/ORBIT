using System.Threading;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using Orbit.Helpers;
namespace Orbit.Looting.WeaponSwap;
public static partial class WeaponSwapper
{
    // Wait for the hands controller's IsChangingWeapon flag to clear before the next op. Polled instead of
    // blind-delayed so the typical sub-1s case doesn't hold up the bot.
    private static async Task<bool> WaitForIsChangingWeaponAsync(BotOwner bot, string nick, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        const int maxWaitMs = 5000;
        const int pollIntervalMs = 100;
        var ic = bot?.GetPlayer?.InventoryController;
        if (ic == null) return false;
        var elapsed = 0;
        while (elapsed < maxWaitMs)
        {
            bool changing;
            try { changing = ic.IsChangingWeapon || bot.WeaponManager?.Selector?.IsChanging == true; }
            catch { return false; }
            if (!changing) return true;
            await Task.Delay(pollIntervalMs, ct);
            LootActorGuard.RequireOrbitOwned(bot, ct);
            elapsed += pollIntervalMs;
        }
        Log.Warning($"WeaponSwap.WaitForIsChangingWeapon({nick}): hit {maxWaitMs}ms cap; next weapon operation deferred");
        return false;
    }

    private static bool MainWeaponReady(BotOwner bot, EquipmentSlot? requested = null)
    {
        var selector = bot?.WeaponManager?.Selector;
        var player = bot?.GetPlayer;
        var target = selector == null ? null : player?.Inventory?.Equipment?.GetSlot(requested ?? selector._mainWeapon)?.ContainedItem;
#if SPT5
        return target?.TryCast<Weapon>() != null && player.HandsController?.TryCast<Player.FirearmController>() != null
            && Orbit.Helpers.Same.Ref(target, player.HandsController.Item) && Orbit.Helpers.Same.Ref(target, bot.WeaponManager.CurrentWeapon)
#else
        return target is Weapon && player.HandsController is Player.FirearmController
            && ReferenceEquals(target, player.HandsController.Item) && ReferenceEquals(target, bot.WeaponManager.CurrentWeapon)
#endif
            && selector.IsWeaponReady && !selector.IsChanging && !player.InventoryController.IsChangingWeapon;
    }

    // Refresh loadout metadata, then draw only if the actual main weapon is not already ready.
#if SPT5
    // SPT 5.0 [2026-12-09]: swapping slot 1 and slot 2 while one of the two guns is in hands breaks the bot on a Fika
    // host. Seen on awake and on just-woken bots alike (raids 13 and 15, server headless): Fika's
    // BotFirearmControllerHandler.SendPacket and the game's ObjectsFactory.CreateItem threw, the transaction timed out,
    // and the bot was left with no hands (or a knife) and an inventory that refused every later loot. So the gun in
    // hands is put away first: another of the bot's guns (pistol first) is drawn the normal way, the path every
    // weapon change uses, and the swap runs only once it is settled. Finalize then draws the main weapon. No other
    // gun: no swap.
    private static readonly EquipmentSlot[] HoldSlots =
        { EquipmentSlot.Holster, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.FirstPrimaryWeapon };

    internal static async Task<bool> ClearHandsForSwapAsync(BotOwner bot, Item itemA, Item itemB, string nick, CancellationToken ct)
    {
        if (!IsInHands(bot, itemA) && !IsInHands(bot, itemB)) return true;
        LootActorGuard.RequireOrbitOwned(bot, ct);
        var player = bot.GetPlayer;
        var selector = bot.WeaponManager?.Selector;
        Weapon other = null;
        var otherSlot = EquipmentSlot.Holster;
        foreach (var slot in HoldSlots)
        {
            var weapon = player?.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem?.TryCast<Weapon>();
            if (weapon == null || Same.Ref(weapon, itemA) || Same.Ref(weapon, itemB)) continue;
            other = weapon;
            otherSlot = slot;
            break;
        }
        if (selector == null || other == null)
        {
            Log.Info($"WeaponSwap({nick}): swap skipped, one of the two guns is in hands and no other gun can be held meanwhile");
            return false;
        }
        if (BodyAsleep(bot, nick, "swap")) return false;
        bool callback = false, succeeded = false;
        bool accepted = selector.TryChangeToSlot(otherSlot, true, result => { callback = true; succeeded = result.Succeed; });
        for (int elapsed = 0; accepted && elapsed < 5000; elapsed += 100)
        {
            await Task.Delay(100, ct);
            LootActorGuard.RequireOrbitOwned(bot, ct);
            if (callback && !succeeded) break;
            if (callback && IsInHands(bot, other) && selector.IsWeaponReady && !selector.IsChanging
                && !InventoryEvents.Any(player.InventoryController))
            {
                Log.Info($"WeaponSwap({nick}): {otherSlot} drawn so the swap does not move the gun in hands");
                return true;
            }
        }
        Log.Warning($"WeaponSwap({nick}): swap skipped, {otherSlot} draw unconfirmed accepted={accepted} callback={callback} succeeded={succeeded}");
        return false;
    }

    // SPT 5.0 [2026-12-09, raid 38]: a weapon change on a body ORBIT has put to sleep never finishes (its animator is
    // frozen). Not started then: the wake redraw (GhostHandsRecovery) draws the right gun once the body is live.
    // (set in WeaponSwapper.cs: marks the bot's agent for the wake redraw)
    internal static System.Action<BotOwner> AskWakeRedraw;

    private static bool BodyAsleep(BotOwner bot, string nick, string what)
    {
        if (bot?.gameObject != null && bot.gameObject.activeInHierarchy) return false;
        AskWakeRedraw?.Invoke(bot);
        Log.Info($"WeaponSwap({nick}): {what} draw not started, the body is asleep; redrawn on wake");
        return true;
    }

#endif
    private static async Task FinalizeWeaponSwapAsync(BotOwner bot, string nick, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        try
        {
            if (!await WaitForIsChangingWeaponAsync(bot, nick, ct)) return;
            LootActorGuard.RequireOrbitOwned(bot, ct);
            var selector = bot?.WeaponManager?.Selector;
            if (selector == null) return;
            selector.UpdateWeaponsList();
            try { bot.AIData?.CalcPower(); } catch { }
            var requested = WeaponSupply.Preferred(bot.GetPlayer.Inventory.Equipment, selector._mainWeapon);
            // Acquiring a secondary must not start another draw of the weapon already in hands.
            if (MainWeaponReady(bot, requested))
            { Log.Debug($"WeaponSwap.Finalize({nick}): {requested} already ready; redraw skipped"); return; }
#if SPT5
            if (BodyAsleep(bot, nick, "main weapon return")) return;
#endif
            bool callback = false, succeeded = false;
            bool accepted = selector.TryChangeToSlot(requested, true, result => { callback = true; succeeded = result.Succeed; });
            for (int elapsed = 0; accepted && elapsed < 5000; elapsed += 100)
            {
                LootActorGuard.RequireOrbitOwned(bot, ct);
                if (callback && !succeeded) break;
                if (callback && MainWeaponReady(bot, requested))
                { Log.Debug($"WeaponSwap.Finalize({nick}): {requested} ready confirmed"); return; }
                await Task.Delay(100, ct);
            }
            Log.Warning($"WeaponSwap.Finalize({nick}): {requested} return unconfirmed accepted={accepted} callback={callback} succeeded={succeeded}");
        }
        catch (System.OperationCanceledException) { throw; }
        catch (System.Exception e)
        {
            Log.Warning($"WeaponSwap.Finalize({nick}): THREW {e.Message}");
        }
    }

}
