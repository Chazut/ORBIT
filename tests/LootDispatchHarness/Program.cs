using System;
using System.Linq;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

static class Program
{
    static int checks;
    static bool baseline;
    static void Check(bool ok,string message) { checks++;if(!ok)throw new Exception(message); }
    static Waypoint Point(int id,WaypointCategory category=WaypointCategory.LooseLoot,float x=0)
        =>new(id,category,"fixture",new(x,23,0),25,new(),new(),null);
    static (Squad s,WaypointSystem wp,GotoObjectiveStrategy strategy,Waypoint anchor) Setup(bool ghost=true,int size=3)
    {
        Time.time=400;Log.Messages.Clear();
        var anchor=Point(335);var s=new Squad();s.Objective.Location=anchor;
        s.Objective.Status=SquadObjectiveState.Active;s.Objective.StartTime=Time.time;s.Objective.Duration=500;
        s.MainObjectives.Add(new MainObjective{Type=MainObjectiveType.LootValue,LootValueEnteredAt=350,CellCoords=new(8,3),Position=new(0,0,0)});
        for(int i=0;i<size;i++)
        {
            var a=new Agent{Id=i,Squad=s,IsDormant=ghost,Position=anchor.Position};
            a.ValueSkippedPoiIds.Add(anchor.Id);a.Objective.Location=anchor;
            a.Objective.Status=ObjectiveStatus.Finished;s.Members.Add(a);
        }
        // craink/Katto have no local splinter left; Zmyh remains Finished at the anchor.
        s.Members[1%size].Objective.SplinterParent=anchor;
        var wp=new WaypointSystem{Next=Point(1353,WaypointCategory.Synthetic,45)};
        return(s,wp,new GotoObjectiveStrategy(wp),anchor);
    }
    static void Craink(bool ghost)
    {
        var(s,wp,st,a)=Setup(ghost);
        st.Tick(s);
        if(baseline)
        {
            Check(wp.Requests==0,"baseline keeps the expired local loot anchor");
            Check(Math.Abs(s.Objective.Duration-137.4223f)<.01f,"baseline arms 137 seconds");
            Time.time+=120;st.Tick(s);
            Check(wp.Requests==0 && s.Members[0].Objective.Location==null,"baseline still idle two minutes later");
            return;
        }
        Check(wp.Requests==1 && s.Objective.Location==wp.Next,"wider selection happens in the same tick");
        Check(!s.MainObjectives[0].Completed,"local exhaustion does not mark the main complete");
        Check(!s.CompletedPoiIds.Contains(a.Id) && s.ConsecutiveFailedDispatches==0,"no false anchor completion/failure");
        st.Tick(s);
        Check(s.Members.All(m=>m.Objective.Location==wp.Next),"all members receive the new travel target");
        Check(s.Members.All(m=>m.IsDormant==ghost),"no wake or sleep introduced");
    }
    static void Main(string[] args)
    {
        if(args.Contains("--stalled")){StalledObjectiveTests.Run(Check);Console.WriteLine($"Stalled objectives: {checks} checks passed.");return;}
        if(args.Contains("--boss-loot")){BossEscortTests.Run(Check);Console.WriteLine($"Boss loot integration: {checks} checks passed.");return;}
        if(args.Contains("--squad-loot-wait")){SquadLootWaitTests.Run(Check);Console.WriteLine($"Squad loot wait: {checks} checks passed.");return;}
        if(args.Contains("--lowich")){LowichTests.Run(Check);Console.WriteLine($"Lowich: {checks} checks passed.");return;}
        if(args.Contains("--corpse-escort")){CorpseEscortTests.Run(Check);Console.WriteLine($"Corpse escort: {checks} checks passed.");return;}
        if(args.Contains("--dispatch-backoff")){DispatchBackoffTests.Run(Check);Console.WriteLine($"Dispatch backoff: {checks} checks passed.");return;}
        if(args.Contains("--marked-room")){MarkedRoomDispatchTests.Run(Check);Console.WriteLine($"Marked room dispatch: {checks} checks passed.");return;}
        if(args.Contains("--blast-baseline")){OwnKillTests.Baseline(Check);Console.WriteLine("Baseline reproduced: unreached own-kill corpse is falsely completed on forced timer expiry.");return;}
        if(args.Contains("--member-doors")){MemberDoorTests.Run(Check);Console.WriteLine($"Member door dispatch: {checks} checks passed.");return;}
        if(args.Contains("--synthetic-loop")){SyntheticLoopTests.Run(Check);Console.WriteLine($"Synthetic loops: {checks} checks passed.");return;}
        baseline=args.Contains("--baseline");Craink(true);Craink(false);
        if(baseline){Console.WriteLine($"Baseline reproduced: {checks} checks.");return;}
        foreach(var ghost in new[]{true,false})
        {
            // Live teammate work, including None with a valid target, must never be abandoned.
            foreach(var status in new[]{ObjectiveStatus.None,ObjectiveStatus.Moving,ObjectiveStatus.Looting,ObjectiveStatus.Extracting,ObjectiveStatus.Failed})
            {
                var(s,wp,st,a)=Setup(ghost);s.Members[2].Objective.Status=status;
                st.Tick(s);Check(wp.Requests==0,$"wait for {status}, ghost={ghost}");
            }
            foreach(var blocker in new[]{"inactive","enemy","fire","transfer","ghostfight","resume","solo"})
            {
                var(s,wp,st,a)=Setup(ghost);var m=s.Members[2];
                switch(blocker)
                {
                    case "inactive":m.IsActive=false;break;
                    case "enemy":m.Bot.Memory.HaveEnemy=true;break;
                    case "fire":m.Bot.Memory.IsUnderFire=true;break;
                    case "transfer":m.LootHandler=new(){LootTaskRunning=true};break;
                    case "ghostfight":s.GhostFightUntil=Time.time+20;break;
                    case "resume":s.PreInterruptObjectiveLocation=Point(45);break;
                    case "solo":m.SoloExtractRequested=true;m.SoloExtractTarget=Point(55,WaypointCategory.Exfil,75);break;
                }
                st.Tick(s);Check(wp.Requests==0,$"preserve {blocker}, ghost={ghost}");
            }
        }
        {
            var(s,wp,st,a)=Setup();s.Members[2].Objective.Status=ObjectiveStatus.Looting;
            st.Tick(s);var logs=Log.Messages.Count(x=>x.Contains("assigned objective ") && !x.Contains("Waypoint("));
            for(int i=0;i<10;i++){Time.time+=.1f;st.Tick(s);}
            Check(wp.Requests==0,"no recheck while teammate loots");
            Check(Log.Messages.Count(x=>x.Contains("assigned objective ") && !x.Contains("Waypoint("))==logs,"no repeated empty assignment logs");
            s.Members[2].Objective.Status=ObjectiveStatus.Finished;st.Tick(s);
            Check(wp.Requests==1,"proceed immediately after final teammate finishes");
        }
        {
            var(s,wp,st,a)=Setup();wp.Next=null;
            st.Tick(s);Check(wp.Requests==1,"first empty global search");
            s.Objective.Duration=0; // an already expired timer must not bypass backoff
            for(int i=0;i<19;i++){Time.time=400+i*.1f;st.Tick(s);}
            Check(wp.Requests==1,"empty result cannot spin via timer expiry");
            Time.time=402;st.Tick(s);Check(wp.Requests==2,"bounded retry after two seconds");
            Check(!s.MainObjectives[0].Completed && s.ConsecutiveFailedDispatches==0,"empty result is not completion/path failure");
        }
        {
            var(s,wp,st,a)=Setup();wp.OnRequest=q=>q.CompletedPoiIds.Contains(a.Id)?Point(9,WaypointCategory.ContainerLoot,40):a;
            st.Tick(s);Check(wp.Requests==2 && s.Objective.Location.Id==9,"existing just-visited repick escape preserved");
            Check(s.CompletedPoiIds.Contains(a.Id) && !s.MainObjectives[0].Completed,"only exhausted anchor consumed");
        }
        {
            var(s,wp,st,a)=Setup(size:1);st.Tick(s);
            Check(wp.Requests==1,"all locally exhausted, no Finished member needed");
            Check(s.ConsecutiveFailedDispatches==0,"all-exhausted active squad is not an en-route failure");
        }
        {
            var(s,wp,st,a)=Setup();wp.Roam=Point(77,WaypointCategory.ContainerLoot,20);
            st.Tick(s);Check(wp.Requests==0 && s.Members[0].Objective.Location==wp.Roam,"new local loot keeps the member busy");
        }
        {
            var (s,wp,st,_)=Setup(false);
            var point=Point(50,WaypointCategory.Quest);
            s.MainObjectives.Clear();
            s.Objective.Location=point;
            foreach(var member in s.Members){ member.Objective.Location=point; member.Objective.SplinterParent=null; }
            var leader=s.Members[0];
            leader.Objective.Status=ObjectiveStatus.Moving;
            st.Tick(s);
            Check(s.CompletedPoiIds.Contains(point.Id) && s.Objective.Status==SquadObjectiveState.Wait,
                "another member reached the shared quest trigger");
            leader.Objective.Status=ObjectiveStatus.Failed;
            for(int i=0;i<3;i++) st.Tick(s);
            Check(leader.Objective.Status==ObjectiveStatus.Failed && s.Objective.Location==point,
                "a missed trigger after squad completion is neither retried nor counted as a personal arrival");
            s.CompletedPoiIds.Clear();
            st.Tick(s);
            Check(leader.Objective.Status==ObjectiveStatus.None,"a quest without completion evidence still retries");
        }
        foreach(var category in new[]{WaypointCategory.Quest,WaypointCategory.Exfil})
        {
            var(s,wp,st,a)=Setup();var anchor=Point(21,category);s.Objective.Location=anchor;
            foreach(var m in s.Members){m.Objective.Location=anchor;m.Objective.SplinterParent=null;m.ValueSkippedPoiIds.Add(anchor.Id);}
            st.Tick(s);Check(wp.Requests==0,$"preserve {category} wait");
        }
        {
            var(s,wp,st,a)=Setup();s.MainObjectives[0].Type=MainObjectiveType.Kills;s.MainObjectives[0].KillsRoamStartedAt=300;
            st.Tick(s);Check(wp.Requests==0,"kills roam nulls do not signal loot exhaustion");
        }
        {
            var(s,wp,st,a)=Setup();s.ExtractRequested=true;wp.Exfil=Point(44,WaypointCategory.Exfil,70);
            st.Tick(s);Check(wp.Requests==0 && s.Objective.Location==wp.Exfil,"normal extraction selection preserved");
        }
        {
            var(s,wp,st,a)=Setup();s.CombatCallerMemberIdx=2;
            st.Tick(s);Check(wp.Requests==0,"combat rally stays in control");
        }
        {
            // A claim on a fresh corpse must be preserved, even if arrival marked its owner Finished.
            var(s,wp,st,a)=Setup();var corpse=Point(66,WaypointCategory.Corpse);s.Objective.Location=corpse;
            foreach(var m in s.Members){m.Objective.Location=null;m.Objective.SplinterParent=null;m.Objective.Status=ObjectiveStatus.None;}
            s.Members[2].OwnKillCorpseIds.Add(corpse.Id);wp.AddCorpse(corpse);
            wp.Claims.Add(corpse.Id);
            st.Tick(s);
            Check(s.Members[0].Objective.Location==null && s.Members[1].Objective.Location==null,"followers yield the reserved corpse");
            Check(wp.Requests==0,"pending corpse claim never shortcuts guard wait");
        }
        {
            var(s,wp,st,a)=Setup();s.Members[2].Objective.Status=ObjectiveStatus.Looting;
            st.Tick(s);wp.Roam=Point(88,WaypointCategory.ContainerLoot,20);Time.time+=.2f;st.Tick(s);
            Check(s.Members[0].Objective.Location==wp.Roam && wp.Requests==0,"empty members can take newly available loot while waiting");
        }
        foreach(var ghost in new[]{true,false})
        {
            var(s,wp,st,a)=Setup(ghost,size:2);var exit=Point(44,WaypointCategory.Exfil);
            s.ExtractRequested=true;s.Objective.Location=exit;
            foreach(var m in s.Members){m.Objective.Location=null;m.Objective.SplinterParent=null;m.Objective.Status=ObjectiveStatus.None;m.Objective.ExfilOutsideTriggerSince=20;}
            st.Tick(s);
            Check(s.Members.All(m=>m.Objective.Location==exit && m.Objective.Status==ObjectiveStatus.None),"new nearby exit dispatch requires navigation and trigger validation");
            Check(s.Members.All(m=>m.Objective.ExfilOutsideTriggerSince<0),"new exfil dispatch resets previous outside wait");
            s.Members[0].Objective.Status=ObjectiveStatus.Moving;s.Members[0].Objective.ExfilOutsideTriggerSince=400;
            st.Tick(s);
            Check(s.Members[0].Objective.Status==ObjectiveStatus.Moving && s.Members[0].Objective.ExfilOutsideTriggerSince==400,"ongoing exfil approach retains its status and timer");
        }
        OwnKillTests.Run(Check);
        LowichTests.Run(Check);
        // Exfil selection is covered by the dedicated current harness.
        DispatchBackoffTests.Run(Check);
        {
            var (s,wp,strategy,anchor)=Setup(size:2);
            foreach(var a in s.Members)a.SoloExtractRequested=true;
            Time.time=700;
            Check(GotoObjectiveStrategy.CheckSoloSuspension(s),"all solo departures suspend shared watchdog");
            Check(s.CorpseWatchdogSince==700 && s.Objective.Location==anchor,"suspended objective retained without blacklist");
            var logged=Log.Messages.Count;
            for(var n=0;n<100;n++)GotoObjectiveStrategy.CheckSoloSuspension(s);
            Check(Log.Messages.Count==logged,"suspension logged once");
            s.Members[0].SoloExtractRequested=false;
            Check(!GotoObjectiveStrategy.CheckSoloSuspension(s),"recovered member resumes shared objective");
            Check(!s.ObjectiveSuspendedForSoloExtraction && s.Objective.Location==anchor,"resume retains original target");
        }
        Console.WriteLine($"Loot dispatch: {checks} checks passed (actual UpdateAgents, completion and selection code).");
    }
}
