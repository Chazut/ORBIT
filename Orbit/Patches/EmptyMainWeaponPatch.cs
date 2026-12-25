#if SPT5
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using Orbit.Core;
using Orbit.Helpers;
using Orbit.Looting.WeaponSwap;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Orbit.Patches;

// SPT 5.0 [found 2026-12-06 with the RaidTest magazine probe]: the game's BotWeaponSelector.ManualUpdate puts a bot
// back on its main gun as soon as it has no enemy (or has not seen one for 30 s), even when that gun is empty and the
// bot carries nothing to load it with. A PMC that ran its AK dry and finished the fight with its second gun (18 rounds)
// was switched back to the empty AK every time ORBIT took it over, then met the next enemy with an empty gun and had to
// switch again under fire (seen 3 times in one Factory raid). Same game code on 4.1; it shows more now because ORBIT
// patrols reload (PatrolReload) and so keep a loaded second gun in hand.
// Raid 9 also showed bots with two empty guns switching between them every 2 s.
// The switch back is held only while the main gun has no rounds and nothing in the bot's gear can feed it: drawing it
// can never help. Every other case runs the game's own code. Only bots ORBIT is steering are touched (the case comes up
// when ORBIT takes a bot over after a fight); bots under other brains keep the game's weapon logic.
public class EmptyMainWeaponPatch : ModulePatch
{
    private static readonly HashSet<int> Logged = new();

    protected override MethodBase GetTargetMethod()
        => typeof(BotWeaponSelector).GetMethod(nameof(BotWeaponSelector.ManualUpdate));

    [PatchPrefix]
    public static bool Prefix(BotWeaponSelector __instance)
    {
        try
        {
            if (!__instance._canChangeToSupportWeapons || __instance._lastEquipmentSlot != __instance._supportWeapon
                || !__instance.IsWeaponReady)
            {
                return true;
            }
            var owner = __instance._owner;
            // Only bots ORBIT is steering: other brains (vanilla, SAIN, COMET) keep the game's own weapon logic.
            var roster = OrbitSingleton<BotRoster>.Instance;
            if (owner == null || roster == null || !roster.IsOrbitActive(owner))
            {
                return true;
            }
            var goal = owner.Memory?.GoalEnemy;
            if (goal != null && Time.time - goal.TimeLastSeen <= 30f)
            {
                return true;
            }
            var equipment = owner.GetPlayer?.InventoryController?.Inventory?.Equipment;
            var main = equipment?.GetSlot(__instance._mainWeapon)?.ContainedItem?.TryCast<Weapon>();
            var inHand = equipment?.GetSlot(__instance._supportWeapon)?.ContainedItem?.TryCast<Weapon>();
            if (main == null || inHand == null || Rounds(main) > 0 || CanFeed(equipment, main))
            {
                return true;
            }
            if (Logged.Add(owner.Id))
            {
                Log.Warning($"EMPTY MAIN GUN: {owner.name} keeps {inHand.ShortName.Localized()} ({Rounds(inHand)} rounds); main {main.ShortName.Localized()} is empty with nothing to load");
            }
            return false;
        }
        catch (Exception)
        {
            // A lookup error must never stop the game's own weapon logic.
            return true;
        }
    }

    private static int Rounds(Weapon weapon) => (weapon.GetCurrentMagazine()?.Count ?? 0) + weapon.ChamberAmmoCount;

    // True when any spare magazine with rounds fits the gun, or loose rounds of its caliber sit in a rig, pocket or bag.
    private static bool CanFeed(InventoryEquipment equipment, Weapon weapon)
    {
        foreach (var item in equipment.GetAllItems())
        {
            var mag = item.TryCast<Magazine>();
            var ammo = mag == null ? item.TryCast<Ammo>() : null;
            if (mag != null)
            {
                // A magazine inside a gun (this one or the one in hand) is not a spare: BotReload never takes it.
                if (mag.Count > 0 && mag.Parent?.Container?.ParentItem?.TryCast<Weapon>() == null && MagazineCompatibility.Fits(weapon, mag))
                {
                    return true;
                }
            }
            else if (ammo != null && string.Equals(ammo.Caliber, weapon.AmmoCaliber, StringComparison.OrdinalIgnoreCase))
            {
                var holder = ammo.Parent?.Container?.ParentItem;
                if (holder?.TryCast<Magazine>() == null && holder?.TryCast<Weapon>() == null)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
#endif
