using EFT.InventoryLogic;
using Orbit.Looting.WeaponSwap;

int checks=0;
void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
var m4=new Weapon{AmmoCaliber="556"};
var wrong=new Magazine{Count=10,NextCaliber="300"};
var probe=new LootProbe();probe.Weapons.Add(m4);
Check(!MagazineCompatibility.Fits(m4,wrong),".300 PMAG cannot feed M4 despite fitting its slot");
Check(!probe.Fits(wrong),"actual loot bypass refuses wrong loaded magazine");
wrong.NextCaliber="556";
Check(probe.Fits(wrong),"compatible feed bypasses loot value gate");
wrong.NextCaliber="300";wrong.Count=0;
Check(probe.Fits(wrong),"empty compatible magazines remain useful");
wrong.Count=10;probe.Weapons.Add(new Weapon{AmmoCaliber="300"});
Check(probe.Fits(wrong),"magazine usable by secondary is still collected");
wrong.BodyFits=false;
Check(!probe.Fits(wrong),"matching caliber does not bypass physical magazine mismatch");
Check(probe.Fits(new Ammo{Caliber="556"}),"loose matching ammunition unchanged");
Check(!probe.Fits(new Ammo{Caliber="9mm"}),"unrelated ammo does not bypass value gate");
probe.Weapons.Clear();Check(!probe.Fits(new Magazine()),"no weapon means no ammo bypass");
var goodSpare = new Magazine{Count=6};
var badSpare = new Magazine{Count=30,NextCaliber="300"};
var corpse = new Item();
corpse.Contents.AddRange(new Item[]{badSpare, goodSpare});
Check(ReserveProbe.WantedItems(m4,corpse,new(),out _).SequenceEqual(new[]{goodSpare}),"reserve chooses the smaller usable magazine");
Check(ReserveProbe.WantedItems(m4,corpse,new(){badSpare},out _).SequenceEqual(new[]{goodSpare}),"wrong-caliber spare does not suppress looting");
Check(ReserveProbe.WantedItems(m4,corpse,new(){goodSpare},out _).Count==0,"owned compatible spare is sufficient");
corpse.Contents.Remove(goodSpare);
var loose = new Ammo{Parent=new Address{Container=new Grid()}};
corpse.Contents.Add(loose);
Check(ReserveProbe.WantedItems(m4,corpse,new(),out _).SequenceEqual(new[]{loose}),"incompatible magazines preserve the loose-round fallback");
corpse.Contents.Add(new Magazine{Broken=true});
Check(ReserveProbe.WantedItems(m4,corpse,new(),out _).SequenceEqual(new[]{loose}),"invalid item filter preserves other candidates");
Console.WriteLine($"Magazine compatibility: {checks} production checks passed (native API doubles).");

partial class LootProbe {
    internal readonly List<Weapon> Weapons=new();
    private List<Weapon> _postSwapWeapons=>Weapons;
    internal bool Fits(Item item)=>FitsPostSwapWeapon(item,out _);
}
namespace EFT.InventoryLogic {
    class Container { public Item ParentItem; }
    class Grid : Container {}
    class Address { public Container Container; }
    class Item { public Address Parent; public Address CurrentAddress => Parent; public readonly List<Item> Contents = new(); public string LocalizedName()=>GetType().Name; }
    class WeaponScorer { public static IEnumerable<Item> Walk(Item root) => root.Contents; }
    class Ammo:Item { public string Caliber="556"; public int PenetrationPower, StackObjectsCount=30; }
    class Magazine:Item {
        public int Count=10; public string NextCaliber="556"; public bool BodyFits=true, RaidModdable=true, Broken; public int MaxCount=30;
        // Mirrors EFT Magazine.IsAmmoCompatible: empty or a compatible next cartridge.
        public bool IsAmmoCompatible(Slot[] chambers)=>Count==0||chambers.Length==0||chambers.Any(c=>c.Caliber==NextCaliber);
    }
    class Slot { public string Caliber; public bool CheckCompatibility(Magazine mag)=>mag.Broken ? throw new InvalidOperationException() : mag.BodyFits; }
    class Weapon : Item { public Magazine GetCurrentMagazine()=>null; public string AmmoCaliber; public Slot[] Chambers=>new[]{new Slot{Caliber=AmmoCaliber}};public Slot GetMagazineSlot()=>new(); }
}
