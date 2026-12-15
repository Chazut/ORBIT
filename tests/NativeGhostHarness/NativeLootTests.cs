using EFT;
using EFT.InventoryLogic;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeLootTests
{
    public static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        int checks = 0;
        void C(bool value, string name) { check(value, "native loot: " + name); checks++; }
        BotOwner Bot(bool real = true, bool empty = false)
        {
            var bot = new BotOwner();
            bot.Profile.Info.Settings.Role = WildSpawnType.marksman;
            bot.Brain.LastDecision = BotLogicDecision.goToLootPointNode;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
            bot.Settings.FileSettings.Patrol.USE_REAL_LOOTING = real;
            bot.PatrollingData.LootData = new(bot);
            bot.PatrollingData.LootData.SetPoint(new() { Position = new(15,0,0), SpawnedItem = empty ? null : new Item { Id = "sniper-loot" } });
            return bot;
        }
        void Node(BotOwner bot)
        {
            var data = bot.PatrollingData.LootData;
            var point = data.CachedLootPoint;
            if (point == null) { bot.Brain.LastDecision = BotLogicDecision.simplePatrol; return; }
            var delta = point.Position - bot.Position;
            if (Mathf.Abs(delta.y) < 1f && delta.x*delta.x + delta.z*delta.z < 3f)
            { bot.StopMove(); data.ComeToLootPoint(); }
            else { data.ResetLootState(); bot.Mover.GoToPoint(point.Position, false, .1f); }
            data.UpdateLootState(); data.CheckWantLeave();
        }
        void Tick(NativeGhostSystem system, BotOwner bot)
        {
            Time.time += .2f; Time.frameCount++;
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip);
            if (!skip) Node(bot);
            system.Move(bot);
        }
        void StartStorage(NativeGhostSystem system, BotOwner bot)
        {
            system.Add(bot); bot.gameObject.activeSelf = false;
            bot.GetPlayer.Transform.position = bot.PatrollingData.LootData.CachedLootPoint.Position;
            for(int i=0;i<80 && bot.Inventory.Transactions==0 && system.WakeReason(bot)==null;i++) Tick(system,bot);
            C(bot.Inventory.Transactions==1, "one native storage transaction starts");
        }
        foreach (var scenario in new[] { "invalid", "changed", "combat", "busy", "looting", "restored" })
        {
            var system = reset();
            var bot = Bot();
            var data = bot.PatrollingData.LootData;
            var point = data.CachedLootPoint;
            system.Add(bot);
            bot.gameObject.activeSelf = false;
            var nav = new NativeGhostNavigation(bot, new DoorSystem());
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathInvalid, []);
            Physics.SweepBlocked = true;
            nav.Request(point.Position, .5f);
            for (int i = 0; i < 250; i++) { Time.time += .2f; Time.frameCount++; nav.Update(); }
            C(nav.PersistentlyInvalid, "invalid route has exhausted local recovery");
            if (scenario == "changed") data.SetPoint(new() { Position = new(0,0,10) });
            if (scenario == "combat") bot.Memory.IsUnderFire = true;
            if (scenario == "busy") data.SetPending(new TaskCompletionSource<IResult>().Task);
            if (scenario == "looting") data.BeginOperation();
            if (scenario == "restored") NavMesh.Planner = null;
            var release = scenario == "invalid";
            C(NativeGhostLoot.ReleaseUnreachablePoint(bot, nav) == release, "release policy " + scenario);
            C((data.CachedLootPoint == null) == release && nav.HasOrder != release, "release only matching order " + scenario);
            C(point.Disposed == 0 && bot.Inventory.Transfers == 0, "no synthetic loot " + scenario);
        }
        foreach (var real in new[]{false,true})
        foreach (var empty in new[]{false,true})
        {
            var system=reset(); var bot=Bot(real,empty); var data=bot.PatrollingData.LootData; var point=data.CachedLootPoint;
            C(system.CanSleep(bot), "native travel admitted");
            system.Add(bot); bot.gameObject.activeSelf=false;
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? decision=new(){Action=BotLogicDecision.goToLootPointNode};
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref decision);
            C(decision.HasValue,"loot decision preserved");
            for(int i=0;i<200 && data.CachedLootPoint!=null && system.WakeReason(bot)==null;i++) Tick(system,bot);
            C(bot.Position.x>13f,"native destination reached while asleep");
            C(system.WakeReason(bot)==null && !bot.gameObject.activeSelf,"arrival and pickup stay Ghost");
            C(data.CachedLootPoint==null,"native wait and completion release destination");
            C(bot.Inventory.Transfers==(real&&!empty?1:0),"native transfer occurs exactly once");
            C(point.Disposed==(real&&!empty?1:0),"loose item disposed exactly once after success");
        }
        foreach(var drop in new[]{false,true})
        {
            var system=reset();var bot=Bot();var data=bot.PatrollingData.LootData;
            data.CachedLootPoint.SpawnedItem.Equip=true;bot.Inventory.DropExisting=drop;
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=data.CachedLootPoint.Position;
            for(int i=0;i<100&&system.WakeReason(bot)==null;i++)Tick(system,bot);
            C(system.WakeReason(bot)?.Contains("native-loot-equipment")==true,"equipment wake has exact reason");
            C(bot.Inventory.Transactions==0&&bot.Inventory.Throws==0&&data.MoveIndex==0,"equip and drop deferred without consuming item");
            data.UpdateLootState(); C(bot.Inventory.Transactions==0,"rest of pending-wake tick cannot mutate");
            system.Remove(bot);bot.gameObject.activeSelf=true;
            for(int i=0;i<20&&data.CachedLootPoint!=null;i++){Time.time+=.2f;Node(bot);}
            C(bot.Inventory.Transfers==1&&bot.Inventory.Throws==(drop?1:0),"original equip resumes once awake");
        }
        foreach(var fail in new[]{false,true})
        {
            var system=reset();var bot=Bot();bot.Inventory.Delay=true;bot.Inventory.Fail=fail;
            var data=bot.PatrollingData.LootData;var point=data.CachedLootPoint;
            StartStorage(system,bot);var task=data.Pending;
            for(int i=0;i<20;i++)Tick(system,bot);
            C(system.WakeReason(bot)==null&&ReferenceEquals(task,data.Pending),"owned pending transaction retains Ghost and task");
            C(bot.Inventory.Transactions==1&&point.Disposed==0,"pending transaction neither retried nor consumed");
            C(!system.CanInvestigate(bot),"hearing cannot interrupt a pending transfer");
            bot.Inventory.Complete();
            for(int i=0;i<10&&data.CachedLootPoint!=null;i++)Tick(system,bot);
            C(system.WakeReason(bot)==null&&bot.Inventory.Transactions==1,"completion does not retry transfer");
            C(point.Disposed==(fail?0:1),"failed transaction leaves world item intact");
        }
        foreach(var mode in new[]{"timeout","inventory","same-item-event","combat","external-wake","changed-point","changed-state","fault","cancel"})
        {
            var system=reset();var bot=Bot();bot.Inventory.Delay=true;
            StartStorage(system,bot);var data=bot.PatrollingData.LootData;var task=data.Pending;var point=data.CachedLootPoint;
            if(mode=="timeout")Time.time+=16;
            if(mode=="inventory")bot.Inventory.Events.Add(new(){Item=new()});
            if(mode=="same-item-event")bot.Inventory.Events.Add(new(){Item=bot.Inventory.CurrentItem});
            if(mode=="combat")bot.Memory.IsUnderFire=true;
            if(mode=="external-wake")NativeGhostSystem.DeferBodyOperation(bot,"human proximity");
            if(mode=="changed-point")data.SetPoint(new(){SpawnedItem=new()});
            if(mode=="changed-state")data.SetState(0);
            if(mode=="fault")bot.Inventory.Completion.SetException(new InvalidOperationException("test"));
            if(mode=="cancel")bot.Inventory.Completion.SetCanceled();
            Time.time += 1f;
            Tick(system,bot);
            C(system.WakeReason(bot)!=null,mode+" still wakes");
            C(ReferenceEquals(task,data.Pending)&&bot.Inventory.Transactions==1&&point.Disposed==0,mode+" retains pending native operation");
            if(mode is "inventory" or "same-item-event")C(system.WakeReason(bot).Contains("inventory-operation"),"unrelated events keep generic guard");
            if(mode=="timeout")C(system.WakeReason(bot).Contains("native-loot-transaction-timeout"),"timeout is explicit");
            if(mode=="external-wake")
            {
                system.Remove(bot);bot.gameObject.activeSelf=true;bot.Inventory.Complete();
                for(int i=0;i<12&&data.CachedLootPoint!=null;i++){Time.time+=.2f;Node(bot);}
                C(bot.Inventory.Transactions==1&&point.Disposed==1,"wake handoff consumes same task exactly once");
            }
        }
        foreach(var mode in new[]{"no-space","no-backpack","quest","not-pickable","rejected-equipment","claimed"})
        {
            var system=reset();var bot=Bot();var point=bot.PatrollingData.LootData.CachedLootPoint;
            if(mode=="no-space")bot.Inventory.Space=false;
            if(mode=="no-backpack")bot.Inventory.Inventory.Equipment.Backpack.ContainedItem=null;
            if(mode=="quest")point.SpawnedItem.QuestItem=true;
            if(mode=="not-pickable")point.SpawnedItem.CanBePickedUp=false;
            if(mode=="rejected-equipment"){point.SpawnedItem.Equip=true;point.SpawnedItem.RejectedEquipment=true;}
            if(mode=="claimed")point.SpawnedItem.InInventory=true;
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=point.Position;
            for(int i=0;i<100&&bot.PatrollingData.LootData.CachedLootPoint!=null&&system.WakeReason(bot)==null;i++)Tick(system,bot);
            C(system.WakeReason(bot)==null,mode+" preserves native skip without wake");
            C(bot.Inventory.Transactions==0&&point.Disposed==0,mode+" does not invent pickup");
            C(bot.PatrollingData.LootData.CachedLootPoint==null,mode+" native loop terminates");
        }
        {
            var system=reset();var bot=Bot();bot.Inventory.Delay=true;StartStorage(system,bot);
            var task=bot.PatrollingData.LootData.Pending;
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? decision=new(){Action=BotLogicDecision.simplePatrol};
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref decision);
            C(!decision.HasValue&&system.WakeReason(bot)?.Contains("native-loot-decision-change")==true,"action change waits for awake handoff");
            C(ReferenceEquals(task,bot.PatrollingData.LootData.Pending),"action change preserves task");
        }
        {
            var system=reset();var bot=Bot();var data=bot.PatrollingData.LootData;
            var point=new AILootPoint { Type=EAiLootPointType.Container, Position=new(15,0,0), LootableContainer=new() };
            var root=new Item { CanBePickedUp=false }; root.Contents.Add(new Item { Id="first" });root.Contents.Add(new Item { Id="second" });
            point.LootableContainer.ItemOwner.RootItem=root;data.SetPoint(point);
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=point.Position;
            for(int i=0;i<100&&data.CachedLootPoint!=null&&system.WakeReason(bot)==null;i++)Tick(system,bot);
            C(system.WakeReason(bot)==null&&bot.Inventory.Transfers==2,"multiple container items transfer while Ghost");
            C(data.CachedLootPoint==null&&point.Disposed==0,"container is retained after native completion");
        }
        {
            var system=reset();var bot=Bot();bot.GetPlayer.Transform.position=bot.PatrollingData.LootData.CachedLootPoint.Position;
            C(system.CanSleep(bot),"real loot arrival alone no longer blocks sleep");
            bot.PatrollingData.LootData.SetPending(new TaskCompletionSource<IResult>().Task);
            C(!system.CanSleep(bot),"preexisting awake transaction cannot be adopted");
            system.Add(bot);bot.gameObject.activeSelf=false;
            C(NativeGhostLoot.BodyReason(bot)=="native-loot-unowned-transaction","foreign pending operation explicitly refused");
        }
        foreach(var mode in new[]{"combat","medicine","inventory","missing-point","unknown-role"})
        {
            var system=reset();var bot=Bot();
            if(mode=="combat")bot.Memory.IsUnderFire=true;
            if(mode=="medicine")bot.Medecine.Using=true;
            if(mode=="inventory")bot.Inventory.Events.Add(new());
            if(mode=="missing-point")bot.PatrollingData.LootData.SetPoint(null);
            if(mode=="unknown-role")bot.Profile.Info.Settings.Role=(WildSpawnType)9999;
            C(!system.CanSleep(bot),mode+" sleep protection preserved");
        }
        {
            var system=reset();var bot=Bot();var data=bot.PatrollingData.LootData;
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=data.CachedLootPoint.Position;
            data.ComeToLootPoint();data.BeginOperation();data.UpdateLootState();
            data.CachedLootPoint.SpawnedItem.Equip=true;
            data.UpdateLootState();
            C(system.WakeReason(bot)?.Contains("native-loot-equipment")==true&&bot.Inventory.Transactions==0,"Harmony update prefix intercepts same-tick equipment requirement");
        }
        {
            var system=reset();var bot=Bot();var data=bot.PatrollingData.LootData;
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=data.CachedLootPoint.Position;
            bot.Memory.IsUnderFire=true;data.ComeToLootPoint();data.UpdateLootState();
            C(!data.AtPoint&&bot.Inventory.Transactions==0&&system.WakeReason(bot)!=null,"same-tick combat blocks arrival mutation");
        }
        {
            var system=reset();var bot=Bot();var data=bot.PatrollingData.LootData;
            system.Add(bot);bot.gameObject.activeSelf=false;bot.GetPlayer.Transform.position=data.CachedLootPoint.Position;
            data.ComeToLootPoint();data.CachedLootPoint.SpawnedItem=null;data.BeginOperation();
            data.UpdateLootState();
            C(data.CachedLootPoint==null&&bot.Inventory.Transactions==0&&system.WakeReason(bot)==null,"vanished loose loot releases point without invented transaction");
        }
        {
            var system=reset();var bot=Bot();bot.Inventory.Delay=true;StartStorage(system,bot);
            var task=bot.PatrollingData.LootData.Pending;var operation=bot.Inventory.CurrentEvent;
            C(NativeGhostLoot.OwnsEvent(bot,operation),"event belongs to native storage transaction");
            NativeGhostSystem.Clear();
            C(!NativeGhostLoot.OwnsEvent(bot,operation)&&ReferenceEquals(task,bot.PatrollingData.LootData.Pending),"cleanup forgets ownership without rewriting native task");
        }
        {
            reset();var bot=Bot();
            for(int i=0;i<10000;i++)NativeGhostLoot.BodyReason(bot);
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++)NativeGhostLoot.BodyReason(bot);
            C(GC.GetAllocatedBytesForCurrentThread()==before,"travel eligibility allocates nothing");
        }
        Console.WriteLine($"Native loot (production bridge + decompiled native state machine): {checks} checks passed.");
    }
}
