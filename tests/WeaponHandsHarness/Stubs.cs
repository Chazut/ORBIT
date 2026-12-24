using EFT;
namespace EFT.InventoryLogic {public class Item{}public class Weapon:Item{}public class ItemEventArgs{}
public class ItemController{public List<ItemEventArgs> ActiveEvents=new();}
public enum EquipmentSlot{FirstPrimaryWeapon,SecondPrimaryWeapon,Holster}}
namespace EFT {
 public class Player {public Inventory Inventory=new();public Control InventoryController=new();public Hands HandsController;public class Hands{public object Item;}public class FirearmController:Hands{} }
 public class Control:InventoryLogic.ItemController{public bool IsChangingWeapon;}
 public class Inventory{public Equipment Equipment=new();}
 public class Equipment{public Slot Main=new(),Second=new(),Holster=new();
 public Slot GetSlot(InventoryLogic.EquipmentSlot slot)=>slot switch {
  InventoryLogic.EquipmentSlot.Holster=>Holster,InventoryLogic.EquipmentSlot.SecondPrimaryWeapon=>Second,_=>Main};}
 public class Slot{public object ContainedItem;}
 public class Manager {public Selector Selector=new();public object CurrentWeapon;}
 public class Selector {public InventoryLogic.EquipmentSlot _mainWeapon, LastSlot;public bool IsWeaponReady=true,IsChanging,Accept=true,Callback=true,Success=true;public int Requests;public Action OnDraw;
  public void UpdateWeaponsList(){}public bool TryChangeToSlot(InventoryLogic.EquipmentSlot slot,bool main,Action<Result> done){LastSlot=slot;Requests++;if(!Accept)return false;OnDraw?.Invoke();if(Callback)done(new(){Succeed=Success});return true;}}
 public class Result{public bool Succeed;}
 public class Data{public void CalcPower(){}}
 public class Body{public bool activeInHierarchy=true;}public class BotOwner{public Body gameObject=new();public bool OrbitOwned=true;public Player GetPlayer=new();public Manager WeaponManager=new();public Data AIData=new();public bool Valid=true;}
}
namespace Orbit.Helpers {public static class LootActorGuard {
    public static void RequireOrbitOwned(BotOwner bot,CancellationToken ct) { RequireCurrent(bot,ct); if(!bot.OrbitOwned) throw new OperationCanceledException(); }
public static void RequireCurrent(BotOwner bot,CancellationToken ct){ct.ThrowIfCancellationRequested();if(!bot.Valid)throw new OperationCanceledException();}}}
namespace Orbit {public static class Log{public static List<string> Messages=new();public static void Debug(string s)=>Messages.Add(s);public static void Info(string s)=>Messages.Add(s);public static void Warning(string s)=>Messages.Add(s);}}
namespace Orbit.Looting.WeaponSwap {public static partial class WeaponSwapper {
 public static bool IsInHands(BotOwner bot,EFT.InventoryLogic.Item item)=>item!=null && Helpers.Same.Ref(bot.GetPlayer.HandsController?.Item,item);
 public static Task Finalize(BotOwner b,CancellationToken ct=default)=>FinalizeWeaponSwapAsync(b,"test",ct);public static Task<bool> Wait(BotOwner b,CancellationToken ct=default)=>WaitForIsChangingWeaponAsync(b,"test",ct);}}
