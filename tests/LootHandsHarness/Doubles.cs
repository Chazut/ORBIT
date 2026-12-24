using EFT;
using EFT.InventoryLogic;
using Orbit.Entities;
namespace UnityEngine { public static class Time { public static float time; } }
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT.InventoryLogic {
 public class ItemAddress {public object Container,Owner; public object GetOwnerOrNull()=>Owner;}
 public class Item {public ItemAddress CurrentAddress=new();public string LocalizedName()=>"fixture";}
 public class Weapon:Item {public bool IsUnderBarrelDeviceActive;}
 public enum EquipmentSlot { FirstPrimaryWeapon, SecondPrimaryWeapon, Holster }
 public class ItemEventArgs { }
 public class SwapResult : Operation { }
 public class Operation {public bool Succeeded=true;public string Error=>"fixture";public Operation Value=>this;}
 public static class ItemManipulator {
  public static bool Accept=true;
  public static SwapResult Swap(Item a,object to,Item b,object from,object ic,bool simulate)=>new(){Succeeded=Accept};
  public static Operation Move(Item a,object to,object ic,bool simulate)=>new(){Succeeded=Accept};
 }
 public class Slot {public string ID="slot";public Item ContainedItem;public bool Compatible=true;public object CreateItemAddress()=>this;public bool CheckCompatibility(Item item)=>Compatible;}
}
namespace EFT {
 public enum EBotState { Active, Disposed }
 public class GameObject {public bool activeInHierarchy=true;}
 public class Player {
  public Inventory Inventory=new();public Controller InventoryController; public Player(){InventoryController=new(){Inventory=Inventory};}public object HandsController=new KnifeController();public bool Busy;
  public class KnifeController { }
  public class EmptyHandsController { }
  public class FirearmController {public Weapon Item;public bool Reloading;public bool IsInReloadOperation()=>Reloading;}
 }
 public class Inventory {public Equipment Equipment=new();}
 public class Equipment {public Dictionary<EquipmentSlot,Slot> Slots=Enum.GetValues<EquipmentSlot>().ToDictionary(x=>x,x=>new Slot());public Slot GetSlot(EquipmentSlot slot)=>Slots[slot];}
 public class Controller {public Inventory Inventory;public List<ItemEventArgs> Events=new();public IEnumerable<ItemEventArgs> SelectEvents<T>()=>Events;}
 public class BotWeaponInfo(BotOwner owner, Weapon held, EquipmentSlot slot, Action change) {public Weapon weapon=held;}
 public class Manager {public Dictionary<EquipmentSlot,BotWeaponInfo> info=new(); public BotWeaponInfo _currentWeaponInfo;public void ChangeToMode(){}public Selector Selector=new();public Reload Reload=new();public Grenades Grenades=new();}
 public class Reload {public bool Reloading;}
 public class Grenades {public bool ThrowindNow;}
 public class Medicine {public bool Using;}
 public class Shoot {public bool Shooting;}
 public class Selector {
  public bool IsWeaponReady=true,IsChanging,Accept=true,Throw;public EquipmentSlot _mainWeapon;public int Draws,Refreshes;
  public void UpdateWeaponsList(){if(Throw)throw new InvalidOperationException("fixture");Refreshes++;}
  public bool TryChangeToSlot(EquipmentSlot slot,bool main){Draws++;return Accept;}
 }
 public class BotOwner {public bool OrbitOwned=true;public Player GetPlayer=new();public Manager WeaponManager=new();public Medicine Medecine=new();public Shoot ShootData=new();public EBotState BotState;public GameObject gameObject=new();public bool Current=true;}
}
namespace Orbit.Entities {
 public class Agent {public BotOwner Bot=new();public Player Player=>Bot.GetPlayer;public bool IsActive=true,IsDormant,LootHandsPending;public int LootHandsAttempts;public float LootHandsRetryAt, LootHandsBlockedSince; public string LootHandsBlockReason;public Orbit.Looting.OrbitLootHandler LootHandler=new();public override string ToString()=>"test-bot";}
}
namespace Orbit.Core {public class BotRoster {public Agent Agent;public Agent GetAgent(BotOwner bot)=>Agent?.Bot==bot?Agent:null;}}
namespace Orbit.Looting {
 internal static class CorpseSwapPatch {
  internal static Controller Executor;
  internal static void Track(Operation result,Controller executor) {
   if (!result.Succeeded) throw new InvalidOperationException("Rejected swap registered for completion");
   Executor=executor;
  }
 }
 public class OrbitLootHandler {internal readonly LootTransactionGate Gate=new();public bool LootTaskRunning;public bool CanEnterGhost=>!Gate.Busy;}
 public static class LootActorGuard {
    public static void RequireOrbitOwned(BotOwner bot,CancellationToken ct) { RequireCurrent(bot,ct); if(!bot.OrbitOwned) throw new OperationCanceledException(); }

  public static bool IsCurrent(BotOwner b,Player p)=>b.Current&&ReferenceEquals(b.GetPlayer,p);
  public static void RequireCurrent(BotOwner b,CancellationToken ct){ct.ThrowIfCancellationRequested();if(!b.Current)throw new OperationCanceledException();}
 }
}
namespace Orbit.Systems {public static class GhostBodyTransition {public static bool Busy(Player p)=>p.Busy;}}
namespace Orbit {public static class Log {public static List<string> Messages=new();public static void Debug(string s)=>Messages.Add(s);public static void Info(string s)=>Messages.Add(s); public static void Warning(string s)=>Messages.Add(s);}}
namespace Orbit.Looting.WeaponSwap {
 public static partial class WeaponSwapper {
  public static TaskCompletionSource<bool> Native=new();
  private static string DescribeAddress(object address,BotOwner bot)=>"slot";
  private static Action NativeChangeAction(Manager manager) => manager.ChangeToMode;
  private static Task<bool> ClearHandsForSwapAsync(BotOwner bot,Item a,Item b,string nick,CancellationToken ct)
  {
   ct.ThrowIfCancellationRequested();
   if(bot.GetPlayer.HandsController is Player.FirearmController held && (held.Item == a || held.Item == b))
    throw new Exception("Test attempted to swap a held weapon");
   return Task.FromResult(true);
  }
  private static async Task<bool> RunGuardedTransactionAsync(BotOwner bot,Operation op,string label,string nick,CancellationToken ct){
   TrackSubmittedSwap(op, bot.GetPlayer.InventoryController);
   Comfort.Common.Singleton<Orbit.Core.BotRoster>.Instance.GetAgent(bot).LootHandler.Gate.Track(Native.Task);
   return await Native.Task.WaitAsync(ct);
  }
 }
}
