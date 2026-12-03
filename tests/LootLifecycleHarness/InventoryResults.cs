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
        return n;
    }
}
