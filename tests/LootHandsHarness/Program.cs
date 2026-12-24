using EFT;
using EFT.InventoryLogic;
using Orbit.Entities;
using Orbit.Systems;
using Orbit.Looting.WeaponSwap;
using Comfort.Common;
using Orbit.Core;
using UnityEngine;

int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
Agent Setup(){Time.time=0;ItemManipulator.Accept=true;WeaponSwapper.Native=new();var a=new Agent();Singleton<BotRoster>.Instance=new(){Agent=a};a.Player.Inventory.Equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon).ContainedItem=new Weapon();return a;}
void Tick(Agent a,float t){Time.time=t;LootHandsRecovery.Tick(a);}
foreach(bool swap in new[]{true,false}) {
 var a=Setup();a.LootHandler.LootTaskRunning=true;using var ct=new CancellationTokenSource();
 Task<bool> task=swap?WeaponSwapper.SwapInPlaceAsync(a.Bot,new Weapon(),new Weapon(),"case",ct.Token):WeaponSwapper.MoveIntoSlotAsync(a.Bot,new Weapon(),new Slot(),"case",ct.Token);
 Check(a.LootHandsPending,"weapon mutation queues recovery BEFORE cancellable native transaction");
 if(swap) Check(Orbit.Looting.CorpseSwapPatch.Executor==a.Player.InventoryController,"corpse swap records its executor before the native transaction");
 ct.Cancel();try{await task;throw new Exception("waiter not cancelled");}catch(OperationCanceledException){}
 a.LootHandler.LootTaskRunning=false;Tick(a,1);Check(a.Bot.WeaponManager.Selector.Draws==0,"cancelled waiter cannot draw over pending native operation");
 WeaponSwapper.Native.SetResult(true);Tick(a,2);Check(a.Bot.WeaponManager.Selector.Draws==1&&a.LootHandsPending,"combat takeover still permits safe knife recovery, acknowledgement not completion");
 a.Player.HandsController=new Player.FirearmController{Item=(Weapon)a.Player.Inventory.Equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon).ContainedItem};Tick(a,7);
 Check(!a.LootHandsPending&&a.Bot.WeaponManager.Selector.Draws==1,"actual owned firearm confirms recovery");
}
foreach(bool swap in new[]{true,false}) {
 var a=Setup();ItemManipulator.Accept=false;
 var ok=swap?await WeaponSwapper.SwapInPlaceAsync(a.Bot,new Weapon(),new Weapon(),"case",default):await WeaponSwapper.MoveIntoSlotAsync(a.Bot,new Weapon(),new Slot(),"case",default);
 Check(!ok&&!a.LootHandsPending,"rejected simulated operation never queues recovery");
 a=Setup();WeaponSwapper.Native.SetResult(true);
 if(swap)await WeaponSwapper.SwapInPlaceAsync(a.Bot,new Item(),new Item(),"gear",default);else await WeaponSwapper.MoveIntoSlotAsync(a.Bot,new Item(),new Slot(),"gear",default);
 Check(!a.LootHandsPending,"unrelated gear transaction does not claim hands");
}
foreach(var guard in new Action<Agent>[] {
 a=>a.IsDormant=true,a=>a.Bot.Current=false,a=>a.Bot.BotState=EBotState.Disposed,a=>a.Bot.gameObject.activeInHierarchy=false,
 a=>a.LootHandler.LootTaskRunning=true,a=>a.Player.Busy=true,a=>a.Bot.Medecine.Using=true,a=>a.Bot.WeaponManager.Reload.Reloading=true,
 a=>a.Bot.WeaponManager.Grenades.ThrowindNow=true,a=>{a.Bot.ShootData.Shooting=true;a.Player.HandsController=new Player.FirearmController{Item=new Weapon()};},a=>a.Player.InventoryController.Events.Add(new()),
 a=>a.Bot.WeaponManager.Selector.IsChanging=true,a=>a.Bot.WeaponManager.Selector.IsWeaponReady=false,a=>a.Player.HandsController=new object(),
 a=>a.Player.HandsController=new Player.FirearmController{Item=new Weapon(),Reloading=true},
 a=>a.Player.HandsController=new Player.FirearmController{Item=new Weapon{IsUnderBarrelDeviceActive=true}}
}) {var a=Setup();LootHandsRecovery.Queue(a);guard(a);Tick(a,1);Check(a.Bot.WeaponManager.Selector.Draws==0,"native/identity/ghost ownership protected");}
foreach(var slot in Enum.GetValues<EquipmentSlot>()) {
 var a=Setup();var gun=new Weapon();a.Player.Inventory.Equipment.GetSlot(slot).ContainedItem=gun;a.Player.HandsController=new Player.FirearmController{Item=gun};
 LootHandsRecovery.Queue(a);Tick(a,1);Check(!a.LootHandsPending&&a.Bot.WeaponManager.Selector.Draws==0,"valid held primary/secondary/pistol never replaced");
 a.Player.HandsController=new Player.KnifeController();LootHandsRecovery.Queue(a);Tick(a,2);Check(a.Bot.WeaponManager.Selector.Draws==1,"new mutation after confirmation has a new recovery");
}
foreach(bool accept in new[]{true,false}) {var a=Setup();a.Bot.WeaponManager.Selector.Accept=accept;LootHandsRecovery.Queue(a);for(int t=0;t<=25;t++)Tick(a,t);Check(a.Bot.WeaponManager.Selector.Draws==3&&!a.LootHandsPending,"unconfirmed requests bounded even when accepted");}
{var a=Setup();a.Player.Inventory.Equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon).ContainedItem=null;LootHandsRecovery.Queue(a);Tick(a,0);Check(!a.LootHandsPending&&a.Bot.WeaponManager.Selector.Draws==0,"no invented weapon when inventory empty");}
{var a=Setup();a.Bot.WeaponManager.Selector.Throw=true;LootHandsRecovery.Queue(a);for(int t=0;t<=25;t++)Tick(a,t);Check(!a.LootHandsPending&&a.LootHandsAttempts==3,"exceptions bounded too");}
{var a=Setup();Tick(a,1);Check(a.Bot.WeaponManager.Selector.Draws==0,"arbitrary native melee never claimed without own loot mutation");}
{var a=Setup();a.Player.HandsController=new Player.EmptyHandsController();LootHandsRecovery.Queue(a);Tick(a,1);Check(a.Bot.WeaponManager.Selector.Draws==1,"empty hands after own weapon mutation also recovered");}
{var a=Setup();a.Bot.ShootData.Shooting=true;LootHandsRecovery.Queue(a);Tick(a,1);Check(a.Bot.WeaponManager.Selector.Draws==1,"shoot intent without a firearm cannot strand an interrupted loot swap");}
Console.WriteLine($"PASS {checks} production loot hand recovery and cancellation checks");
