using EFT;
using EFT.InventoryLogic;
using Orbit;
using Orbit.Looting.WeaponSwap;
int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
BotOwner Bot(bool held=true){var b=new BotOwner();var main=new Weapon();b.GetPlayer.Inventory.Equipment.Main.ContainedItem=main;b.GetPlayer.HandsController=new Player.FirearmController{Item=held?main:new Weapon()};b.WeaponManager.CurrentWeapon=b.GetPlayer.HandsController.Item;return b;}
{
 var b=Bot();await WeaponSwapper.Finalize(b);Check(b.WeaponManager.Selector.Requests==0,"secondary loot cannot redraw held main");Check(Log.Messages.Last().Contains("redraw skipped"),"idempotent result recorded");
}
{
 var b=Bot(false);b.WeaponManager.Selector.OnDraw=()=>{b.GetPlayer.HandsController.Item=b.GetPlayer.Inventory.Equipment.Main.ContainedItem;b.WeaponManager.CurrentWeapon=b.GetPlayer.HandsController.Item;};
 await WeaponSwapper.Finalize(b);Check(b.WeaponManager.Selector.Requests==1&&Log.Messages.Last().Contains("ready confirmed"),"real callback and observed main agree");
}
foreach(bool refused in new[]{true,false}){
 var b=Bot(false);b.WeaponManager.Selector.Accept=!refused;b.WeaponManager.Selector.Success=false;
 await WeaponSwapper.Finalize(b);Check(Log.Messages.Last().Contains("unconfirmed"),"refusal or failed callback never claims success");
}
{
 var b=Bot(false);b.WeaponManager.Selector.Callback=false;await WeaponSwapper.Finalize(b);Check(Log.Messages.Last().Contains("unconfirmed"),"acknowledgement without callback is not success");
}
{
 var b=Bot();b.WeaponManager.Selector.IsChanging=true;Check(!await WeaponSwapper.Wait(b),"selector pending blocks subsequent operation even if inventory flag cleared");
}
{
 var b=Bot();var ct=new CancellationToken(true);bool cancelled=false;try{await WeaponSwapper.Finalize(b,ct);}catch(OperationCanceledException){cancelled=true;}Check(cancelled&&b.WeaponManager.Selector.Requests==0,"cancelled loot cannot touch hands");
}
#if SPT5
{
    var b = Bot();
    var main = (Weapon)b.GetPlayer.HandsController.Item;
    var second = new Weapon();
    var equipment = b.GetPlayer.Inventory.Equipment;
    equipment.Second.ContainedItem = second;
    var selector = b.WeaponManager.Selector;
    Check(!await WeaponSwapper.ClearHandsForSwapAsync(b, main, second, "test", default)
        && selector.Requests == 0, "no swap when both guns are involved and there is no fallback");
    var pistol = new Weapon();
    equipment.Holster.ContainedItem = pistol;
    b.gameObject.activeInHierarchy = false;
    BotOwner wake = null;
    WeaponSwapper.AskWakeRedraw = owner => wake = owner;
    Check(!await WeaponSwapper.ClearHandsForSwapAsync(b, main, second, "test", default)
        && selector.Requests == 0 && wake == b, "a sleeping bot defers the draw to wake");
    WeaponSwapper.AskWakeRedraw = null;
    b.gameObject.activeInHierarchy = true;
    selector.OnDraw = () => b.GetPlayer.HandsController.Item = pistol;
    Check(await WeaponSwapper.ClearHandsForSwapAsync(b, main, second, "test", default)
        && selector.Requests == 1 && selector.LastSlot == EquipmentSlot.Holster,
        "an awake bot draws a third gun before moving the held one");
    Check(await WeaponSwapper.ClearHandsForSwapAsync(b, main, second, "test", default)
        && selector.Requests == 1, "an unrelated held gun does not trigger a second draw");
}
#endif
await CarryAndSupply.Run(Check);
#if SPT5
PatrolChecks.Run(Check);
#endif
Console.WriteLine($"PASS {checks} production weapon finalization checks");
