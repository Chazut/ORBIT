using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class SniperShiftTests
{
    static int checks;
    static readonly List<string> allLogs=new();
    static void Check(bool v,string why){checks++;if(!v)throw new Exception(why);}
    static void Tick(Squad s,WaypointSystem w,bool combat=false){Time.time+=.25f;Time.frameCount++;w.TickRush(s,combat);w.PumpWork();}
    static void WaitMove(Squad s,WaypointSystem w,MainObjective m){for(int i=0;i<400&&!m.Rush.Sniper.IsPostShift(s.Leader);i++)Tick(s,w);}
    static void Arrive(Squad s,WaypointSystem w){s.Leader.Position=s.Leader.Objective.Location.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;Tick(s,w);}
    static (Squad,WaypointSystem,MainObjective) Setup(bool ghost=false){allLogs.AddRange(Log.Messages);Log.Messages.Clear();return SniperAlertTests.Setup(ghost,240);}
    internal static void Run()
    {
        foreach(var ghost in new[]{false,true})
        {
            var(s,w,m)=Setup(ghost);var a=s.Leader;var anchor=m.Position;var started=m.CampStartedAt;
            var follower=new Agent{Squad=s,Position=anchor+new Vector3(3,0,3)};s.Members.Add(follower);
            for(int i=0;i<100;i++)Tick(s,w);
            Check(!m.Rush.Sniper.IsPostShift(a),"no early reposition");
            var guard=follower.Objective.Location;WaitMove(s,w,m);
            Check(m.Rush.Sniper.IsPostShift(a)&&m.Rush.Status=="changing post","occasional move starts");
            Check(!SniperCombat.HasLease(a.Bot),"walking has no stationary combat lease");
            var goal=a.Objective.Location;var post=goal.Position;var held=m.CampElapsed;
            Check(Math.Abs(post.y-anchor.y)<.01f&&(post-anchor).magnitude>=3,"different post on same roof");
            Check(m.Rush.Sniper.AllowPostShiftPath(a,post,[a.Position,post],NavMeshPathStatus.PathComplete),"actual queue path accepted");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,[a.Position,a.Position+new Vector3(0,-3,0),post],NavMeshPathStatus.PathComplete),"same endpoint with stair detour rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,[a.Position,a.Position+new Vector3(20,0,0),post],NavMeshPathStatus.PathComplete),"detour off roof rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,[a.Position,post],NavMeshPathStatus.PathPartial),"partial queue result rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,null,NavMeshPathStatus.PathComplete),"null queue result rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,[post],NavMeshPathStatus.PathComplete),"one corner rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post+new Vector3(0,3,0),[a.Position,post],NavMeshPathStatus.PathComplete),"resnapped target on wrong floor rejected");
            Check(!m.Rush.Sniper.AllowPostShiftPath(a,post,[a.Position,post+new Vector3(0,0,2)],NavMeshPathStatus.PathComplete),"wrong endpoint rejected");
            Check(m.Rush.Sniper.AllowPostShiftPath(follower,post,[anchor,anchor+new Vector3(0,-3,0),post],NavMeshPathStatus.PathComplete),"unrelated follower route untouched");
            for(int i=0;i<6;i++){Tick(s,w);Check(a.Objective.Location==goal,"route is not reissued every tick");}
            Arrive(s,w);
            Check(m.Rush.Status=="holding"&&m.Position.Equals(post),"arrival commits new post");
            Check(m.CampElapsed>=held&&m.CampStartedAt==started,"camp timer never restarts");
            Check(SniperCombat.HasLease(a.Bot),"combat lease restored at new post");
            Check(follower.Objective.Location==guard,"follower guard not forced to follow patrol");
            for(int moves=0;moves<2;moves++){WaitMove(s,w,m);Check((a.Objective.Location.Position-anchor).magnitude<=12,"successive positions bounded by original roof");Arrive(s,w);}
            for(int i=0;i<1200&&!m.Completed;i++){Tick(s,w);if(m.Rush.Sniper.IsPostShift(a))Arrive(s,w);}
            Check(m.Completed&&m.CampElapsed>=240&&m.CampElapsed<241,"repeated moves do not extend duration");
        }
        foreach(var kind in new[]{"height","stairs","radius","partial","view","truncated"})
        {
            var(s,w,m)=Setup();var post=m.Position;var order=s.Leader.Objective.Location;
            if(kind=="height")NavMesh.SampleQuery=(p,r)=>(true,p+new Vector3(0,3,0));
            if(kind=="stairs")NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,a+new Vector3(0,-3,0),b];return true;};
            if(kind=="radius")NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,a+new Vector3(25,0,0),b];return true;};
            if(kind=="partial")NavMesh.Result=_=>NavMeshPathStatus.PathPartial;
            if(kind=="view")Physics.Blocked=true;
            if(kind=="truncated")NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=Enumerable.Repeat(a,64).ToArray();p.corners[63]=b;return true;};
            for(int i=0;i<220;i++)Tick(s,w);
            Check(m.Rush.Status=="holding"&&m.Position.Equals(post)&&s.Leader.Objective.Location==order,"reject unsafe candidate: "+kind);
            Check(Log.Messages.Any(x=>x.Contains("state=skipped reason=no-safe-post")),"bounded rejection logged: "+kind);
        }
        {
            var(s,w,m)=Setup();var cover=m.Position+new Vector3(5,0,0);
            w.TestShiftCovers=[new(cover,new Vector3(0,0,1),CoverCategory.Hard,CoverLevel.Sit)];WaitMove(s,w,m);
            Check(s.Leader.Objective.Location.Position.Equals(cover),"native cover with open view preferred");
            Check(Log.Messages.Any(x=>x.Contains("reason=cover-and-view")),"cover choice logged");
        }
        foreach(var kind in new[]{"combat","wound","reload","transfer","enemy","fire"})
        {
            var(s,w,m)=Setup();var a=s.Leader;WaitMove(s,w,m);var before=MovementSystem.ShiftStops;
            if(kind=="wound")a.LastHpDropTime=Time.time;
            if(kind=="reload")a.Bot.WeaponManager.Reload.Reloading=true;
            if(kind=="transfer")a.InFlight=true;
            if(kind=="enemy")a.Bot.Memory.HaveEnemy=true;
            if(kind=="fire")a.Bot.Memory.IsUnderFire=true;
            Tick(s,w,kind=="combat");
            Check(!m.Rush.Sniper.IsPostShift(a)&&a.Objective.Location==null,"priority cancels patrol: "+kind);
            Check(MovementSystem.ShiftStops>before,"pending movement invalidated: "+kind);
            Check(!m.Completed,"priority preserves camp: "+kind);
            if(kind!="combat")
            {
                var transfer=new Waypoint(997,WaypointCategory.Corpse,"native transfer",a.Position,1,new(),new(),null);
                a.Objective.Location=transfer;
                for(int i=0;i<12;i++)Tick(s,w);
                Check(a.Objective.Location==transfer&&!m.Rush.Sniper.IsPostShift(a),"does not reclaim movement while priority persists: "+kind);
            }
        }
        {
            var(s,w,m)=Setup();WaitMove(s,w,m);var a=s.Leader;var pos=a.Position;
            for(int i=0;i<20;i++)Tick(s,w);
            Check(!m.Rush.Sniper.IsPostShift(a)&&m.Rush.Status=="holding"&&a.Position.Equals(pos),"stalled optional move stays put without teleport");
            Check(Log.Messages.Any(x=>x.Contains("reason=blocked-or-timeout")),"blocked move logged");
            var held=m.CampElapsed;for(int i=0;i<100;i++)Tick(s,w);
            Check(m.CampElapsed>held&&!m.Rush.Sniper.IsPostShift(a),"cooldown after failure while holding continues");
        }
        {
            var(s,w,m)=Setup();WaitMove(s,w,m);s.ExtractRequested=true;Tick(s,w);
            Check(m.Completed&&!m.Rush.Sniper.IsPostShift(s.Leader)&&!SniperCombat.HasLease(s.Leader.Bot),"extraction cancels move and lease");
        }
        {
            allLogs.AddRange(Log.Messages);Log.Messages.Clear();var(s,w,m)=SniperAlertTests.Setup(false,50);for(int i=0;i<220&&!m.Completed;i++)Tick(s,w);
            Check(m.Completed&&!Log.Messages.Any(x=>x.Contains("SNIPER REPOSITION:")&&x.Contains("state=moving")),"no last-second reposition on short camp");
        }
        {
            var(s,w,m)=Setup();WaitMove(s,w,m);s.Leader.Bot.IsDead=true;s.Leader.IsActive=false;Tick(s,w);
            Check(m.Completed&&!SniperCombat.HasLease(s.Leader.Bot),"dead actor cleans up optional movement");
        }
        allLogs.AddRange(Log.Messages);System.IO.File.WriteAllLines(OrbitTestPaths.Output("work/sniper-reposition-beta7/planner.log"),allLogs);
        Console.WriteLine($"PASS {checks} sniper reposition checks (actual planner, queued-path guard, floor, timers, Ghost, danger, failure, extraction)");
    }
}
