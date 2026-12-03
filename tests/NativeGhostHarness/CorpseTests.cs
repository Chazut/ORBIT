using EFT;using EFT.InventoryLogic;using Orbit.Systems;using UnityEngine;
internal static class CorpseTests {
 internal static void Run(Action<bool,string> check,Func<NativeGhostSystem> reset) {
  BotOwner Bot(EDeadBodyWorkWay mode=EDeadBodyWorkWay.SimpleLook,float distance=20){
   var b=new BotOwner();b.Brain.LastDecision=BotLogicDecision.deadBody;b.Brain.Agent._strategy=new BaseBrain{_owner=b};b.Profile.Info.Settings.Role=(WildSpawnType)17;
   b.Settings.FileSettings.Mind.HOW_WORK_OVER_DEAD_BODY=(int)mode;b.BotsGroup=new();b.DeadBodyWork=new(b);b.DeadBodyWork.Seed(new(){Position=new(distance,0,0)});return b;
  }
  void Sleep(NativeGhostSystem s,BotOwner b){check(s.CanSleep(b),"native corpse admission: "+NativeGhostCorpse.BodyReason(b)+" "+string.Join(" | ",Log.Messages.TakeLast(3)));s.Add(b);b.gameObject.activeSelf=false;}
  void Tick(NativeGhostSystem s,BotOwner b){Time.deltaTime=.3f;Time.time+=Time.deltaTime;Time.frameCount++;NativeGhostSystem.ScheduleBrain(b.Brain.Agent,out var skip);if(!skip){AICoreActionResult<BotLogicDecision,CoreActionResultParams>? r=new(BotLogicDecision.deadBody,"test");NativeGhostSystem.GuardDecision(b.Brain.Agent._strategy,ref r);if(r.HasValue)b.DeadBodyWork.ManualUpdate();}s.Move(b);}
  check(!NativeGhostPolicy.Supports("deadBody",null,false,false),"corpse is not an unconditional whitelist");
  foreach(var mode in new[]{EDeadBodyWorkWay.SimpleLook,EDeadBodyWorkWay.UseSurgicalKit}){
   var s=reset();var b=Bot(mode);Sleep(s,b);for(int i=0;i<200;i++)Tick(s,b);
   check(s.WakeReason(b)==null,"Sanitar corpse approach/inspection stays Ghost without surgical equipment");
   check(b.Position.x>18,"native corpse route actually moves the body: "+b.Position+" "+string.Join(" | ",Log.Messages.TakeLast(6)));
   check(b.DeadBodyWork.IsStaying&&!b.DeadBodyWork.IsLooking,"native wait reaches completion");
   b.DeadBodyWork.UpdateCheck();check(!b.DeadBodyWork.ShallUse,"native completion releases corpse reservation");
  }
  {
   var s=reset();var b=Bot(EDeadBodyWorkWay.SimpleLook,0);Sleep(s,b);b.DeadBodyWork.Seed(new(){Position=new(0,5,0)});Tick(s,b);
   check(!b.DeadBodyWork.IsStaying,"corpse on another floor does not start inspection");
  }
  {
   var s=reset();var b=Bot(EDeadBodyWorkWay.UseSurgicalKit);b.Medecine.SurgicalKit.HaveSmth2Use=true;Sleep(s,b);
   Tick(s,b);check(s.WakeReason(b)==null,"medical animation is not a reason to wake during approach");
   b.GetPlayer.Transform.position=new(20,0,0);Time.time+=3;Tick(s,b);
   check(s.WakeReason(b)?.Contains("native-corpse-surgery")==true&&!b.DeadBodyWork.IsStaying,"surgery deferred before native entry consumes state");
  }
  foreach(var delayed in new[]{false,true})foreach(var fail in new[]{false,true}){
   var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);var item=new Item{Id="corpse-item"};b.Inventory.Delay=delayed;b.Inventory.Fail=fail;
   b.DeadBodyWork.Stage(4,item);Sleep(s,b);Tick(s,b);
   check(b.Inventory.Transactions==1&&b.DeadBodyWork.ItemIndex==1,"native corpse transfer starts once and owns postincremented index");
   if(delayed){check(NativeGhostCorpse.OwnsEvent(b,b.Inventory.CurrentEvent),"corpse inventory event belongs to exact pending native task");for(int i=0;i<5;i++)Tick(s,b);check(b.Inventory.Transactions==1&&s.WakeReason(b)==null,"pending storage remains Ghost without duplicate");b.Inventory.Complete();}
   for(int i=0;i<20;i++)Tick(s,b);
   check(s.WakeReason(b)==null&&b.Inventory.Transfers==(fail?0:1)&&item.InInventory==!fail,"native transaction success/failure retained");
  }
  foreach(var state in new[]{1,2,5,6}){
   var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);b.DeadBodyWork.Stage(state);
   var body=new CorpseData();body.Player.InventoryController.Inventory.Equipment.GetSlot(state==1?EquipmentSlot.FirstPrimaryWeapon:state==5?EquipmentSlot.TacticalVest:EquipmentSlot.Backpack).ContainedItem=new Item();
   b.DeadBodyWork.Seed(body);b.Inventory.Inventory.Equipment.Backpack.ContainedItem=null;
   s.Add(b);b.gameObject.activeSelf=false;b.DeadBodyWork.ManualUpdate();
   check(s.WakeReason(b)!=null&&b.Inventory.Transactions==0&&b.Inventory.Throws==0&&b.DeadBodyWork.CurrentState==state,"equipment/drop deferred before side effect and state advance");
   s.Remove(b);b.gameObject.activeSelf=true;b.DeadBodyWork.ManualUpdate();
   check(b.DeadBodyWork.CurrentState!=state && b.Inventory.Transactions+b.Inventory.Throws==1,"native physical step resumes exactly once awake");
  }
  foreach(var kind in new[]{"timeout","fault","cancel","target","foreign","decision","combat","wake","cleanup"}){
   var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);b.Inventory.Delay=true;b.DeadBodyWork.Stage(4,new Item{Id="pending"});Sleep(s,b);Tick(s,b);var task=b.DeadBodyWork.Pending;var operation=b.Inventory.CurrentEvent;
   if(kind=="timeout")Time.time+=16;
   if(kind=="fault")b.Inventory.Completion.SetException(new Exception("test"));
   if(kind=="cancel")b.Inventory.Completion.SetCanceled();
   if(kind=="target")b.DeadBodyWork.Seed(new());
   if(kind=="foreign")b.Inventory.Events.Add(new(){Item=b.Inventory.CurrentItem});
   if(kind=="combat")b.Memory.IsUnderFire=true;
   if(kind=="decision"){AICoreActionResult<BotLogicDecision,CoreActionResultParams>? r=new(BotLogicDecision.simplePatrol,"test");NativeGhostSystem.GuardDecision(b.Brain.Agent._strategy,ref r);}
   else if(kind=="wake")s.Remove(b);else if(kind=="cleanup")NativeGhostSystem.Clear();else Tick(s,b);
   if(kind is "wake" or "cleanup")check(!NativeGhostCorpse.OwnsEvent(b,operation),"handoff forgets transfer ownership");else check(s.WakeReason(b)!=null,"fallback on "+kind);
   check(ReferenceEquals(task,b.DeadBodyWork.Pending)&&b.Inventory.Transactions==1,"fallback/handoff preserves native pending task on "+kind);
  }
  {
   var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);b.DeadBodyWork.Stage(4,new Item());b.DeadBodyWork.PendingTask(new TaskCompletionSource<IResult>().Task);
   check(!s.CanSleep(b),"awake foreign transaction is not adopted into Ghost");
   s.Add(b);b.gameObject.activeSelf=false;b.DeadBodyWork.ManualUpdate();check(b.Inventory.Transactions==0&&s.WakeReason(b)!=null,"skipped prefix cannot adopt a foreign task in postfix");
  }
  {
   int[] transfers=new int[2];
   for(int ghost=0;ghost<2;ghost++){
    var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);var body=new CorpseData();var bag=(CompoundItem)body.Player.InventoryController.Inventory.Equipment.Backpack.ContainedItem;
    bag.Contents.AddRange(new[]{new Item{Id="A"},new Item{Id="B"},new Item{Id="C"}});b.DeadBodyWork.Seed(body);
    if(ghost==1)Sleep(s,b);
    for(int i=0;i<100;i++){if(ghost==1)Tick(s,b);else {Time.time+=.3f;b.DeadBodyWork.ManualUpdate();}}
    transfers[ghost]=b.Inventory.Transfers;
    check(!b.DeadBodyWork.IsLooking && b.DeadBodyWork.CurrentState==7,"unmodified native corpse cycle completes from arrival");
    if(ghost==1)check(s.WakeReason(b)==null,"native storage loot never wakes solely for deadBody");
   }
   check(transfers[0]>0 && transfers[0]==transfers[1],"Ghost keeps native selection and completion semantics, including native index increments");
  }
  {
   var s=reset();var b=Bot(EDeadBodyWorkWay.LootBody,0);b.Inventory.Delay=true;b.DeadBodyWork.Stage(4,new Item());Sleep(s,b);Tick(s,b);
   var task=b.DeadBodyWork.Pending;s.Remove(b);b.gameObject.activeSelf=true;b.Inventory.Complete();Time.time+=2;b.DeadBodyWork.ManualUpdate();
   check(b.DeadBodyWork.Pending==null&&b.Inventory.Transactions==1&&b.Inventory.Transfers==1,"native completion after wake consumes original task without replay");
  }
  {
   reset();var b=Bot();for(int i=0;i<10000;i++)NativeGhostCorpse.BodyReason(b);var bytes=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<10000;i++)NativeGhostCorpse.BodyReason(b);var allocation=GC.GetAllocatedBytesForCurrentThread()-bytes;check(allocation==0,"corpse travel checks allocate no per-tick objects: "+allocation);
  }
 }
}
