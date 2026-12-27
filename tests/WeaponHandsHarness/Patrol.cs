#if SPT5
using EFT;
using EFT.InventoryLogic;
using Orbit.Brain;
using Orbit.Entities;

internal static class PatrolChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var source in new[] { EquipmentSlot.SecuredContainer, EquipmentSlot.Backpack })
        {
            var a = new Agent();
            var eq = a.Player.Inventory.Equipment;
            var rifle = new Weapon { AmmoCaliber = "556" };
            eq.Main.ContainedItem = rifle;
            a.Player.HandsController = new Player.FirearmController { Item = rifle };
            var spare = new Magazine();
            var ammo = new Ammo { Caliber = "556", StackObjectsCount = 60 };
            var rig = new CompoundItem(4);
            var reserve = new CompoundItem(4);
            eq.GetSlot(EquipmentSlot.TacticalVest).ContainedItem = rig;
            eq.GetSlot(source).ContainedItem = reserve;
            reserve.Grids[0].Add(ammo);
            rig.Grids[0].Add(spare);

            var reload = a.Bot.WeaponManager.Reload;
            a.Bot.Memory.IsUnderFire = true;
            PatrolReload.Check(a);
            check(reload.Packs == 0 && reload.Probes == 0, "avoid changing inventory under fire");
            a.Bot.Memory.IsUnderFire = false;
            PatrolReload.Check(a);
            check(reload.Packs == 1 && reload.Probes == 0 && !reload.Reloading, "one request, no native probe with side effects");
            check(spare.Count == 0 && ammo.StackObjectsCount == 60, "no invented or consumed ammo before the game confirms packing");

            // Model a completed native transaction before the next patrol update.
            ammo.StackObjectsCount -= 20;
            spare.Count = 20;
            reload.Proposal = spare;
            PatrolReload.Check(a);
            check(reload.Packs == 1 && reload.Probes == 1 && reload.Request == spare, "use the filled spare on the next patrol");
            check(spare.Count + ammo.StackObjectsCount == 60 && rifle.Magazine.Count == 0, "the native controller owns the transfer");

            reload.Reloading = false;
            spare.Count = 0;
            reload.Proposal = null;
            var backup = new Weapon { AmmoCaliber = "762", ReloadMode = Weapon.EReloadMode.InternalMagazine };
            eq.Second.ContainedItem = backup;
            reserve.Grids[0].Add(new Ammo { Caliber = "762", StackObjectsCount = 5 });
            PatrolReload.Check(a);
            check(a.Bot.WeaponManager.Selector.LastSlot == EquipmentSlot.SecondPrimaryWeapon && reload.Packs == 1
                && reload.Probes == 1, "request SKS before native fallback to melee");
        }
    }
}

namespace Orbit.Entities
{
    public class Agent
    {
        public BotOwner Bot = new();
        public Player Player => Bot.GetPlayer;
        public bool IsActive = true, IsDormant;
        public Agent LootHandler => this;
        public bool LootTaskRunning, CanEnterGhost = true;
    }
}

namespace Orbit.Systems
{
    public static class GhostBodyTransition { public static bool Busy(Player player) => false; }
}

namespace EFT
{
    public partial class BotOwner
    {
        public BotOwner Medecine => this;
        public BotOwner Memory => this;
        public BotOwner ShootData => this;
        public BotOwner DoorOpener => this;
        public bool Using, IsUnderFire, Shooting, Interacting;
        public object GoalEnemy;
        public void EndShoot() { }
    }

    public partial class Manager
    {
        public Manager Reload => this;
        public Manager ShootController => this;
        public Manager Grenades => this;
        public bool IsMelee, Reloading, IsReady = true, ThrowindNow;
        public int Packs, Probes;
        public Magazine Proposal, Request;
        public bool CanStartReload() => true;
        public void TryFillMagazines() => Packs++;
        public bool CanReload(bool timed, out Magazine found, out List<Ammo> rounds)
        {
            Probes++;
            found = Proposal;
            rounds = null;
            return found != null;
        }
        public void ReloadMagazine(Magazine magazine) => Request = magazine;
        public void ReloadAmmo(List<Ammo> rounds) => throw new Exception("unexpected loose reload");
    }
}
#endif
