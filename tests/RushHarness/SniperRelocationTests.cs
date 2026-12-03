using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class SniperRelocationTests
{
    private static int _checks;
    private static void Check(bool ok,string name){_checks++;if(!ok)throw new Exception(name);}
    private static readonly Vector3 Anchor=new(0,7,0),Post=new(20,7.3f,0);
    private static (Agent a,MainObjective main,WaypointSystem w,MovementSystem mover) Setup(bool ghost=false)
    {
        Time.time=10;Time.frameCount=0;ServerConfig.Rush=new();Physics.SphereBlocked=Physics.Blocked=Physics.Roof=false;
        NavMesh.SampleOk=NavMesh.Reachable=true;NavMesh.SampleOffset=default;NavMesh.SampleQuery=null;NavMesh.Route=null;NavMesh.Result=null;
        NavMesh.PathQuery=(a,b,p)=>{p.status=(a.x<10)==(b.x<10)?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=[a,b];return true;};
        GhostBodyTransition.IsBusy=false;BotGroundPlacement.Supported=null;BotGroundPlacement.Offset=default;DangerZones.Inside=null;
        BotLandingGuard.Reject=false;BotLandingGuard.Calls=0;OrbitMovementRecovery.Invalidations=0;Singleton<GameWorld>.Instance=new();
        var squad=new Squad();var a=new Agent{Position=Anchor,Squad=squad,IsDormant=ghost};squad.Members.Add(a);
        a.Player.Position=a.Position;Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(a.Player);
        a.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=new(){new(){Zoom=4}}};
        var main=new MainObjective{Type=MainObjectiveType.Rush,Position=Post};
        var w=new WaypointSystem();var mover=new MovementSystem();mover.Bind(w);
        BotLandingGuard.Place=(bot,to)=>{var owner=squad.Members.Single(m=>m.Bot==bot);owner.Position=owner.Player.Position=to;};
        return(a,main,w,mover);
    }
    private static void Step(Agent a,WaypointSystem w,MovementSystem mover,float dt=.25f)
    {Time.time+=dt;Time.frameCount++;a.SniperReturn?.Tick(mover,w);w.PumpWork();}
    private static void Departure(Agent a)
    {
        a.Objective.Location=new(42,WaypointCategory.Synthetic,"next objective",new(200,0,0),1,new(),new(),null);
        a.Objective.Status=ObjectiveStatus.Moving;a.Movement.Status=MovementStatus.Moving;
    }
    internal static void Run()
    {
        foreach(var ghost in new[]{false,true})
        {
            var(a,m,w,mover)=Setup(ghost);
            Check(mover.Enter(a,Post,m),"local disconnected mesh entry "+ghost);
            Check(a.Position==Post&&a.SniperReturn!=null&&mover.Resets==1&&mover.Resumes==0,"entry remembers approach and invalidates old route");
            Check(!mover.Enter(a,Post+new Vector3(3,0,0),m),"one entry per retained return anchor");
            Departure(a);for(int i=0;i<80;i++)Step(a,w,mover);
            Check(a.Position==Post&&BotLandingGuard.Calls==1,"unfinished sniper never returns");
            m.Completed=true;a.Objective.Status=ObjectiveStatus.Finished;
            for(int i=0;i<80;i++)Step(a,w,mover);
            Check(a.Position==Post,"completed but intentionally stationary bot never returns");
            Departure(a);for(int i=0;i<47;i++)Step(a,w,mover);
            Check(BotLandingGuard.Calls==1,"no return before12seconds without movement");
            for(int i=0;i<8;i++)Step(a,w,mover);
            Check(a.Position==Anchor&&a.SniperReturn==null&&mover.Resumes==1,"blocked departure returns once then resumes objective");
            Check(OrbitMovementRecovery.Invalidations==2,"native mover cannot reuse positions from before either teleport");
            for(int i=0;i<80;i++)Step(a,w,mover);Check(BotLandingGuard.Calls==2,"no repeat teleport after recovery");
        }
        foreach(var reason in new[]{"distance","height","complete route","off mesh","origin unsupported","destination unsupported","solid obstacle","source visible","destination visible","closed door","danger","occupied","transition","inactive","enemy","under fire","goal enemy","dead","damage","ghost fight","travel pause","door hold","loot","solo extract","completed","rejected landing","landing height"})
        {
            var(a,m,w,mover)=Setup();var target=Post;
            switch(reason){
                case "distance":target=new(25.01f,7,0);break;
                case "height":target=new(20,8.01f,0);break;
                case "complete route":NavMesh.PathQuery=null;break;
                case "off mesh":NavMesh.SampleOk=false;break;
                case "origin unsupported":BotGroundPlacement.Supported=p=>p.x>10;break;
                case "destination unsupported":BotGroundPlacement.Supported=p=>p.x<10;break;
                case "solid obstacle":Physics.SphereBlocked=true;break;
                case "source visible":mover.SourceSafe=false;break;
                case "destination visible":mover.DestinationHidden=p=>p.x<10;break;
                case "closed door":mover.Doors.Doors.Add(new(){Collider=new()});break;
                case "danger":DangerZones.Inside=p=>p.x>5&&p.x<7;break;
                case "occupied":Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new(){Position=Post});break;
                case "transition":GhostBodyTransition.IsBusy=true;break;
                case "inactive":a.IsActive=false;break;
                case "enemy":a.Bot.Memory.HaveEnemy=true;break;
                case "under fire":a.Bot.Memory.IsUnderFire=true;break;
                case "goal enemy":a.Bot.Memory.GoalEnemy=new();break;
                case "dead":a.Bot.IsDead=true;break;
                case "damage":a.LastHpDropTime=Time.time;break;
                case "ghost fight":a.Squad.GhostFightUntil=Time.time+100;break;
                case "travel pause":a.Movement.Travel=new(){Paused=true};break;
                case "door hold":a.Movement.DoorInteractHoldUntil=Time.time+10;break;
                case "loot":a.InFlight=true;break;
                case "solo extract":a.SoloExtractRequested=true;break;
                case "completed":m.Completed=true;break;
                case "rejected landing":BotLandingGuard.Reject=true;break;
                case "landing height":BotGroundPlacement.Offset=new(0,.8f,0);break;
            }
            Check(!mover.Enter(a,target,m),"unsafe entry refused: "+reason);
            Check(a.Position==Anchor&&a.SniperReturn==null,"refused entry leaves body and return state intact: "+reason);
        }
        foreach(var reason in new[]{"walking","combat","pause","door","loot","inactive gap","descended","left roof","returned normally","dead","dispatch failures"})
        {
            var(a,m,w,mover)=Setup(true);Check(mover.Enter(a,Post,m),"entry before exit case "+reason);m.Completed=true;Departure(a);
            for(int i=0;i<35;i++)Step(a,w,mover);
            switch(reason){
                case "walking":a.Position+=new Vector3(1.1f,0,0);break;
                case "combat":a.Bot.Memory.HaveEnemy=true;Step(a,w,mover);a.Bot.Memory.HaveEnemy=false;break;
                case "pause":a.Movement.Travel=new(){Paused=true};Step(a,w,mover);a.Movement.Travel.Paused=false;break;
                case "door":a.Movement.DoorInteractHoldUntil=Time.time+1;Step(a,w,mover);a.Movement.DoorInteractHoldUntil=-1;break;
                case "loot":a.Objective.Status=ObjectiveStatus.Looting;Step(a,w,mover);a.Objective.Status=ObjectiveStatus.Moving;break;
                case "inactive gap":Time.time+=10;break;
                case "descended":a.Position+=new Vector3(0,-2,0);break;
                case "left roof":a.Position+=new Vector3(26,0,0);break;
                case "returned normally":a.Position=Anchor;break;
                case "dead":a.Bot.IsDead=true;break;
                case "dispatch failures":a.Objective.Location=null;a.Squad.ConsecutiveDispatchFailures=2;break;
            }
            for(int i=0;i<20;i++)Step(a,w,mover);
            if(reason=="dispatch failures")Check(a.Position==Anchor&&a.SniperReturn==null,"repeated dispatch failure can recover stranded sniper");
            else Check(BotLandingGuard.Calls==1,"no false return during "+reason);
            if(reason is "descended" or "left roof" or "returned normally" or "dead")Check(a.SniperReturn==null,"leaving roof or death drops stale anchor "+reason);
        }
        {
            var(a,m,w,mover)=Setup();Check(mover.Enter(a,Post,m),"return safety fixture");m.Completed=true;Departure(a);mover.Hidden=false;
            for(int i=0;i<70;i++)Step(a,w,mover);
            Check(a.Position==Post&&a.SniperReturn!=null,"visible blocked exit defers return");mover.Hidden=true;
            for(int i=0;i<10;i++)Step(a,w,mover);
            Check(a.Position==Anchor&&a.SniperReturn==null,"hidden return resumes after safety refusal");
        }
        foreach(var ghost in new[]{false,true})foreach(var followers in new[]{false,true})
        {
            var(a,m,w,mover)=Setup(ghost);var s=a.Squad;
            if(followers){var mate=new Agent{Position=Anchor+new Vector3(-2,0,0),Squad=s,IsDormant=ghost};mate.Player.Position=mate.Position;s.Members.Add(mate);Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(mate.Player);}
            m.Rush=new RushPlan("Sniper",[new(){Id="roof",Name="Roof",Kind="Sniper",X=Post.x,Y=Post.y,Z=Post.z,Radius=0}],1,new(){SniperHoldMin=10,SniperHoldMax=10});
            m.Rush.Main=m;s.MainObjectives=[m];
            for(int i=0;i<180&&!m.Completed;i++){
                Time.time+=.2f;Time.frameCount++;var calls=NavMesh.Calls;
                w.TickRush(s,false);w.PumpWork();
                Check(NavMesh.Calls-calls<=3,"post recovery shares bounded navigation work");
                foreach(var member in s.Members)member.SniperReturn?.Tick(mover,w);
            }
            Check(m.Completed&&m.Rush.Status=="completed"&&m.CampElapsed>=10,"production sniper planner crosses local gap and holds "+ghost+" "+followers);
            Check(BotLandingGuard.Calls==s.Size&&s.Members.All(member=>member.SniperReturn!=null),"actor and assigned followers retain their own return anchors");
            Check(s.Members.All(member=>member.Position.x>=10),"completion does not teleport anyone back automatically");
        }
        foreach(var reason in new[]{"allowed","height","connected","solid","visible","combat"})
        {
            var(a,m,w,mover)=Setup();var target=Post;
            if(reason=="height")target.y+=2;
            if(reason=="connected")NavMesh.PathQuery=(from,to,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[from,to];return true;};
            if(reason=="solid")Physics.SphereBlocked=true;
            if(reason=="visible")mover.Hidden=false;
            if(reason=="combat")a.Bot.Memory.HaveEnemy=true;
            Check(mover.Transit(a,target)==(reason=="allowed"),"recorded transit preserves safety gate: "+reason);
            Check(BotLandingGuard.Calls==(reason=="allowed"?1:0),"no placement before recorded transit checks pass");
        }
        foreach(var reason in new[]{"allowed","solid","visible","closed door","occupied","combat"})
        {
            var(a,m,w,mover)=Setup();
            NavMesh.PathQuery=(from,to,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[from,new(from.x,2,from.z),to];return true;};
            if(reason=="solid")Physics.SphereBlocked=true;
            if(reason=="visible")mover.Hidden=false;
            if(reason=="closed door")mover.Doors.Doors.Add(new(){Collider=new()});
            if(reason=="occupied")Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new(){Position=Post});
            if(reason=="combat")a.Bot.Memory.HaveEnemy=true;
            Check(mover.Transit(a,Post)==(reason=="allowed"),"downstairs native detour recovery preserves guard: "+reason);
            Check(BotLandingGuard.Calls==(reason=="allowed"?1:0),"detour does not bypass physical placement checks");
        }
        Console.WriteLine($"PASS {_checks} sniper entry, safety, stalled departure and planner integration checks");
    }
}
