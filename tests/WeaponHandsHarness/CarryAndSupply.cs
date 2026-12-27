using EFT;
using EFT.InventoryLogic;
using Orbit.Looting.WeaponSwap;

static class CarryAndSupply
{
    internal static async Task Run(Action<bool,string> check)
    {
        foreach (var target in new[]{EquipmentSlot.TacticalVest, EquipmentSlot.Backpack})
        foreach (var scenario in new[]{"success", "no space", "move failure", "cancel", "exchange failure", "return failure", "wrong shape"})
        {
            var bot = new BotOwner();
            var ic = bot.GetPlayer.InventoryController;
            var equipment = ic.Inventory.Equipment;
            var current = new CompoundItem(10);
            var candidate = new CompoundItem(14);
            var slot = equipment.GetSlot(target);
            slot.ContainedItem = current;
            var staging = new CompoundItem(scenario == "no space" ? 4 : 6);
            equipment.GetSlot(EquipmentSlot.Pockets).ContainedItem = staging;
            Item[] items = [new Item(), new Magazine(), new Item(), new Ammo(), new Magazine()];
            foreach (var item in items) current.Grids[0].Add(item);
            if (scenario == "wrong shape") items[4].Width = 7;
            if (scenario == "move failure") ic.FailMove = 5;
            if (scenario == "exchange failure") ic.FailExchange = true;
            if (scenario == "return failure") ic.FailMove = 8;
            using var cancel = new CancellationTokenSource();
            if (scenario == "cancel") ic.OnMove = () => { if (ic.Moves == 4) cancel.Cancel(); };
            bool swapped = false;
            try { swapped = await CarryExchange.TrySwapAsync(bot, slot, current, candidate, target, "fixture", cancel.Token); }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            check(items.All(i => i.IsChildOf(equipment)), $"all items still owned after {scenario}");
            check(swapped == (scenario is "success" or "return failure") && slot.ContainedItem == (swapped ? candidate : current),
                $"correct {target} after {scenario}");
            if (scenario == "success") check(items.All(i => i.IsChildOf(candidate)), "restored to new equipment");
        }
        foreach (var scenario in new[]{"success", "stage failure", "swap refusal", "delayed swap", "return failure"})
        {
            var owner = new BotOwner();
            var inventory = owner.GetPlayer.InventoryController;
            var kit = inventory.Inventory.Equipment;
            var slot = kit.GetSlot(EquipmentSlot.TacticalVest);
            var oldRig = new CompoundItem(7);
            var newRig = new CompoundItem(10);
            slot.ContainedItem = oldRig;
            kit.GetSlot(EquipmentSlot.Pockets).ContainedItem = new CompoundItem(1);
            kit.GetSlot(EquipmentSlot.Backpack).ContainedItem = new CompoundItem(8);
            var stanag = new Magazine { Width = 2, Count = 20 };
            var ammo = new Ammo { StackObjectsCount = 16 };
            oldRig.Grids[0].Add(stanag);
            oldRig.Grids[0].Add(ammo);
            oldRig.Grids[0].Add(new Item());
            inventory.FailExchange = scenario is "swap refusal" or "delayed swap";
            if (scenario == "delayed swap") inventory.ActiveEvents.Add(new ItemEventArgs());
            if (scenario == "stage failure") inventory.FailMove = 2;
            if (scenario == "return failure") inventory.FailMove = 5;
            bool swapped = await CarryExchange.TrySwapAsync(owner, slot, oldRig, newRig, EquipmentSlot.TacticalVest, "fixture", default);
            check(stanag.IsChildOf(kit) && ammo.IsChildOf(kit) && stanag.Count == 20 && ammo.StackObjectsCount == 16,
                $"magazine and loose stock retained on body after {scenario}");
            if (scenario == "delayed swap") check(inventory.Moves == 3, "no additional transaction on unsettled exchange");
            else check(stanag.IsChildOf(slot.ContainedItem), $"STANAG available in rig after {scenario}");
            check(swapped == (scenario is "success" or "return failure"), $"rig upgrade with standard pockets: {scenario}");
        }
        var b = new BotOwner();
        var e = b.GetPlayer.Inventory.Equipment;
        var m4 = new Weapon{AmmoCaliber = "556"};
        var sks = new Weapon{AmmoCaliber = "762", ReloadMode = Weapon.EReloadMode.InternalMagazine};
        e.Main.ContainedItem = m4;
        e.Second.ContainedItem = sks;
        var secure = new CompoundItem(25);
        var rig = new CompoundItem(10);
        e.GetSlot(EquipmentSlot.SecuredContainer).ContainedItem = secure;
        e.GetSlot(EquipmentSlot.TacticalVest).ContainedItem = rig;
        secure.Grids[0].Add(new Ammo{Caliber="556",StackObjectsCount=1838});
        check(!WeaponSupply.CanReload(e, m4) && !WeaponSupply.CanPack(e, m4), "loose stock cannot feed a mounted empty STANAG");
        check(!WeaponSupply.CanReload(e, sks), "incompatible caliber");
        rig.Grids[0].Add(new Ammo{Caliber="762", StackObjectsCount=66});
        check(WeaponSupply.CanReload(e, sks), "fixed SKS accepts loose rounds");
        check(WeaponSupply.Preferred(e, EquipmentSlot.FirstPrimaryWeapon)==EquipmentSlot.SecondPrimaryWeapon, "draw a reloadable SKS");
        b.GetPlayer.HandsController = new Player.FirearmController{Item=m4};
        b.WeaponManager.CurrentWeapon = m4;
        var selector = b.WeaponManager.Selector;
        selector.OnDraw = () => { b.GetPlayer.HandsController.Item = sks; b.WeaponManager.CurrentWeapon = sks; };
        await WeaponSwapper.Finalize(b);
        check(selector.Requests == 1 && selector.LastSlot == EquipmentSlot.SecondPrimaryWeapon, "dry gun in hands does not block the reserve");
        var spare = new Magazine();
        rig.Grids[0].Add(spare);
        check(WeaponSupply.CanPack(e, m4) && !WeaponSupply.CanReload(e, m4), "empty spare needs packing");
        var backpack = new CompoundItem(8);
        e.GetSlot(EquipmentSlot.Backpack).ContainedItem = backpack;
        var loose = secure.Grids[0].Items[0];
        backpack.Grids[0].Add(loose);
        check(WeaponSupply.CanPack(e, m4), "loose stock in backpack can pack quick-access spare");
        backpack.Grids[0].Add(spare);
        check(!WeaponSupply.CanPack(e, m4), "spare in backpack is outside fast-access slots");
        spare.Count = 20;
        check(!WeaponSupply.CanReload(e, m4), "loaded spare in backpack is not reloadable");
        rig.Grids[0].Add(spare);
        check(WeaponSupply.Preferred(e, EquipmentSlot.FirstPrimaryWeapon) == EquipmentSlot.FirstPrimaryWeapon,
            "loaded spare restores primary");
        spare.Compatible = false;
        check(!WeaponSupply.CanReload(e, m4), "incompatible magazine");
        m4.ChamberAmmoCount = 1;
        check(WeaponSupply.Preferred(e, EquipmentSlot.FirstPrimaryWeapon) == EquipmentSlot.FirstPrimaryWeapon,
            "preserve a chambered round");
    }
}
