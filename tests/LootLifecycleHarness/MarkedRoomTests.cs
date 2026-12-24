using System;
using Comfort.Common;
using EFT.Interactive;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks;
using Orbit.Tasks.Actions;
using UnityEngine;
using UnityEngine.AI;

static class MarkedRoomTests
{
    static Waypoint Item(WaypointSystem wp, int id, float value, float x, float y=0, bool fits=true)
    {
        var loot=new LootItem { Item=new TestItem { Price=value,PerSlot=value,Fits=fits } };
        var w=new Waypoint(id,WaypointCategory.LooseLoot,"valuable",new(x,y,0),1,new(),new(),loot);
        wp.Track(w);return w;
    }
    static (Agent a,Waypoint gold,WaypointSystem wp,LootContainerAction action,OrbitLootHandler h) Setup(bool ghost, bool solo=false)
    {
        Time.time=246;NavMesh.Path=(a,b)=>(NavMeshPathStatus.PathComplete,new[]{a,b});
        Singleton<OrbitManager>.Instance=new();
        Orbit.ServerConfig.Loot.SoloLootExtractChancePct=solo?100:0;
        var a=new Agent { Id=1,IsDormant=ghost,Squad=new Squad(),OwnExtractLootThreshold=999220 };
        a.Squad.Members.Add(a);
        if(solo) a.Squad.Members.Add(new Agent { Id=2,Squad=a.Squad,OwnExtractLootThreshold=20000000 });
        var wp=new WaypointSystem();var gold=Item(wp,1,8000000,0);
        a.Objective.Location=gold;a.Objective.Status=ObjectiveStatus.Looting;a.Squad.Objective.Location=gold;
        wp.TryClaim(gold.Id,a.Id);
        var data=new AgentData();data.Entities.Values.Add(a);var action=new LootContainerAction(data,wp,0);
        action.Activate(a);action.Update();
        return(a,gold,wp,action,a.Player.gameObject.GetComponent<OrbitLootHandler>());
    }
    static void Complete(Agent a,LootContainerAction action,OrbitLootHandler h,float price)
    {
        h.Stats.TotalGained+=price;h.LootTaskRunning=false;
        ((LootItem)a.Objective.Location.Target).Item=null;
        action.Update();
    }
    internal static void Run(Action<bool,string> check, bool baseline)
    {
        foreach(var ghost in new[]{false,true}) foreach(var solo in new[]{false,true})
        {
            var(a,gold,wp,action,h)=Setup(ghost,solo);
            var caseItem=Item(wp,2,415000,1.66f);var second=Item(wp,3,200000,3);
            Item(wp,4,1000000,2,3); // Upstairs.
            Item(wp,5,900000,11); // Outside the fixed room radius.
            Item(wp,6,700000,2,0,false); // No inventory space.
            Item(wp,7,25000,1); // Not worth delaying departure.
            Complete(a,action,h,8000000);
            if(baseline)
            {
                check(a.LootExtractSweep==null && (a.Squad.ExtractRequested||a.SoloExtractRequested),"HEAD reproduces immediate departure despite nearby injector case");
                continue;
            }
            check(a.Objective.Location==caseItem && a.Objective.Status==ObjectiveStatus.None,"8M pickup chains injector case before departure");
            check((solo?a.SoloExtractRequested:a.Squad.ExtractRequested)&&a.LootExtractSweep!=null,"departure stays armed");
            check(a.Squad.Objective.Location==(solo?gold:caseItem),"solo sweep does not redirect teammates");
            check(wp.Claimed(caseItem)&&!wp.Claimed(gold),"only next item claimed");
            for(int i=0;i<10;i++) { action.UpdateScore(0);action.Update();check(a.LootExtractSweep.Maintain(wp),"walking sweep stays pinned across ticks"); }
            check(h.Starts==1,"no pickup until actual arrival");
            a.Position=caseItem.Position;a.Objective.Status=ObjectiveStatus.Looting;action.Update();
            check(h.DormantMode==ghost,"same inventory pipeline awake and Ghost");
            Complete(a,action,h,415000);
            check(a.Objective.Location==second,"next nearby valuable also collected");
            a.Position=second.Position;a.Objective.Status=ObjectiveStatus.Looting;action.Update();
            Complete(a,action,h,200000);
            check(a.LootExtractSweep==null&&a.Squad.LootExtractSweep==null,"collection exhausted, no guard wait");
            check(a.Objective.Status==ObjectiveStatus.Finished&&(solo?a.SoloExtractRequested:a.Squad.ExtractRequested),"extract immediately after valuables");
            check(!wp.Claimed(second)&&a.IsDormant==ghost,"cleanup without forced wake");
        }
        if(baseline)return;
        foreach(var stop in new[]{"deadline","enemy","underfire","sain","ghost-fight","emergency","time-extract","death","external-order","failed","left-room"})
        {
            var(a,gold,wp,action,h)=Setup(true);var next=Item(wp,2,415000,2);Complete(a,action,h,8000000);
            var sweep=a.LootExtractSweep;
            a.Objective.Status=ObjectiveStatus.Looting;action.Update();
            switch(stop)
            {
                case "deadline":Time.time+=46;break;
                case "enemy":a.Bot.Memory.HaveEnemy=true;break;
                case "underfire":a.Bot.Memory.IsUnderFire=true;break;
                case "sain":a.IsActive=false;break;
                case "ghost-fight":a.Squad.GhostFightUntil=Time.time+20;break;
                case "emergency":a.SoloExtractIsEmergency=true;break;
                case "time-extract":a.Squad.ExtractRequestedReason="raid time low";break;
                case "death":a.Squad.Members.Remove(a);break;
                case "external-order":a.Objective.Location=gold;break;
                case "failed":a.Objective.Status=ObjectiveStatus.Failed;break;
                case "left-room":a.Position=new(12,0,0);break;
            }
            check(!sweep.Maintain(wp)&&a.LootExtractSweep==null&&a.Squad.LootExtractSweep==null,"cancel grace: "+stop);
            check(!wp.Claimed(next)&&a.Squad.ExtractRequested,"release claim, retain departure: "+stop);
            if(stop!="external-order") check(!h.LootTaskRunning,"cancel running pickup: "+stop);
        }
        foreach(var obstacle in new[]{"partial","long","stairs","closed-door","missing-manager","claimed","blacklisted","value-skipped","per-slot"})
        {
            var(a,gold,wp,action,h)=Setup(false);var next=Item(wp,2,415000,2);
            switch(obstacle)
            {
                case "partial":NavMesh.Path=(a,b)=>(NavMeshPathStatus.PathPartial,new[]{a,b});break;
                case "long":NavMesh.Path=(a,b)=>(NavMeshPathStatus.PathComplete,new[]{a,new Vector3(20,0,0),b});break;
                case "stairs":NavMesh.Path=(a,b)=>(NavMeshPathStatus.PathComplete,new[]{a,new Vector3(1,3,0),b});break;
                case "closed-door":Singleton<OrbitManager>.Instance.DoorSystem.Doors.Add(new Door{DoorState=EDoorState.Locked,Collider=new Collider{bounds=new Bounds{Blocking=true}}});break;
                case "missing-manager":Singleton<OrbitManager>.Instance=null;break;
                case "claimed":wp.TryClaim(next.Id,7);break;
                case "blacklisted":a.Squad.CompletedPoiIds.Add(next.Id);break;
                case "value-skipped":a.ValueSkippedPoiIds.Add(next.Id);break;
                case "per-slot":((LootItem)next.Target).Item.PerSlot=1;break;
            }
            Complete(a,action,h,8000000);
            check(a.Squad.ExtractRequested&&a.LootExtractSweep==null,"no grace for invalid target: "+obstacle);
        }
        {
            var(a,gold,wp,action,h)=Setup(false);var first=Item(wp,2,415000,8);Item(wp,3,200000,16);
            Complete(a,action,h,8000000);a.Position=first.Position;a.Objective.Status=ObjectiveStatus.Looting;action.Update();Complete(a,action,h,415000);
            check(a.LootExtractSweep==null,"fixed origin prevents chained drift into next area");
        }
        {
            var(a,gold,wp,action,h)=Setup(true);for(int i=2;i<11;i++)Item(wp,i,500000-i*1000,i*.5f);
            Complete(a,action,h,8000000);
            var count=0;while(a.LootExtractSweep!=null&&count<20){count++;a.Objective.Status=ObjectiveStatus.Looting;action.Update();Complete(a,action,h,100000);}
            check(count==6&&a.Squad.ExtractRequested,"six extra targets maximum, no renewal on pickup");
        }
        {
            var(a,gold,wp,action,h)=Setup(false);Item(wp,2,415000,2);a.Squad.ExtractRequested=true;a.Squad.ExtractRequestedReason="all mains done";
            Complete(a,action,h,8000000);check(a.LootExtractSweep==null,"existing non-loot departure never extended");
        }
        Orbit.ServerConfig.Loot.SoloLootExtractChancePct=0;
    }
}
