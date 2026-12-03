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
Console.WriteLine($"PASS {checks} production weapon finalization checks");
