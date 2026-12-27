#if SPT5
using EFT;
using EFT.InventoryLogic;
using Orbit.Looting.WeaponSwap;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;

namespace Orbit.Brain;

// SPT 5.0 [proven 2026-12-06, RaidTest dry-gun probe]: a bot that leaves a fight with an empty or low gun stayed
// that way under ORBIT, because ORBIT's IdleAction replaces the game's patrol logic, and nothing else calls
// BotReload while ORBIT owns the bot. Seen: a PMC idled 7 minutes with an empty magazine in the gun and a full
// 20-round magazine in its rig (CanReload true), until SAIN took it into the next fight. A patrol has free hands,
// so ORBIT reloads like SAIN does at peace (at or below 70% loaded), with the game's own reload.
internal static class PatrolReload
{
    private const float PeaceReloadRatio = 0.7f;

    internal static void Check(Agent agent)
    {
        var bot = agent.Bot;
        var player = agent.Player;
        var weapons = bot.WeaponManager;
        var reload = weapons?.Reload;
        if (reload == null || weapons.IsMelee || reload.Reloading || !weapons.IsReady)
        {
            return;
        }
        if (bot.Medecine?.Using == true || bot.Memory.IsUnderFire || bot.Memory.GoalEnemy != null || bot.ShootData.Shooting
            || weapons.Grenades?.ThrowindNow == true || bot.DoorOpener.Interacting
            || agent.LootHandler?.LootTaskRunning == true
            || (agent.LootHandler != null ? !agent.LootHandler.CanEnterGhost : GhostBodyTransition.Busy(player)))
        {
            return;
        }
        var hands = player.HandsController;
        if (hands == null || hands.IsHandsProcessing() || hands.TryCast<Player.FirearmController>() is not { } firearm
            || firearm.IsInReloadOperation() || firearm.IsInInteraction() || firearm.Item.IsUnderBarrelDeviceActive)
        {
            return;
        }
        var weapon = firearm.Item;
        var magazine = weapon.GetCurrentMagazine();
        int loaded = (magazine?.Count ?? 0) + weapon.ChamberAmmoCount;
        int capacity = (magazine?.MaxCount ?? 0) + weapon.Chambers.Length;
        if (capacity <= 0 || loaded > capacity * PeaceReloadRatio)
        {
            return;
        }
        if (weapons.ShootController?.CanStartReload() != true) return;
        // CanReload may itself start a refill or a switch to melee. Request only
        // one native operation, then let the next patrol check inspect the result.
        if (loaded == 0)
        {
            if (!agent.IsActive || agent.IsDormant) return;
            var selector = weapons.Selector;
            if (selector == null || selector.IsChanging || !selector.IsWeaponReady || player.InventoryController.IsChangingWeapon)
                return;
            var equipment = player.Inventory.Equipment;
            var requested = WeaponSupply.Preferred(equipment, selector._mainWeapon);
            var reserve = WeaponSupply.Gun(equipment, requested);
            if (reserve != null && !Same.Ref(reserve, weapon)
                && (WeaponSupply.Loaded(reserve) || WeaponSupply.CanReload(equipment, reserve)))
            {
                var accepted = selector.TryChangeToSlot(requested, true, _ => { });
                if (Log.DebugEnabled) Log.Debug($"PATROL RESERVE: {agent} dry gun, requested={requested} accepted={accepted}");
                return;
            }
            if (weapon.ReloadMode == Weapon.EReloadMode.ExternalMagazine && !WeaponSupply.CanReload(equipment, weapon)
                && WeaponSupply.CanPack(equipment, weapon))
            {
                reload.TryFillMagazines();
                if (Log.DebugEnabled) Log.Debug($"PATROL RESERVE: {agent} requested native packing of empty spare");
                return;
            }
        }
        var canReload = reload.CanReload(true, out var found, out var rounds);
        bool hasMagazine = found != null && found.Count > (magazine?.Count ?? 0)
            && WeaponSupply.SpareFor(weapon, found);
        bool hasLoose = found == null && rounds?.Count > 0 && WeaponSupply.TopLoad(weapon);
        if (!canReload || !(hasMagazine || hasLoose)) return;
        bot.ShootData.EndShoot();
        reload.Reloading = true;
        if (found != null)
        {
            reload.ReloadMagazine(found);
        }
        else
        {
            reload.ReloadAmmo(rounds);
        }
        Log.Debug($"PATROL RELOAD: {agent} loaded={loaded}/{capacity} with={(found != null ? $"magazine {found.Count}" : $"{rounds.Count} loose stacks")}");
    }
}
#endif
