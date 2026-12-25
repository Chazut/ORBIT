#if SPT5
using EFT;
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
        if (hands == null || hands.IsHandsProcessing() || hands is not Player.FirearmController firearm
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
        if (weapons.ShootController?.CanStartReload() != true || !reload.CanReload(true, out var found, out var rounds))
        {
            return;
        }
        // Only swap for a magazine that holds more than the one in the gun.
        if (found != null && magazine != null && found.Count <= magazine.Count)
        {
            return;
        }
        if (found == null && (rounds == null || rounds.Count == 0))
        {
            return;
        }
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
