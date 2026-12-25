using EFT;
using Orbit.Systems;
using Orbit.Looting;
using UnityEngine;

int count=0;
void Check(bool value,string message){count++;if(!value)throw new Exception(message);}
var b=new BotOwner();Time.time=0;
Check(!GhostSleepReadiness.Ready(b),"new body must settle");Time.time=1;
Check(GhostSleepReadiness.Ready(b),"stable firearm can sleep");
#if SPT5
var checker=new Orbit.Patches.DormantMagazineCheckPatch();
Check(checker.TargetForTests()==typeof(Player.FirearmController).GetMethod("CheckAmmo"),"magazine check boundary");
var probe=new Player.FirearmController();
foreach(var row in new (Player owner,bool permit)[]{
    (null,true), (new Player{IsAI=false},true), (new Player{ProfileId="awake"},true),
    (new Player(),false), (new Player{ProfileId=null},true)})
{
    probe._player=row.owner;
    bool result=true;
    bool run=Orbit.Patches.DormantMagazineCheckPatch.Prefix(probe,ref result);
    Check(run==row.permit && result==row.permit,"only a sleeping bot refuses a new magazine check");
}
#endif
b.Medecine.Using=true;Time.time=2;Check(!GhostSleepReadiness.Ready(b),"medical body stays awake");
b.Medecine.Using=false;b.GetPlayer.InventoryController.Events.Add(new());Time.time=2.1f;
Check(!GhostSleepReadiness.Ready(b),"medical-to-weapon Begin event blocks sleep even on firearm controller");
b.GetPlayer.InventoryController.Events.Clear();Time.time=2.2f;
Check(!GhostSleepReadiness.Ready(b),"completion needs a settling window");
b.WeaponManager.Selector.IsChanging=true;Time.time=2.7f;
Check(!GhostSleepReadiness.Ready(b),"late weapon transition resets settling");
b.WeaponManager.Selector.IsChanging=false;Time.time=3.5f;
Check(GhostSleepReadiness.Ready(b),"settled return becomes eligible again");
foreach(var test in new (Action<bool> set,string name)[]{
#if SPT5
    (v=>((Player.FirearmController)b.GetPlayer.HandsController).CurrentOperation=v
        ? new Player.FirearmController.UtilityOperation() : new Player.FirearmController.Idling(),"weapon check"),
#endif
    (v=>b.WeaponManager.Reload.Reloading=v,"reload"),
    (v=>b.WeaponManager.Grenades.ThrowindNow=v,"grenade"),
    (v=>b.GetPlayer.InventoryController.Blocked=v,"inventory"),
    (v=>b.GetPlayer.BodyBusy=v,"body"),
    (v=>b.WeaponManager.Selector.IsWeaponReady=!v,"weapon readiness"),
    (v=>b.GetPlayer.InventoryController.Fail=v,"unavailable controller")})
{
    Time.time+=2;test.set(true);Check(!GhostSleepReadiness.Ready(b),test.name+" protects admission");
    test.set(false);Time.time+=.1f;Check(!GhostSleepReadiness.Ready(b),test.name+" settling retained");
    Time.time+=1;Check(GhostSleepReadiness.Ready(b),test.name+" recovers");
}
b.GetPlayer.HandsController=new Player.KnifeController();Check(!GhostSleepReadiness.Ready(b),"hands replacement resets wait");
Time.time+=1;Check(GhostSleepReadiness.Ready(b),"stable knife is allowed");
b.WeaponManager.Selector.IsWeaponReady=false;Time.time+=1;
Check(GhostSleepReadiness.Ready(b),"native knife callback does not restore firearm-ready flag");
b.WeaponManager.Selector.IsChanging=true;
Check(!GhostSleepReadiness.Ready(b),"knife cannot bypass a pending change");
b.WeaponManager.Selector.IsChanging=false;b.GetPlayer.BodyBusy=true;
Check(!GhostSleepReadiness.Ready(b),"knife cannot bypass physical interaction");
b.GetPlayer.BodyBusy=false;b.WeaponManager.Selector.IsWeaponReady=true;
b.GetPlayer.HandsController=new object();Time.time+=1;
Check(!GhostSleepReadiness.Ready(b),"temporary unknown hands are not frozen");
foreach(bool ghost in new[]{false,true})foreach(bool operation in new[]{false,true})
{
    var h=new OrbitLootHandler {DormantMode=ghost};h.Begin();
    h._player.InventoryController.Blocked=!operation;if(operation)h._player.InventoryController.Events.Add(new());
    bool refused=false;try{h.EnsureInventoryAvailable(h.Token);}catch(LootInventoryBusyException){refused=true;}
    Check(refused&&h.LastSessionFailed&&h.LastSessionRetryable,"busy inventory is a failed retryable session");
    Check(h.NeedsAwakeInventory==ghost,"only a sleeping body requests wake");
    var old=h.Token;h.Begin();h.CheckInventoryForSession(old);
    Check(!h.LastSessionFailed,"late old session cannot poison new outcome");
    h._player.InventoryController.Blocked=false;h._player.InventoryController.Events.Clear();h.EnsureInventoryAvailable(h.Token);
    Check(!h.LastSessionFailed,"healthy inventory proceeds");
}
foreach(var invalid in new[]{"none","changing-inventory","different-gun","different-slot","reload","interaction","inventory-event","unknown-operation","hands-changed"})
{
    var bot=new BotOwner();var player=bot.GetPlayer;var gun=new Player.FirearmController();player.HandsController=gun;
    bot.WeaponManager.CurrentWeapon=gun.Item;bot.WeaponManager.ShootController=gun;player.Inventory.Equipment.Slot.ContainedItem=gun.Item;
    bot.WeaponManager.Selector.IsChanging=true;Time.time=100;
    Check(!GhostSleepReadiness.Ready(bot),"stale selector first requires continuous confirmation");
    switch(invalid)
    {
        case "changing-inventory":player.BodyBusy=true;break;
        case "different-gun":bot.WeaponManager.CurrentWeapon=new();break;
        case "different-slot":player.Inventory.Equipment.Slot.ContainedItem=new();break;
        case "reload":gun.Reloading=true;break;
        case "interaction":player.BodyBusy=true;break;
        case "inventory-event":player.InventoryController.Events.Add(new());break;
        case "unknown-operation":gun.CurrentOperation=new();break;
        case "hands-changed":var next=new Player.FirearmController();player.HandsController=next;bot.WeaponManager.CurrentWeapon=next.Item;bot.WeaponManager.ShootController=next;player.Inventory.Equipment.Slot.ContainedItem=next.Item;break;
    }
    Time.time=103.1f;Check(!GhostSleepReadiness.Ready(bot),"recovery never bypasses final settling: "+invalid);
    Check(bot.WeaponManager.Selector.IsChanging==(invalid!="none"),"only a continuously settled matching gun clears stale flag: "+invalid);
    if(invalid=="none"){Time.time=104;Check(GhostSleepReadiness.Ready(bot),"confirmed stale selector can finally enter Ghost");}
}
Console.WriteLine($"Ghost inventory: {count} checks passed (production admission and inventory guards).");

namespace UnityEngine {public static class Time {public static float time;}}
namespace EFT.InventoryLogic {public class ItemController { public List<ItemEventArgs> ActiveEvents=new(); } public class ItemEventArgs {}}
namespace EFT
{
    public class Inventory : InventoryLogic.ItemController
    {
        public bool Blocked,Fail;
        public List<InventoryLogic.ItemEventArgs> Events=>ActiveEvents;
        public bool IsInventoryBlocked(){if(Fail)throw new Exception();return Blocked;}
        public IEnumerable<T> SelectEvents<T>()=>Events.Cast<T>();
        public Equipment Equipment=new();
    }
    public class Equipment {public Slot Slot=new();public Slot GetSlot(int slot)=>Slot;}
    public class Slot {public object ContainedItem=new();}
    public class Player
    {
        public string ProfileId="bot";public bool BodyBusy,IsAI=true;
        public object HandsController=new FirearmController();public Inventory InventoryController=new(),Inventory=new();
        public class FirearmController
        {
            public object Item=new(),CurrentOperation=new Idling();
            public object CurrentHandsOperation=>CurrentOperation;
            public Player _player;
            public bool CheckAmmo()=>true;
            public bool Reloading;
            public bool IsInReloadOperation()=>Reloading;
            public class Idling{}
            public class UtilityOperation : Idling{}
        }
        public class KnifeController {} public class EmptyHandsController {}
    }
    public class BotOwner {public Player GetPlayer=new();public Medicine Medecine=new();public WeaponManager WeaponManager=new();}
    public class Medicine {public bool Using;}
    public class WeaponManager {public Selector Selector=new();public Reload Reload=new();public Grenades Grenades=new();public bool IsReady=true;public object ShootController=new(),CurrentWeapon=new();}
    public class Selector {public bool IsChanging,IsWeaponReady=true;public int EquipmentSlot;}
    public class Reload {public bool Reloading;}
    public class Grenades {public bool ThrowindNow;}
}
namespace Orbit.Systems
{
    public static class DormancySystem {public static bool IsDormantProfile(string id)=>id=="bot";}
    public static class GhostBodyTransition {public static bool Busy(Player p)=>p.BodyBusy;}
    public static class Log {public static void Info(string s){}}
}
namespace Orbit.Helpers {public static class PerformanceJournal {public static void Event(string kind,string profileId=null,string detail=null){}}}
namespace Orbit.Looting
{
    public partial class OrbitLootHandler
    {
        public Player _player=new();private CancellationTokenSource session;
        public bool LootTaskRunning,LastSessionFailed,LastSessionRetryable,DormantMode,NeedsAwakeInventory;
        public CancellationToken Token=>session.Token;
        public void Begin(){session?.Cancel();session=new();LootTaskRunning=true;LastSessionFailed=LastSessionRetryable=false;}
        private bool OwnsSession(CancellationToken ct)=>ct==Token;
        private void CheckSession(CancellationToken ct){ct.ThrowIfCancellationRequested();if(!OwnsSession(ct))throw new OperationCanceledException();}
    }
}
