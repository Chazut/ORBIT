using BepInEx.Bootstrap;
using EFT.InventoryLogic;
using Orbit.Looting;
using PackNStrap.Core.Items;

int checks=0;
void Check(bool value,string reason){checks++;if(!value)throw new Exception(reason);}
var builder=new QueueBuilder();var corpse=new Corpse();LootWorkBudget.Reset(true);
(List<(int revealMs, EquipmentSlot slot, QueueBuilder.DrainEntry entry)> queue,List<(string path,Weapon weapon)> weapons) Build(Corpse body) {
 var job=builder.Build(body);
 for(int i=0;i<500&&!job.IsCompleted;i++){UnityEngine.Time.frameCount++;LootWorkBudget.Pump();}
 Check(job.IsCompleted,"paced corpse queue terminates");return job.GetAwaiter().GetResult();
}
var belt=new CustomBeltItemClass {Name="belt"};
corpse.Item.Set(EquipmentSlot.ArmBand,belt);
Check(PackNStrapCompat.CorpseBelt(corpse.Item)==null,"absent plugin does not add a slot");
Check(Build(corpse).queue.Count==0,"absent plugin skips belt");
Chainloader.PluginInfos.Add("com.wtt.packnstrap",new());
Check(PackNStrapCompat.CorpseBelt(corpse.Item)==belt,"installed mod belt recognized");
Check(Build(corpse).queue.Count==0,"empty belt not stolen");
corpse.Item.Set(EquipmentSlot.ArmBand,new Item{Name="armband"});
Check(PackNStrapCompat.CorpseBelt(corpse.Item)==null&&Build(corpse).queue.Count==0,"ordinary armband unchanged");
corpse.Item.Set(EquipmentSlot.ArmBand,new CompoundItem{Name="unrelated container"});
Check(PackNStrapCompat.CorpseBelt(corpse.Item)==null,"unrelated containers are not treated as mod belts");
corpse.Item.Set(EquipmentSlot.ArmBand,belt);
var cash=new Item{Name="cash"};var med=new Item{Name="med"};var pouch=new CompoundItem{Name="pouch",Grids=[new(){Items=[cash,med]}]};
var weapon=new Weapon{Name="nested weapon"};var mod=new Mod{Name="optic",RaidModdable=true};
weapon.Slots=[new(){ContainedItem=mod}];mod.CurrentAddress=new(){Container=new(){ParentItem=weapon}};
belt.Grids=[new(){Items=[pouch,weapon]}];
var world = new EFT.GameWorld();
Comfort.Common.Singleton<EFT.GameWorld>.Instance = world;
var owner = new CorpseItemController { KilledProfileID="fixture", RootItem=corpse.Item };
corpse.Item.Owner = owner;
var player = new EFT.Player();
world.Players.Add(owner.KilledProfileID, player);
Check(Build(corpse).queue.Count == 0, "human player belt contents protected by default");
Orbit.Helpers.ServerConfig.Loot.LootPlayerBeltContents=true;
Check(Build(corpse).queue.Count == 3, "explicit player belt setting allows searching contents");
Orbit.Helpers.ServerConfig.Loot.LootPlayerBeltContents=false;
player.IsAI=true;
var result=Build(corpse);
Check(result.queue.Select(x=>x.entry.Item).SequenceEqual(new Item[]{cash,med,pouch}),"pouch children searched before pouch; belt and weapon excluded");
Check(result.queue.All(x=>x.slot==EquipmentSlot.ArmBand&&x.entry.Path.StartsWith("Belt/")),"belt path and search track retained");
Check(result.queue[0].revealMs==1500&&result.queue[1].revealMs==1900,"normal progressive search delay");
Check(result.weapons.Single().weapon==weapon,"nested weapon deferred to weapon pipeline with optic intact");
var inherited=new DerivedBelt();corpse.Item.Set(EquipmentSlot.ArmBand,inherited);
Check(PackNStrapCompat.CorpseBelt(corpse.Item)==inherited,"derived belt compatible without assembly lookup");
foreach(var side in new[]{EPlayerSide.Bear,EPlayerSide.Usec,EPlayerSide.Savage}) {
 corpse.Side=side;corpse.Item.Set(EquipmentSlot.ArmBand,belt);
 Check(Build(corpse).queue.Count==3,"all corpse sides search belt contents");
}
Console.WriteLine($"PASS {checks} optional belt and production corpse queue checks");

class DerivedBelt:CustomBeltItemClass { }
namespace BepInEx.Bootstrap { public static class Chainloader { public static Dictionary<string,object> PluginInfos=new(); } }
namespace UnityEngine { public static class Time {public static int frameCount;} public static class Random { public static float value=>0; } }
namespace Orbit { public static class Log { public static void Debug(string s){} public static void Info(string s){} public static void Warning(string s){} } }
namespace EFT.InventoryLogic {
 public enum EPlayerSide {Bear,Usec,Savage}
 public enum EquipmentSlot {FirstPrimaryWeapon,SecondPrimaryWeapon,Holster,Headwear,Earpiece,FaceCover,Eyewear,ArmorVest,TacticalVest,Backpack,Pockets,Dogtag,Scabbard,ArmBand}
 public class Item {public CorpseItemController Owner; public bool IsChildOf(Item ancestor) { for(var parent=CurrentAddress?.Container?.ParentItem; parent!=null; parent=parent.CurrentAddress?.Container?.ParentItem) if(ReferenceEquals(parent,ancestor)) return true; return false; } public string Id=Guid.NewGuid().ToString(),Name; public Address CurrentAddress;public string LocalizedName()=>Name; }
 public class Address {public Container Container;}
 public class Container {public Item ParentItem;}
 public class CompoundItem:Item {public Slot[] Slots=[];public Grid[] Grids=[];}
 public class Weapon:CompoundItem { }
 public class Mod:CompoundItem {public bool RaidModdable;}
 public class Slot {public Item ContainedItem; public bool Locked;}
 public class Grid {public List<Item> Items=[];}
 public class InventoryEquipment:CompoundItem {Dictionary<EquipmentSlot,Slot> slots=new();public Slot GetSlot(EquipmentSlot kind)=>slots.GetValueOrDefault(kind);public void Set(EquipmentSlot kind,Item item)=>slots[kind]=new(){ContainedItem=item};}
 public class Corpse {public InventoryEquipment Item=new();public EPlayerSide Side=EPlayerSide.Usec; public string name="body";}
}
namespace PackNStrap.Core.Items {public class CustomBeltItemClass:CompoundItem{}}

namespace Orbit.Helpers {public enum TransitionPhase{LootPrepare}public static class TransitionPerformance {public static IDisposable Measure(TransitionPhase phase)=>new Scope();class Scope:IDisposable{public void Dispose(){}}}}

namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT
{
    public class Player { public bool IsAI; }
    public class GameWorld { public Dictionary<string,Player> Players=new(); public Player GetEverExistedPlayerByProfileId(string id)=>Players.GetValueOrDefault(id); }
}
namespace EFT.InventoryLogic
{
    public class CorpseItemController { public string KilledProfileID; public Item RootItem; }
    public interface IOperationResult { }
    public interface IItemOperationResult : IOperationResult { Item Item { get; } }
    public class SwapResult : IOperationResult { public Item Item, Item2; }
}
namespace Orbit.Helpers { public static class ServerConfig { public static LootConfig Loot=new(); } public class LootConfig { public bool LootPlayerBeltContents; } }

namespace Orbit.Looting { internal static class CorpseSwapPatch { internal static void Reset() { } } }
