using EFT;
namespace EFT.InventoryLogic {public class Weapon{}public enum EquipmentSlot{Main,Second}}
namespace EFT {
 public class Player {public Inventory Inventory=new();public Control InventoryController=new();public Hands HandsController;public class Hands{public object Item;}public class FirearmController:Hands{} }
 public class Control{public bool IsChangingWeapon;}
 public class Inventory{public Equipment Equipment=new();}
 public class Equipment{public Slot Main=new();public Slot GetSlot(InventoryLogic.EquipmentSlot slot)=>Main;}
 public class Slot{public object ContainedItem;}
 public class Manager {public Selector Selector=new();public object CurrentWeapon;}
 public class Selector {public InventoryLogic.EquipmentSlot _mainWeapon;public bool IsWeaponReady=true,IsChanging,Accept=true,Callback=true,Success=true;public int Requests;public Action OnDraw;
  public void UpdateWeaponsList(){}public bool TryChangeToSlot(InventoryLogic.EquipmentSlot slot,bool main,Action<Result> done){Requests++;if(!Accept)return false;OnDraw?.Invoke();if(Callback)done(new(){Succeed=Success});return true;}}
 public class Result{public bool Succeed;}
 public class Data{public void CalcPower(){}}
 public class BotOwner{public bool OrbitOwned=true;public Player GetPlayer=new();public Manager WeaponManager=new();public Data AIData=new();public bool Valid=true;}
}
namespace Orbit.Helpers {public static class LootActorGuard {
    public static void RequireOrbitOwned(BotOwner bot,CancellationToken ct) { RequireCurrent(bot,ct); if(!bot.OrbitOwned) throw new OperationCanceledException(); }
public static void RequireCurrent(BotOwner bot,CancellationToken ct){ct.ThrowIfCancellationRequested();if(!bot.Valid)throw new OperationCanceledException();}}}
namespace Orbit {public static class Log{public static List<string> Messages=new();public static void Debug(string s)=>Messages.Add(s);public static void Warning(string s)=>Messages.Add(s);}}
namespace Orbit.Looting.WeaponSwap {public static partial class WeaponSwapper {public static Task Finalize(BotOwner b,CancellationToken ct=default)=>FinalizeWeaponSwapAsync(b,"test",ct);public static Task<bool> Wait(BotOwner b,CancellationToken ct=default)=>WaitForIsChangingWeaponAsync(b,"test",ct);}}
