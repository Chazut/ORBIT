using EFT;
using EFT.InventoryLogic;
namespace EFT.InventoryLogic {public class ItemEventArgs{}
public class ItemController{public List<ItemEventArgs> ActiveEvents=new();}
public enum EquipmentSlot{FirstPrimaryWeapon,SecondPrimaryWeapon,Holster,TacticalVest,Backpack,Pockets,SecuredContainer}}
namespace EFT {
 public class Player {public Inventory Inventory=new();public InventoryController InventoryController;public Player(){InventoryController=new(){Inventory=Inventory};}public Hands HandsController;public class Hands{public object Item;public bool IsHandsProcessing()=>false;}
 public class FirearmController : Hands
 {
  public new Weapon Item { get => base.Item as Weapon; set => base.Item = value; }
  public bool IsInReloadOperation() => false;
  public bool IsInInteraction() => false;
 } }
 public class Inventory{public InventoryEquipment Equipment=new();}
 public partial class Manager {public Selector Selector=new();public object CurrentWeapon;}
 public class Selector {public InventoryLogic.EquipmentSlot _mainWeapon, LastSlot;public bool IsWeaponReady=true,IsChanging,Accept=true,Callback=true,Success=true;public int Requests;public Action OnDraw;
  public void UpdateWeaponsList(){}public bool TryChangeToSlot(InventoryLogic.EquipmentSlot slot,bool main,Action<Result> done){LastSlot=slot;Requests++;if(!Accept)return false;OnDraw?.Invoke();if(Callback)done(new(){Succeed=Success});return true;}}
 public class Result{public bool Succeed;}
 public class Data{public void CalcPower(){}}
 public class Body{public bool activeInHierarchy=true;}public partial class BotOwner{public Body gameObject=new();public bool OrbitOwned=true;public Player GetPlayer=new();public Manager WeaponManager=new();public Data AIData=new();public bool Valid=true;}
}
namespace Orbit.Helpers {
#if !SPT5
public static class Same { public static bool Ref(object a,object b)=>ReferenceEquals(a,b); }
#endif
public static class LootActorGuard {
    public static void RequireOrbitOwned(BotOwner bot,CancellationToken ct) { RequireCurrent(bot,ct); if(!bot.OrbitOwned) throw new OperationCanceledException(); }
public static void RequireCurrent(BotOwner bot,CancellationToken ct){ct.ThrowIfCancellationRequested();if(!bot.Valid)throw new OperationCanceledException();}}}
namespace Orbit {public static class Log{public static List<string> Messages=new();public static bool DebugEnabled=>true;public static void Debug(string s)=>Messages.Add(s);public static void Info(string s)=>Messages.Add(s);public static void Warning(string s)=>Messages.Add(s);}}
namespace Orbit.Looting.WeaponSwap {public static partial class WeaponSwapper {
 public static bool IsInHands(BotOwner bot,EFT.InventoryLogic.Item item)=>item!=null && Helpers.Same.Ref(bot.GetPlayer.HandsController?.Item,item);
 public static Task Finalize(BotOwner b,CancellationToken ct=default)=>FinalizeWeaponSwapAsync(b,"test",ct);public static Task<bool> Wait(BotOwner b,CancellationToken ct=default)=>WaitForIsChangingWeaponAsync(b,"test",ct);}}
