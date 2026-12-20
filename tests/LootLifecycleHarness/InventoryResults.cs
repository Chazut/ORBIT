using System;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Tasks.Actions;
using UnityEngine;

static partial class InventoryRegression
{
    internal static int Run()
    {
        int n=0;void Check(bool value,string why){n++;if(!value)throw new Exception(why);}
        (Agent a,BotLootState s,OrbitLootHandler h) Create(bool ghost)
        {
            Time.time=10;var a=new Agent {IsDormant=ghost,Squad=new()};a.Squad.Members.Add(a);
            var w=new Orbit.Navigation.Waypoint(1,Orbit.Navigation.WaypointCategory.ContainerLoot,"corpse fixture",new(1,2,3),1,new(),new(),new EFT.Interactive.LootableContainer());
            var s=new BotLootState(a,w);s.Begin();return(a,s,a.LootHandler);
        }
        foreach(bool ghost in new[]{false,true})foreach(bool took in new[]{false,true})
        {
            var(a,s,h)=Create(ghost);if(took)h.Stats.TotalGained=50;h.LastSessionFailed=true;h.LootTaskRunning=false;s.Tick();
            Check(s.IsDone&&!s.Success&&s.ItemsTaken==took,"refused transfer never completes a search, even partial loot");
            (a,s,h)=Create(ghost);h.LootTaskRunning=false;s.Tick();Check(s.IsDone&&s.Success,"legitimately empty inspection is still successful");
            (a,s,h)=Create(ghost);h.Stats.LastItemsTaken=true;h.LootTaskRunning=false;s.Tick();
            Check(s.Success&&s.ItemsTaken,"confirmed pickup does not depend on positive net inventory value");
            (a,s,h)=Create(ghost);if(took)h.Stats.TotalGained=50;h.LastSessionFailed=h.LastSessionRetryable=true;h.LootTaskRunning=false;s.Tick();
            Check(!s.IsDone&&h.Starts==1,"transient refusal keeps target pending");Time.time+=1;s.Tick();Check(h.Starts==1,"retry respects backoff");
            Time.time+=1;s.Tick();Check(h.Starts==2&&h.LootTaskRunning,"retry resumes same target");h.LootTaskRunning=false;s.Tick();
            Check(s.Success&&s.ItemsTaken==took,"recovered inspection preserves partial pickup from before retry");
            (a,s,h)=Create(ghost);for(int i=0;i<4;i++)
            {h.LastSessionFailed=h.LastSessionRetryable=true;h.LootTaskRunning=false;s.Tick();Time.time+=2;if(i<3)s.Tick();}
            Check(s.IsDone&&!s.Success&&h.Starts==4,"three retries maximum, never falsely completed");
            (a,s,h)=Create(ghost);h.LastSessionFailed=h.LastSessionRetryable=true;h.LootTaskRunning=false;s.Tick();
            a.Bot.Memory.HaveEnemy=true;s.Tick();Check(s.IsDone&&!s.Success&&h.Starts==1,"combat cancels a waiting retry immediately");
        }
        {
            var (a,s,h) = Create(false);
            h.LastSessionFailed = h.LastSessionRetryable = true;
            h.Stats.LastItemsTaken = true;
            h.LootTaskRunning = false;
            s.Tick();
            // Customs: a new treatment started between two inventory attempts.
            for (int i = 0; i < 12; i++)
            {
                Time.time += 2f;
                a.PatrolCare.OwnsTreatment = i < 4;
                a.Bot.Medecine.Using = i >= 4 && i < 8;
                a.Player.HandsController = i >= 8 ? new EFT.TreatmentHands() : null;
                s.Tick();
                Check(!s.IsDone && h.Starts == 1, "treatment must not spend any inventory attempts");
            }
            a.Player.HandsController = null;
            s.Tick();
            Check(h.Starts == 2 && h.LootTaskRunning, "retry the same search once hands are free");
            h.LootTaskRunning = false;
            s.Tick();
            Check(s.Success && s.ItemsTaken, "preserve transfers across treatment");

            (a,s,h) = Create(false);
            h.LastSessionFailed = h.LastSessionRetryable = true;
            h.LootTaskRunning = false;
            s.Tick();
            a.Bot.Medecine.Using = a.Bot.Memory.IsUnderFire = true;
            Time.time += 3f;
            s.Tick();
            Check(s.IsDone && s.InterruptedByCombat && h.Starts == 1, "combat interrupts a medical wait");
        }
        foreach (bool alreadyAwake in new[] { false, true })
        {
            var (a,s,h) = Create(false);
            h.Stats.LastItemsTaken = true;
            for (int i = 0; i < 3; i++)
            {
                h.LastSessionFailed = h.LastSessionRetryable = true;
                h.LootTaskRunning = false;
                s.Tick();
                a.Player.InventoryController.HasEvents = true;
                Time.time += 3f;
                s.Tick();
                Check(h.Starts == i + 1, "post-medical equip must finish before the next retry");
                a.Player.InventoryController.HasEvents = false;
                a.IsDormant = i == 2;
                s.Tick();
            }
            Check(h.Starts == 4 && h.DormantMode, "last ordinary retry can start asleep");
            h.LastSessionFailed = h.LastSessionRetryable = true;
            h.LootTaskRunning = false;
            // LEKKER needed a physical drop on the final retry. Wake can race the action tick.
            a.IsDormant = h.NeedsAwakeInventory = !alreadyAwake;
            s.Tick();
            Check(!s.IsDone && h.HoldAwakeForInventory, "preserve one awake continuation on either side of the wake");
            Time.time += 3f;
            if (!alreadyAwake)
            {
                s.Tick();
                Check(h.Starts == 4, "physical operation never restarts on a sleeping body");
                a.IsDormant = h.NeedsAwakeInventory = false;
            }
            s.Tick();
            Check(h.Starts == 5 && !h.DormantMode && h.HoldAwakeForInventory, "keep physical retry awake during search delays");
            h.LootTaskRunning = false;
            h.LastSessionFailed = h.LastSessionRetryable = alreadyAwake;
            s.Tick();
            Check(s.IsDone && s.ItemsTaken && s.Success != alreadyAwake && !h.HoldAwakeForInventory,
                "resume only once and release wake protection on success or final failure");
        }
        return n;
    }
}
