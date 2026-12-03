using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class AirborneTests
{
    static (MovementSystem System, Agent Bot) Create()
    {
        Time.time=1;NavMesh.Edge=false;MovementSystem.SprintAllowed=true;MovementSystem.DoorsNearby=false;
        var owner=new BotOwner();owner.Mover=new(){_owner=owner};
        var a=new Agent{Bot=owner,Player=new(){Owner=owner},IsActive=true};
        a.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,100)};a.Movement.CurrentCorner=1;
        a.Movement.Target=a.Movement.Path[1];a.Movement.Status=MovementStatus.Moving;a.Movement.Sprint=true;
        a.Player.Physical.Sprinting=true;a.Player.CurrentManagedState.Name=EPlayerState.Sprint;
        var s=new MovementSystem();s.Awake(a);return(s,a);
    }

    internal static void Run(Action<bool,string> check,bool baseline)
    {
        {
            var(s,a)=Create();Time.time+=.02f;a.Player.MovementContext.IsGrounded=false;
            var recovery=s.Recovery.Calls;var requests=a.Player.SprintRequests;
            s.Awake(a);
            check(a.Player.Physical.Sprinting!=baseline,"transient loss must not explicitly cancel native sprint");
            check((a.Player.InputDirection.y>0)!=baseline,"native sprint receives input across a transient contact loss");
            check(s.Recovery.Calls==recovery && a.Player.SprintRequests==requests,"no new recovery or sprint request in flight");
            if(baseline){Console.WriteLine("Baseline reproduced forced sprint stop and zero input on the first ungrounded frame.");return;}
        }
        foreach(var fps in new[]{30,60,144,240})
        {
            var(s,a)=Create();var path=a.Movement.Path;
            for(int frame=1;frame<=fps*5;frame++)
            {
                Time.time=1+frame/(float)fps;
                // Model the native sprint state's consumed Direction, not Unity physics.
                a.Player.InputDirection=Vector2.zero;
                a.Player.MovementContext.IsGrounded=frame%fps<fps*.9f;
                var recovery=s.Recovery.Calls;
                s.Awake(a);
                if(!a.Player.MovementContext.IsGrounded)check(s.Recovery.Calls==recovery,"no stuck recovery during contact loss");
                if(a.Player.InputDirection.y<=0)a.Player.Physical.Sprinting=false;
                check(a.Player.Physical.Sprinting,"sprint survives recurring brief contact gaps with per-frame input consumption");
            }
            check(a.Player.SprintStops==0 && a.Player.SprintRequests==0,"no start/stop churn added at any frame rate");
            check(a.Movement.Path==path && a.Player.Teleports==0,"route and body position preserved");
        }
        foreach(var state in new[]{EPlayerState.Jump,EPlayerState.FallDown,EPlayerState.JumpLanding,
            EPlayerState.ClimbOver,EPlayerState.ClimbUp,EPlayerState.VaultingFallDown,EPlayerState.VaultingLanding})
        foreach(var grounded in new[]{false,true})
        {
            var(s,a)=Create();a.Player.CurrentManagedState.Name=state;a.Player.MovementContext.IsGrounded=grounded;
            a.Movement.Pose=.2f;var moves=a.Player.MoveCalls;var recovery=s.Recovery.Calls;
            for(int i=0;i<60;i++){Time.time+=1/60f;s.Awake(a);}
            check(a.Player.MoveCalls==moves && a.Player.SprintStops==0 && a.Player.SprintRequests==0,"native traversal receives no Move or sprint overrides");
            check(a.Player.PoseLevel==1 && s.Recovery.Calls==recovery && a.Player.Teleports==0,"pose and recovery yield through grounded traversal frames too");
            check(a.Movement.HasPath,"traversal retains route");
            a.Player.MovementContext.IsGrounded=true;a.Player.CurrentManagedState.Name=EPlayerState.Run;s.Awake(a);
            check(a.Player.MoveCalls>moves && a.Player.PoseLevel==.2f,"normal travel and pose resume after landing");
        }
        {
            var(s,a)=Create();a.Player.MovementContext.Vaulting=true;var moves=a.Player.MoveCalls;
            s.Awake(a);check(a.Player.MoveCalls==moves,"vault animator flag precedes movement-state switch");
            MovementSystem.ClearPath(a);
            check(a.Player.MoveCalls==moves && a.Player.SprintStops==0,"route cancellation cannot cancel native vault");
            a.Player.MovementContext.Vaulting=false;s.Awake(a);
            check(a.Player.InputDirection.y==0 && !a.Player.Physical.Sprinting,"cancelled route stops after native traversal ends");
        }
        {
            var(s,a)=Create();a.Player.MovementContext.IsGrounded=false;Time.time+=.02f;s.Awake(a);
            var moves=a.Player.MoveCalls;Time.time+=.2f;s.Awake(a);
            check(a.Player.MoveCalls==moves,"long contact loss never replays stale direction indefinitely");
            check(a.Player.SprintStops==0,"expired bridge still leaves native airborne sprint lifecycle alone");
        }
        foreach(var change in new Action<Agent>[] {
            a=>a.Movement.PathRevision++,a=>a.Movement.Target=new(50,0,0),a=>a.Bot.Position=new(0,3,0),
            a=>a.Movement.Sprint=false,a=>a.Movement.DoorInteractHoldUntil=10,a=>a.Player.Rotation=new(90,0),
            a=>a.Player.CurrentManagedState=null})
        {
            var(s,a)=Create();change(a);a.Player.MovementContext.IsGrounded=false;Time.time+=.02f;
            var moves=a.Player.MoveCalls;s.Awake(a);
            check(a.Player.MoveCalls==moves,"changed route/intent/body/heading/door or unknown state never replays stale input");
        }
        {
            var(s,a)=Create();s.Recovery.Action=x=>x.Player.CurrentManagedState.Name=EPlayerState.Jump;
            var moves=a.Player.MoveCalls;s.Awake(a);
            check(a.Player.MoveCalls==moves && a.Player.SprintStops==0,"jump initiated by recovery owns the remainder of the same tick");
        }
        foreach(var ghost in new[]{true,false})
        {
            var(s,a)=Create();a.IsDormant=ghost;a.IsActive=ghost;var moves=a.Player.MoveCalls;
            MovementSystem.ClearPath(a);
            check(a.Player.MoveCalls==moves && a.Player.SprintStops==0,"handoff never changes Ghost/SAIN input");
            a.IsDormant=false;a.IsActive=true;a.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,100)};
            a.Movement.Status=MovementStatus.Moving;a.Player.MovementContext.IsGrounded=false;
            Time.time+=.01f;s.Awake(a);check(a.Player.MoveCalls==moves,"handoff invalidates remembered grounded input");
        }
        {
            Log.Lines.Clear();var(s,a)=Create();a.Player.MovementContext.IsGrounded=false;Time.time+=.02f;s.Awake(a);
            // Native interruption during the held episode must be visible even without Evaluate.
            a.Player.Physical.Sprinting=false;Time.time+=.02f;s.Awake(a);
            a.Player.MovementContext.IsGrounded=true;Time.time+=.02f;s.Awake(a);
            check(a.Movement.AwakeMotion.NativeDrops==1,"native drop captured during early return");
            check(Log.Lines.Any(x=>x.Contains("phase=end")&&x.Contains("nativeDrop=True")),"episode summary preserves observed interruption");
            for(int i=0;i<200;i++)
            {
                Time.time+=11;a.Player.Physical.Sprinting=true;s.Awake(a);
                Time.time+=.01f;a.Player.MovementContext.IsGrounded=false;s.Awake(a);
                Time.time+=.01f;a.Player.MovementContext.IsGrounded=true;s.Awake(a);
                MovementSystem.ClearPath(a);a.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,100)};a.Movement.Status=MovementStatus.Moving;
            }
            check(Log.Lines.Count(x=>x.StartsWith("SPRINT GROUND:"))==8,"ground diagnostic bounded to four episode pairs per bot");
            check(Log.Lines.Count(x=>x.StartsWith("SPRINT STOP:"))==6,"explicit stop diagnostic capped per bot");
            check(a.Movement.AwakeMotion.NativeDrops==1,"ORBIT stops are not mislabelled as native interruptions");
        }
        foreach(var state in new[]{EPlayerState.ClimbOver,EPlayerState.Jump,EPlayerState.FallDown})
        {
            var(s,a)=Create();
            NavMesh.Sample=(p,r)=>MathF.Abs(p.y)<=r?new(p.x,0,p.z):null;
            BotGroundPlacement.Supported=p=>true;MovementSystem.SourceSafe=true;
            a.Stuck.Recovery.Observe(a.Position,a.Bot.Mover,true);
            Time.time+=.6f;a.Stuck.Recovery.Observe(a.Position,a.Bot.Mover,true);
            check(a.Stuck.Recovery.HasAnchor,"test fixture has a validated grounded anchor");
            a.Player.MovementContext.IsGrounded=false;a.Player.CurrentManagedState.Name=state;
            a.Bot.Position=new(0,4,0);Time.time+=.3f;s.Awake(a);s.AirborneRecovery(a);
            check(a.Stuck.Recovery.HasAnchor,"brief suspension preserves the validated fall rescue anchor");
            check(a.Player.Teleports==0,"short jump/contact loss never teleports back");
            Time.time+=2.5f;
            a.Player.MovementContext.FreefallTime = 2.5f;
            s.Awake(a);s.AirborneRecovery(a);
            if(state!=EPlayerState.FallDown)check(a.Player.Teleports==0,"long native jump/vault is not interrupted by anchor return");
            else check(a.Player.Teleports==1 && a.Position.y==.05f,"persistent off-mesh fall still uses existing safe recovery");
        }
        Console.WriteLine("Production movement/guard exercised with deterministic native-state doubles; Unity raid validation remains pending.");
    }
}
