using EFT.InventoryLogic;
using Orbit.Entities;

namespace Comfort.Common { static class Singleton<T> { public static T Instance; } }
namespace Orbit.Core { class BotRoster(Agent first) { public Agent GetAgent(Bot bot) => first; } }
namespace Orbit.Entities
{
    class Agent(int id, int threshold)
    {
        public int Id => id;
        public float Threshold => threshold;
        public Bot Bot = new();
        public Squad Squad;
        public bool IsDormant => false;
    }
    class Squad { public List<Agent> Members = []; }
    class Bot
    {
        public bool IsDead, Upgrade;
        public Bot GetPlayer => this;
        public InventoryController InventoryController = new();
    }
}
namespace EFT.InventoryLogic
{
    enum EquipmentSlot { ArmorVest, Headwear, TacticalVest, Backpack, Earpiece, FirstPrimaryWeapon, SecondPrimaryWeapon, Holster }
    class Item { public object Owner, CurrentAddress = new(); public bool Bypass; public float Price; }
    class InventoryController
    {
        public bool Full, NeedsMedicine;
        public InventoryController Inventory => this;
        public InventoryController Equipment => this;
        public InventoryController GetSlot(EquipmentSlot slot) => null;
        public Item ContainedItem => null;
    }
    class Meds : Item;
    class Weapon : Item { public string AmmoCaliber => ""; public object GetMagazineSlot() => null; }
    class Magazine : Item;
    class Ammo : Item { public string Caliber => ""; }
}
namespace Orbit.Tasks.Actions
{
    static class LootContainerAction { public static float GetOrResolveAgentMiniLootThreshold(Agent member) => member.Threshold; }
}
namespace Orbit.Looting
{
    static class LootWorkBudget { public static Task Checkpoint(CancellationToken ct) => Task.CompletedTask; }
    static class ItemPriceLookup { public static float GetPricePerSlot(Item i) => i.Price; }
    class MedicalLootReserve
    {
        public string Needed(InventoryController inv, Meds med, out bool usable)
        { usable = true; return inv.NeedsMedicine ? "low" : null; }
    }
    record RaidLootPlacement(bool Succeeded)
    {
        public static RaidLootPlacement Find(Item item, InventoryController inventory) => new(!inventory.Full);
    }
}
namespace Orbit.Looting.WeaponSwap
{
    class Swap { public static Verdict WouldSwap(Bot bot, Item item, params object[] args) => new(bot.Upgrade); }
    record Verdict(bool WouldSwap);
    class WeaponSwapper : Swap;
    class BackpackSwapper : Swap;
    class HeadsetSwapper : Swap;
    class ArmorSwapper : Swap;
    class RigSwapper : Swap;
    static class MagazineCompatibility { public static bool Fits(Weapon w, Magazine m) => false; }
}
