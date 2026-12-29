using System;
using System.Linq;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks;
using Orbit.Tasks.Actions;
using UnityEngine;

static class Program
{
    static int checks;
    static bool baseline;
    static void Check(bool value,string label) { checks++;if(!value)throw new Exception(label); }
    static Waypoint Point(int id=1,WaypointCategory category=WaypointCategory.LooseLoot)
        => new(id,category,"fixture",new Vector3(1,2,3),1,new(),new(),category==WaypointCategory.LooseLoot ? new LootItem() : new LootableContainer());
    static (Agent a,Waypoint w,WaypointSystem wp,LootContainerAction action,OrbitLootHandler h) Setup(bool ghost,WaypointCategory category=WaypointCategory.LooseLoot,
        bool canProne=true, bool refuseProne=false, bool room=false, bool treating=false)
    {
        Time.time=10;var a=new Agent { Id=1,IsDormant=ghost,Squad=new Squad() };
        a.PatrolCare.OwnsTreatment = treating;
        a.Player.MovementContext.CanProne=canProne; a.Player.MovementContext.Refuse=refuseProne;
        a.Squad.Members.Add(a);var w=Point(category:category);a.Objective.Location=w;a.Objective.Status=ObjectiveStatus.Looting;
        a.Squad.Objective.Location=w;a.Squad.Objective.Duration=500;
        if (room)
        {
            a.Objective.RoomLootTarget=w;
            a.Objective.RoomLootStand=feet=>feet.x>.5f;
            ((InteractableObject)w.Target).transform.position=new Vector3(3.37f,1,0);
        }
        var wp=new WaypointSystem();wp.Track(w);wp.TryClaim(w.Id,a.Id);
        var data=new AgentData();data.Entities.Values.Add(a);var action=new LootContainerAction(data,wp,0);
        action.Activate(a);action.Update();var h=a.Player.gameObject.GetComponent<OrbitLootHandler>();
        return(a,w,wp,action,h);
    }
    static void Pickup(bool ghost,bool destroyed,bool sweep)
    {
        var(a,w,wp,action,h)=Setup(ghost);
        Check(h.DormantMode==ghost,"correct body mode");
        var next=Point(2);if(sweep){wp.Track(next);wp.Sweep=next;}
        h.Stats.TotalGained=50;h.LootTaskRunning=false;
        if(destroyed)w.Target.Destroyed=true;else((LootItem)w.Target).Item=null;
        wp.RemoveWaypoint(w.Id);
        Check(LooseLootRecovery.PrepareSquad(a.Squad,wp),"dispatcher lets pickup finish");
        action.Update();
        if(baseline)
        {
            Check(a.Objective.Status==ObjectiveStatus.Failed,"original bug reproduced after own pickup");
            Check(a.Squad.Objective.Duration==500,"original success cleanup bypassed");
            return;
        }
        Check(h.Stops==0,"successful pickup not cancelled");
        Check(h.CurrentTarget==null && !h.ForceEnabled,"handler cleaned");
        if(sweep)
        {
            Check(a.Objective.Location==next && a.Objective.Status==ObjectiveStatus.None,"adjacent loot chained");
            Check(a.Squad.Objective.Duration==60 && wp.Claimed(next),"next claim and travel timer kept");
            Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"new sweep anchor stays available");
            Check(a.Objective.Location==next,"recovery preserves next target");
        }
        else
        {
            Check(a.Objective.Status==ObjectiveStatus.Finished,"successful pickup completed");
            Check(a.Squad.Objective.Duration==0,"immediate redirect");
            Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"dispatch can resume");
            Check(a.Objective.Location==null && a.Squad.Objective.Location==null,"stale references cleared");
        }
        Check(a.IsDormant==ghost,"no wake needed");
    }
    static void Main(string[] args)
    {
        CorpseRecoveryTests.Run(Check);
        foreach (bool dormant in new[] { false, true })
        {
            var wp = new WaypointSystem();
            var crate = wp.LandedPoint(new LootableContainer());
            var first = new Agent { Id = 101, IsDormant = dormant, Squad = new Squad() };
            var second = new Agent { Id = 102, IsDormant = dormant, Squad = new Squad() };
            var data = new AgentData();
            foreach (var bot in new[] { first, second })
            {
                bot.Squad.Members.Add(bot);
                bot.Objective.Location = bot.Squad.Objective.Location = crate;
                bot.Objective.Status = ObjectiveStatus.Looting;
                data.Entities.Values.Add(bot);
            }
            var action = new LootContainerAction(data, wp, 0);
            Check(wp.TryClaim(crate.Id, first.Id), "real action: arrival reserves off-grid crate");
            action.Activate(first);
            action.Activate(second);
            action.Update();
            var handler = first.Player.gameObject.GetComponent<OrbitLootHandler>();
            Check(handler?.LootTaskRunning == true, "real action: owner starts the crate search");
            Check(second.Objective.Status == ObjectiveStatus.Finished && wp.IsClaimedByOther(crate.Id, second.Id),
                "real action: stale Looting status cannot start competing search or release owner");
            wp.ReleaseClaim(crate.Id, first.Id);
            Check(!wp.TryClaim(crate.Id, second.Id), "real action: camp release waits for inventory completion");
            handler.Stats.TotalGained = 50;
            handler.LootTaskRunning = false;
            action.Update();
            Check(!wp.IsClaimed(crate.Id) && first.Objective.Status == ObjectiveStatus.Finished,
                "real action: completed crate search releases its claim");
            Check(wp.TryClaim(crate.Id, second.Id), "real action: independent squad can take its turn");
        }
        {
            var (patient, loot, points, action, handler) = Setup(false, treating:true);
            action.UpdateScore(0);
            Time.time += 30f;
            action.UpdateScore(0);
            action.Update();
            Check(handler?.LootTaskRunning != true && patient.Objective.Status == ObjectiveStatus.Looting && points.Claimed(loot),
                "ordinary treatment keeps the loot claim without starting a hands transaction or expiring the watchdog");
            patient.PatrolCare.OwnsTreatment = false;
            patient.Bot.Medecine.Using = true;
            action.Update();
            Check(patient.LootHandler == null, "native treatment survives a patrol handoff");
            patient.Bot.Medecine.Using = false;
            patient.Player.HandsController = new EFT.TreatmentHands();
            action.Update();
            Check(patient.LootHandler == null, "return animation keeps the claim until the kit is put away");
            patient.Player.HandsController = null;
            action.Update();
            Check(patient.LootHandler.LootTaskRunning, "the same loot objective resumes once the hands are free");
        }
        {
            var (patient, loot, points, action, _) = Setup(false, WaypointCategory.Corpse, treating:true);
            patient.Player.HandsController = new EFT.TreatmentHands();
            action.UpdateScore(0);
            Time.time += BotLootState.InventoryWaitSeconds;
            action.UpdateScore(0);
            action.Update();
            Check(patient.Objective.Status == ObjectiveStatus.Failed && !points.Claimed(loot)
                && !patient.Squad.CompletedPoiIds.Contains(loot.Id) && patient.LootHandler == null
                && patient.PatrolCare.OwnsTreatment, "stale treatment releases the escort and claim without touching hands or consuming the corpse");
        }
        {
            var (a, w, wp, action, _) = Setup(false, WaypointCategory.Corpse, treating:true);
            a.PatrolCare.OwnsTreatment = false;
            a.Player.InventoryController.HasEvents = true;
            action.Update();
            Check(a.LootHandler == null && !a.Movement.Prone && wp.Claimed(w), "pending medical equip prevents premature corpse entry");
            a.Player.InventoryController.HasEvents = false;
            a.Player.InventoryController.Blocked = true;
            action.Update();
            Check(a.LootHandler == null, "blocked inventory cannot start a search");
            a.Player.InventoryController.Blocked = false;
            action.Update();
            var h = a.LootHandler;
            Check(h.Starts == 1 && a.Movement.Prone, "hands clear and corpse search starts once");
            h.LastSessionFailed = h.LastSessionRetryable = true;
            h.LootTaskRunning = false;
            action.Update();
            h.TransferPending = true;
            Time.time += 3f;
            action.Update();
            Check(h.Starts == 1 && wp.Claimed(w), "outstanding transfer reserves the same target without retrying");
            Time.time += BotLootState.InventoryWaitSeconds;
            action.Update();
            Check(h.Stops == 0 && h.TransferPending && !wp.Claimed(w) && !a.Movement.Prone
                && a.Objective.Status == ObjectiveStatus.Failed && !a.Squad.CompletedPoiIds.Contains(w.Id),
                "expired retry restores posture and releases the escort without cancelling pending transactions");
        }
        {
            var (a, w, wp, action, _) = Setup(false, WaypointCategory.Corpse, treating:true);
            a.PatrolCare.OwnsTreatment = false;
            a.Player.InventoryController.HasEvents = true;
            action.UpdateScore(0);
            Time.time += 9.9f;
            action.UpdateScore(0);
            Check(wp.Claimed(w) && a.LootHandler == null, "normal transaction still has time to settle");
            Time.time += 0.2f;
            action.UpdateScore(0);
            Check(!wp.Claimed(w) && a.Objective.Status == ObjectiveStatus.Failed && a.Player.InventoryController.HasEvents
                && !a.Squad.CompletedPoiIds.Contains(w.Id), "pre-start timeout leaves the inventory and squad alone");
            a.AccessRejectedPoiIds.ClearTemporary(w.Id);
            Check(a.AccessRejectedPoiIds.Contains(w.Id, new Vector3(50,0,50), Time.time + 80)
                && !a.AccessRejectedPoiIds.Contains(w.Id, a.Position, Time.time + 120),
                "personal inventory delay survives movement then expires");
        }
        foreach (bool ghost in new[]{false,true})
        {
            var (a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
            Check(a.Movement.Pose==(ghost?1f:0f),"corpse session controls awake movement pose only");
            Check(a.Movement.Prone==!ghost && a.Bot.Mover.ProneAttempts==(ghost?0:1),"awake looter goes prone once; ghost does not animate");
            a.Movement.Pose=1f;action.Update();
            Check(a.Movement.Pose==(ghost?1f:0f),"corpse pose remains crouched through later ticks");
            h.LootTaskRunning=false;action.Update();
            Check(a.Movement.Pose==1f && !a.Movement.Prone,"completion restores previous desired pose");
            (a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
            a.Bot.Memory.IsUnderFire=true;action.Update();
            Check(!h.LootTaskRunning&&a.Movement.Pose==1f,"combat cancels loot and releases posture");
        }
        foreach (bool canProne in new[]{true,false})
        {
            var (a,w,wp,action,h)=Setup(false,WaypointCategory.Corpse,canProne,refuseProne:true);
            for (int i=0;i<5;i++) action.Update();
            Check(!a.Movement.Prone && a.Movement.Pose==0f && h.LootTaskRunning,"native refusal keeps the search crouched");
            Check(a.Bot.Mover.ProneAttempts==(canProne?1:0),"clearance test and animation refusal do not loop");
        }
        {
            var (a,w,wp,action,h)=Setup(false,WaypointCategory.Corpse);
            a.Movement.Pose=.6f;h.LootTaskRunning=false;action.Update();
            Check(a.Movement.Pose==.6f,"cleanup preserves another task's desired pose");
            (a,w,wp,action,h)=Setup(false,WaypointCategory.ContainerLoot);
            Check(a.Movement.Pose==1f,"container posture unchanged");
        }
        if(args.Contains("--raid454"))
        {
            foreach(bool ghost in new[]{false,true})
            {
                foreach(var status in new[]{ObjectiveStatus.None,ObjectiveStatus.Finished,ObjectiveStatus.Failed,ObjectiveStatus.Looting})
                {
                    var(a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
                    Orbit.Log.Messages.Clear();a.Objective.Location=null;a.Objective.Status=status;
                    for(int i=0;i<100;i++)action.Update();
                    Check(a.Objective.Status==(status==ObjectiveStatus.Looting?ObjectiveStatus.Failed:status),"stale task preserves dispatch status");
                    Check(h.Stops==1&&!wp.Claimed(w),"old session cancelled and original claim released exactly once");
                    Check(Orbit.Log.Messages.Count(x=>x.Contains("LOOT TARGET LOST"))==(status==ObjectiveStatus.Looting?1:0),"one useful diagnostic, no frame spam");
                }
                {
                    var(a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
                    h.Stats.TotalGained=50;h.LootTaskRunning=false;action.Update();
                    a.Objective.Location=null;a.Objective.Status=ObjectiveStatus.None;
                    for(int i=0;i<100;i++)action.Update();
                    Check(a.Objective.Status==ObjectiveStatus.None&&h.Stops==0,"finished corpse cannot restart failure loop");
                }
            }
            Console.WriteLine($"Raid454 stale loot: {checks} checks passed.");return;
        }
        if(args.Contains("--airdrop"))
        {
            foreach(var ghost in new[]{false,true}) foreach(var interrupted in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost,WaypointCategory.ContainerLoot);w.IsAirdrop=true;
                a.Squad.Camp.Preserve=interrupted;
                a.Bot.Memory.HaveEnemy=true;action.Update();
                Check(!wp.Claimed(w),"combat cancellation releases crate claim");
                Check(a.Squad.CompletedPoiIds.Contains(w.Id)==!interrupted,"only genuine failure blacklists crate");
                Check(a.Squad.Objective.Duration==(interrupted?500:0),"resumable interruption does not expire underlying mission");
            }
            foreach(var ghost in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
                a.Squad.Camp.PendingAirdrop=new object();var next=Point(2);wp.Track(next);wp.Sweep=next;
                h.Stats.TotalGained=50;h.LootTaskRunning=false;action.Update();
                Check(a.Objective.Status==ObjectiveStatus.Finished&&!wp.Claimed(next),"own-kill ends instead of sweeping away from pending airdrop");
            }
            Console.WriteLine($"PASS {checks} airdrop loot action checks");return;
        }
        if(args.Contains("--inventory")){Console.WriteLine($"Inventory result regression: {InventoryRegression.Run()} checks passed.");return;}
        if(args.Contains("--member-doors"))
        {
            foreach(var ghost in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost);
                var next=Point(1622);wp.Track(next);wp.Sweep=next;wp.AccessPending=true;
                h.Stats.TotalGained=50;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;wp.RemoveWaypoint(w.Id);
                action.Update();
                Check(wp.PendingPick==next,"queued sweep retains selected candidate");
                Check(!wp.Claimed(next)&&a.Objective.Location!=next,"pending sweep cannot claim or dispatch target");
                Check(a.Objective.Status==ObjectiveStatus.Finished,"current pickup completes exactly once while access is queued");
                action.Update();
                Check(!wp.Claimed(next)&&wp.PendingPick==next,"repeated action tick does not restart finished loot");
                Check(a.IsDormant==ghost,"queued sweep leaves Ghost state intact");
            }
            foreach(var ghost in new[]{false,true})foreach(var allowed in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost);
                var next=Point(1589);wp.Track(next);wp.Sweep=next;
                int calls=0;
                wp.PrepareMember=(s,p)=>{Check(s==a.Squad&&p==next,"sweep checks its actual next target");calls++;return allowed;};
                h.Stats.TotalGained=50;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;wp.RemoveWaypoint(w.Id);
                action.Update();
                Check(calls==1,"sweep cannot bypass door authorization");
                Check(wp.Claimed(next)==allowed,"refused door cannot claim room loot");
                Check((a.Objective.Location==next)==allowed,"refused sweep cannot dispatch movement");
                Check((a.Squad.Objective.Location==next)==allowed,"refused sweep cannot become shared squad target");
                Check(!a.Squad.CompletedPoiIds.Contains(next.Id),"refused sweep leaves room loot intact");
                Check(a.IsDormant==ghost,"sweep does not wake Ghost for a door roll");
            }
            Console.WriteLine($"Member door sweep: {checks} checks passed.");return;
        }
        if(args.Contains("--raid231"))
        {
            foreach(var ghost in new[]{false,true}) foreach(var holding in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost);
                a.Squad.MainObjectives.Add(new(){ExtractCamp=true});a.Squad.Camp.Active=holding;
                a.OwnExtractLootThreshold=300000;
                h.Stats.TotalGained=4500000;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;
                action.Update();
                Check(a.Squad.ExtractRequested,"4.5M loot beats pending/active camp awake and Ghost");
                (a,w,wp,action,h)=Setup(ghost);
                a.Squad.MainObjectives.Add(new(){ExtractCamp=true});a.Squad.Camp.Active=holding;
                a.OwnExtractLootThreshold=300000;
                a.Squad.Members.Add(new(){Id=2,Squad=a.Squad,OwnExtractLootThreshold=10000000});
                Orbit.ServerConfig.Loot.SoloLootExtractChancePct=100;
                h.Stats.TotalGained=4500000;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;
                action.Update();
                Check(a.SoloExtractRequested&&!a.Squad.ExtractRequested,"personal threshold may leave richer squad/camp behind");
            }
            Console.WriteLine($"PASS {checks} raid231 wealth/camp checks");return;
        }
        if(args.Contains("--full-search"))
        {
            foreach (var ghost in new[] { false,true })
            {
                var (a,w,wp,action,h) = Setup(ghost,WaypointCategory.ContainerLoot);
                WaypointSystem.FullSweep = a.Squad;
                a.Bot.Memory.HaveEnemy = true;
                action.Update();
                Check(!wp.Claimed(w) && !a.Squad.CompletedPoiIds.Contains(w.Id)
                    && a.Objective.Status == ObjectiveStatus.None, "combat releases unfinished search for a later visit");
                (a,w,wp,action,h) = Setup(ghost);
                WaypointSystem.FullSweep = a.Squad;
                a.OwnExtractLootThreshold = 1;
                var next = Point(2); wp.Track(next); wp.Sweep = next;
                h.Stats.TotalGained = 70000; h.LootTaskRunning=false; ((LootItem)w.Target).Item=null;
                action.Update();
                Check(!a.Squad.ExtractRequested && !a.SoloExtractRequested && !wp.Claimed(next), "no premature wealth departure or random chain");
                WaypointSystem.FullSweep=null;
                LootContainerAction.ReevaluateLootDeparture(a.Squad);
                Check(a.Squad.ExtractRequested,"deferred wealth departure fires after the area is finished");
            }
            Console.WriteLine($"PASS {checks} full-search lifecycle checks");return;
        }
        if(args.Contains("--raid218"))
        {
            var old=args.Contains("--baseline");
            foreach(var ghost in new[]{false,true})
            {
                var(a,w,wp,action,h)=Setup(ghost);
                a.Squad.Rush=new MarkedRushPort();a.OwnExtractLootThreshold=1000000000;
                var next=Point(2);wp.Track(next);wp.Sweep=next;
                h.Stats.TotalGained=70000;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;
                action.Update();
                Check(old?a.Objective.Location==next:a.Objective.Location==w,"raid218 outside-room scavenge "+(old?"reproduced":"blocked"));
                if(!old)Check(a.Objective.Status==ObjectiveStatus.Finished&&!wp.Claimed(next),"room planner regains control after pickup");
                (a,w,wp,action,h)=Setup(ghost);a.Squad.Rush=new MarkedRushPort();a.OwnExtractLootThreshold=1;
                h.Stats.TotalGained=70000;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;
                action.Update();
                Check(old?a.Squad.ExtractRequested:!a.Squad.ExtractRequested,"wealth departure "+(old?"original behavior":"deferred until room complete"));
                if(!old)
                {
                    a.Squad.Rush=null;
                    typeof(LootContainerAction).GetMethod("ReevaluateLootDeparture",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{a.Squad});
                    Check(a.Squad.ExtractRequested,"wealth departure rechecked when room is finished");
                }
            }
            Console.WriteLine($"PASS {checks} raid218 loot-action checks, baseline={old}");return;
        }

        if(args.Contains("--corpse-escort"))
        {
            foreach(var ghost in new[]{true,false})
            {
                var(a,w,wp,action,h)=Setup(ghost);
                var mission=Point(999,WaypointCategory.Synthetic);
                a.Squad.Objective.Location=mission;a.Squad.CorpseEscort.Owner=a;
                var next=Point(2);wp.Track(next);wp.Sweep=next;
                h.Stats.TotalGained=50;h.LootTaskRunning=false;
                ((LootItem)w.Target).Item=null;wp.RemoveWaypoint(w.Id);
                action.Update();
                Check(a.Squad.Objective.Location==mission,"real sweep action preserves mission during escort");
                Check(a.Squad.CorpseEscort.Target==next && a.Objective.Location==next,"real action tells escort about next loot");
                Check(a.Objective.Status==ObjectiveStatus.None && !h.LootTaskRunning,"next loot requires walking, no cancelled transfer");
                (a,w,wp,action,h)=Setup(ghost);
                mission=Point(999,WaypointCategory.Synthetic);a.Squad.Objective.Location=mission;
                a.Squad.CorpseEscort.Owner=new Agent{Id=2,Squad=a.Squad};
                next=Point(2);wp.Track(next);wp.Sweep=next;
                h.Stats.TotalGained=50;h.LootTaskRunning=false;((LootItem)w.Target).Item=null;wp.RemoveWaypoint(w.Id);
                action.Update();
                Check(a.Objective.Status==ObjectiveStatus.Finished && h.Stops==0,"second looter finishes transfer normally");
                Check(a.Squad.Objective.Location==mission && !wp.Claimed(next),"second looter cannot hijack mission or begin a new sweep");
            }
            Console.WriteLine($"Escort loot sweep: {checks} checks passed (real action).");return;
        }

        if(args.Contains("--marked-room"))
        {
            MarkedRoomTests.Run(Check,args.Contains("--baseline"));
            Console.WriteLine($"Marked room: {checks} checks passed, baseline={args.Contains("--baseline")}.");
            return;
        }
        if (args.Contains("--raid140"))
        {
            Raid140Tests.Run(Check);
            Console.WriteLine($"Raid140 loot action: {checks} checks passed.");
            return;
        }
        baseline=args.Contains("--baseline");
        if (!baseline)
        {
            foreach (bool ghost in new[] { false, true })
            foreach (var category in new[] { WaypointCategory.LooseLoot, WaypointCategory.ContainerLoot })
            {
                var (bot,point,points,action,handler)=Setup(ghost,category,room:true);
                Check(bot.Objective.Status==ObjectiveStatus.None && (handler==null || handler.Starts==0)
                    && !points.IsClaimedByOther(point.Id,99),
                    "leaving the room after arrival requires another approach before pickup");
                bot.Position=new Vector3(1,0,0);
                points.TryClaim(point.Id,bot.Id);
                bot.Objective.Status=ObjectiveStatus.Looting;
                action.Update();
                Check(bot.LootHandler.Starts==1,
                    "a valid stopped arrival inside the room starts the ordinary transfer even beyond one metre");
                bot.Position=new Vector3(0,0,0);
                bot.LootHandler.LastSessionWallBlocked=true;
                bot.LootHandler.LastSessionFailed=true;
                bot.LootHandler.LootTaskRunning=false;
                action.Update();
                Check(bot.Objective.Status==ObjectiveStatus.None && !points.IsClaimedByOther(point.Id,99),
                    "displacement during transfer releases claim and allows returning to the same stand");
            }
            foreach (bool ghost in new[] { false, true })
            {
                var actor=new Agent { IsDormant=ghost, Squad=new Squad() };
                var point=Point(category:WaypointCategory.ContainerLoot);
                var safe=(LootableContainer)point.Target;
                safe.Id="Lootable_00004"; safe.KeyId="5a0f068686f7745b0d4ea242";
                safe.DoorState=EDoorState.Locked;
                actor.Objective.Location=point;
                var unassigned=new BotLootState(actor,point);
                unassigned.Begin();
                Check(unassigned.IsDone && !unassigned.Success && actor.LootHandler.Starts==0,"unassigned bot cannot open a locked safe");
                actor.UnlockedRooms=new();
                actor.UnlockedRooms.Enqueue(new(){ Door=new(){Id="door_Shoreline_Middle_00018"},Current=point });
                actor.Objective.RoomLootTarget=point;
                actor.Objective.RoomLootStand=feet=>true;
                var assigned=new BotLootState(actor,point);
                assigned.Begin();
                Check(!assigned.IsDone && actor.LootHandler.Starts==1 && actor.LootHandler.SafeAccess?.Invoke()==true,
                    "assigned cottage safe reaches the loot handler for awake and ghost bots");
                actor.Position=new Vector3(20,0,0);
                Check(!actor.LootHandler.SafeAccess(),"moving out of reach revokes access during the session");
            }
        }
        foreach(var ghost in new[]{true,false})foreach(var destroyed in new[]{true,false})Pickup(ghost,destroyed,false);
        if(baseline){Console.WriteLine($"Baseline: {checks} checks, own-pickup stall reproduced awake and Ghost.");return;}
        foreach(var ghost in new[]{true,false})
        {
            Pickup(ghost,false,true);
            // A different bot takes the item while this bot is travelling.
            var(a,w,wp,action,h)=Setup(ghost);action.Deactivate((Entity)a);
            a.Objective.Status=ObjectiveStatus.Failed;((LootItem)w.Target).Item=null;
            a.Objective.SplinterParent=w;a.Objective.ArrivalPath=new[]{new Vector3()};
            Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"abandoned target recovers immediately");
            Check(a.Objective.Location==null && a.Objective.SplinterParent==null && a.Objective.ArrivalPath==null,"all stale agent references released");
            Check(!wp.Claimed(w) && !wp.Tracked(w) && a.Squad.CompletedPoiIds.Contains(w.Id),"missing world target retired");
            Check(!wp.TryClaim(w.Id,a.Id),"removed target cannot be claimed again");
            Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"recovery is idempotent");

            // An unavailable target before the action starts must not launch any pickup session.
            (a,w,wp,action,h)=Setup(ghost);action.Deactivate((Entity)a);((LootItem)w.Target).Item=null;
            a.Objective.Status=ObjectiveStatus.Looting;action.Activate(a);action.Update();
            Check(h.Starts==1 && a.Objective.Location==null,"no session on empty target");

            // Success must still trigger extraction, even if combat starts after the transfer.
            (a,w,wp,action,h)=Setup(ghost);h.Stats.TotalGained=5000;h.LootTaskRunning=false;w.Target.Destroyed=true;
            a.Bot.Memory.HaveEnemy=true;Time.time+=500;action.Update();
            Check(a.Squad.ExtractRequested && a.Objective.Status==ObjectiveStatus.Finished,"successful loot triggers extraction before stale guards");

            // The transfer is recorded but its asynchronous cleanup finishes on the next tick.
            (a,w,wp,action,h)=Setup(ghost);h.Stats.TotalGained=50;((LootItem)w.Target).Item=null;
            action.Update();Check(h.Stops==0 && a.Objective.Status==ObjectiveStatus.Looting,"allow transfer cleanup to finish");
            h.LootTaskRunning=false;action.Update();Check(a.Objective.Status==ObjectiveStatus.Finished,"delayed completion reconciled");

            // Another looter removes the target during our still-running session.
            (a,w,wp,action,h)=Setup(ghost);((LootItem)w.Target).Item=null;action.Update();
            Check(h.Stops==1 && a.Objective.Status==ObjectiveStatus.Failed,"missing target without own pickup cancels");
            LooseLootRecovery.PrepareSquad(a.Squad,wp);Check(a.Objective.Location==null,"cancelled stale target not rearmed");

            // A no-take result on a valid item keeps it in the world for other personalities.
            (a,w,wp,action,h)=Setup(ghost);h.LootTaskRunning=false;h.Stats.LastMaxPerSlotSeen=200;action.Update();
            Check(wp.Tracked(w) && a.ValueSkippedPoiIds.Contains(w.Id),"value skip preserves world item");
            Check(!a.Squad.CompletedPoiIds.Contains(w.Id),"value skip not globally blacklisted");

            foreach (bool stillUseful in new[] {true,false})
            {
                (a,w,wp,action,h)=Setup(ghost,WaypointCategory.Corpse);
                var next=new Agent { Id=2,Squad=a.Squad };
                var extra=new Agent { Id=3,Squad=a.Squad };
                a.Squad.Members.Add(next);
                a.Squad.Members.Add(extra);
                h.ReviewedCorpse=true;
                if (stillUseful) h.Eligible.Add(next.Id);
                h.Stats.UncollectedMedicines=1;
                h.Stats.LastItemsTaken=true;
                h.LootTaskRunning=false;
                action.Update();
                Check(a.ValueSkippedPoiIds.Contains(w.Id) && extra.ValueSkippedPoiIds.Contains(w.Id),
                    "A leftover bandage cannot invite the same looter or a stocked teammate");
                Check(next.ValueSkippedPoiIds.Contains(w.Id)!=stillUseful && a.Squad.CompletedPoiIds.Contains(w.Id)!=stillUseful,
                    "Only an eligible follower keeps the corpse open");
            }
            foreach (bool tookOtherLoot in new[] {true,false})
            {
                (a,w,wp,action,h)=Setup(ghost,WaypointCategory.ContainerLoot);
                var teammate=new Agent { Id=2,Squad=a.Squad };
                a.Squad.Members.Add(teammate);
                h.Stats.UncollectedMedicines=1;
                h.Stats.LastMaxPerSlotSeen=1;
                h.Stats.LastItemsTaken=tookOtherLoot;
                h.LootTaskRunning=false;
                action.Update();
                Check(a.ValueSkippedPoiIds.Contains(w.Id) && !teammate.ValueSkippedPoiIds.Contains(w.Id)
                    && !a.Squad.CompletedPoiIds.Contains(w.Id),"leftover medicine remains available to the squad after the visit");
            }

            foreach(var gained in new[]{0f,50f})
            {
                (a,w,wp,action,h)=Setup(ghost);h.Stats.TotalGained=gained;h.LootTaskRunning=false;h.LastSessionCancelled=true;
                action.Update();Check(a.Objective.Status==(gained>0 ? ObjectiveStatus.Finished : ObjectiveStatus.Failed),"cancel result respects actual transfer");
                Check(!wp.Claimed(w),"cancel result releases claim");
            }
            (a,w,wp,action,h)=Setup(ghost);h.LootTaskRunning=false;((LootItem)w.Target).Item=null;
            action.Update();Check(a.Objective.Status==ObjectiveStatus.Failed,"empty no-take completion is failure");
            (a,w,wp,action,h)=Setup(ghost);Time.time+=211;action.Update();
            Check(h.Stops==1 && a.Objective.Status==ObjectiveStatus.Failed,"running session watchdog retained");

            // An unavailable anchor must not cancel a teammate finishing the same pickup.
            (a,w,wp,action,h)=Setup(ghost);var mate=new Agent { Id=2,Squad=a.Squad };
            a.Squad.Members.Add(mate);mate.Objective.Location=w;mate.Objective.Status=ObjectiveStatus.Moving;
            ((LootItem)w.Target).Item=null;h.Stats.TotalGained=50;h.LootTaskRunning=false;
            Check(LooseLootRecovery.PrepareSquad(a.Squad,wp),"preserve member completing anchor");
            Check(mate.Objective.Location==null && a.Objective.Location==w,"clear only stale follower");
            action.Update();Check(a.Objective.Status==ObjectiveStatus.Finished,"looter completion survives follower cleanup");

            // Missing splinter does not discard a living anchor or another member's session.
            (a,w,wp,action,h)=Setup(ghost);var splinter=Point(3);wp.Track(splinter);
            mate=new Agent { Id=2,Squad=a.Squad };a.Squad.Members.Add(mate);
            mate.Objective.Location=splinter;mate.Objective.SplinterParent=w;mate.Objective.Status=ObjectiveStatus.Failed;
            ((LootItem)splinter.Target).Item=null;
            Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"live anchor remains dispatchable");
            Check(a.Squad.Objective.Location==w && a.Objective.Status==ObjectiveStatus.Looting && h.Stops==0,"teammate session preserved");
            Check(mate.Objective.Location==null,"stale splinter cleared");
        }
        foreach(var category in new[]{WaypointCategory.Exfil,WaypointCategory.Corpse,WaypointCategory.ContainerLoot,WaypointCategory.Synthetic})
        {
            var a=new Agent { Squad=new Squad() };a.Squad.Members.Add(a);var w=Point(9,category);
            a.Objective.Location=w;a.Objective.Status=ObjectiveStatus.Failed;a.Squad.Objective.Location=w;
            var wp=new WaypointSystem();Check(!LooseLootRecovery.PrepareSquad(a.Squad,wp),"other category not blocked");
            Check(a.Objective.Location==w && a.Objective.Status==ObjectiveStatus.Failed,"other category retry preserved");
        }
        PathChainTests.Run(Check);
        Console.WriteLine($"Loot lifecycle: {checks} checks passed (real action, state, recovery and claim methods; engine/handler doubles).");
    }
}
