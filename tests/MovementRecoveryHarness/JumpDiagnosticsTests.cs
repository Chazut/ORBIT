using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class JumpDiagnosticsTests
{
    static (MovementSystem System, Agent Bot) Create()
    {
        Time.time=1; NavMesh.Edge=false; MovementSystem.SprintAllowed=true; MovementSystem.DoorsNearby=false;
        Log.Lines.Clear();
        var owner=new BotOwner(); owner.Mover=new(){_owner=owner};
        var a=new Agent{Bot=owner,Player=new(){Owner=owner},IsActive=true};
        a.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,100)}; a.Movement.CurrentCorner=1;
        a.Movement.Target=a.Movement.Path[1]; a.Movement.Status=MovementStatus.Moving; a.Movement.Sprint=true;
        a.Player.CurrentManagedState.Name=EPlayerState.Run;
        var s=new MovementSystem(); s.Awake(a); return(s,a);
    }
    static void Request(Agent a)
    {
        a.Movement.AwakeMotion.Jump.Request(a);
        a.Player.CurrentManagedState.Name=EPlayerState.Jump;
        a.Player.MovementContext.IsGrounded=false;
    }
    static void CheckUnchanged(Action<bool,string> check,Agent a,Action action,string name)
    {
        // Sentinels represent existing native input, which diagnostics must neither add to nor clear.
        a.Player.InputDirection=new(.25f,.6f);
        a.Player.CharacterController.Direction=new(.3f,.2f,.7f);
        var moves=a.Player.MoveCalls;var starts=a.Player.SprintRequests;var stops=a.Player.SprintStops;
        var teleports=a.Player.Teleports;var pose=a.Player.PoseLevel;var speed=a.Player.Speed;
        var position=a.Position;var path=a.Movement.Path;var revision=a.Movement.PathRevision;
        action();
        check(a.Player.MoveCalls==moves && a.Player.InputDirection.x==.25f && a.Player.InputDirection.y==.6f,
            "no input injection or clearing: "+name);
        check((a.Player.CharacterController.Direction-new Vector3(.3f,.2f,.7f)).sqrMagnitude==0
            && a.Player.SprintRequests==starts && a.Player.SprintStops==stops
            && a.Player.Teleports==teleports && a.Player.PoseLevel==pose && a.Player.Speed==speed
            && (a.Position-position).sqrMagnitude==0 && a.Movement.Path==path && a.Movement.PathRevision==revision,
            "native state, steering, pose, body and route preserved: "+name);
    }
    internal static void Run(Action<bool,string> check)
    {
        foreach(var requested in new[]{true,false})foreach(var fps in new[]{30,60,144,240})
        {
            var(s,a)=Create();
            if(requested)Request(a);
            else {a.Player.CurrentManagedState.Name=EPlayerState.Jump;a.Player.MovementContext.IsGrounded=false;}
            var recovery=s.Recovery.Calls;
            for(var f=0;f<fps;f++)
            {
                Time.time=1+(float)f/fps;
                CheckUnchanged(check,a,()=>s.Awake(a),"jump "+fps);
                // Read-only distance tracking; this is not a Unity physics simulation.
                a.Bot.Position+=new Vector3(0,0,.5f/fps);
            }
            a.Player.CurrentManagedState.Name=EPlayerState.JumpLanding;a.Player.MovementContext.IsGrounded=true;
            CheckUnchanged(check,a,()=>s.Awake(a),"landing");
            check(s.Recovery.Calls==recovery,"existing airborne guard still suspends recovery");
            a.Player.CurrentManagedState.Name=EPlayerState.Run;s.Awake(a);
            var source=requested?"orbit-soft-stuck":"unattributed";
            check(Log.Lines.Any(l=>l.Contains("phase=begin source="+source) && l.Contains("mode=observe")),"observed jump attribution retained");
            check(Log.Lines.Any(l=>l.Contains("phase=end source="+source) && l.Contains("reason=state-Run") && l.Contains("distance=")),"end and distance retained");
        }
        foreach(var change in new[]{"route","target","door","heading","expiry","vault","fall","handoff","ghost","clear-path"})
        {
            var(s,a)=Create();Request(a);s.Awake(a);
            switch(change)
            {
                case "route":a.Movement.PathRevision++;break;
                case "target":a.Movement.Target=new(10,0,50);break;
                case "door":a.Movement.DoorInteractHoldUntil=5;break;
                case "heading":a.Player.Rotation=new(180,0);break;
                case "expiry":Time.time+=3;break;
                case "vault":a.Player.MovementContext.Vaulting=true;break;
                case "fall":a.Player.CurrentManagedState.Name=EPlayerState.FallDown;break;
                case "handoff":a.IsActive=false;break;
                case "ghost":a.IsDormant=true;break;
                case "clear-path":MovementSystem.ClearPath(a);break;
            }
            CheckUnchanged(check,a,()=>{
                if(change is "handoff" or "ghost")MovementSystem.StopInput(a);else s.Awake(a);
            },change);
        }
        foreach(var accepted in new[]{true,false})
        {
            var(s,a)=Create();
            a.Player.MovementContext.OnJump=()=>{if(accepted)a.Player.CurrentManagedState.Name=EPlayerState.Jump;};
            a.Stuck.Soft.Status=SoftStuckStatus.Vaulting;a.Stuck.Soft.Timer=2.95f;
            a.Stuck.Soft.LastUpdate=.95f;a.Stuck.Soft.LastSpeed=1;
            CheckUnchanged(check,a,()=>MovementSystem.SoftTick(a),"actual request");
            check(a.Player.MovementContext.JumpRequests==1,"original native jump request still occurs once");
            if(accepted)CheckUnchanged(check,a,()=>s.Awake(a),"accepted request");
            else {Time.time+=.6f;s.Awake(a);}
            check(Log.Lines.Any(l=>l.Contains("phase=request source=orbit-soft-stuck mode=observe")),"request recorded");
            check(Log.Lines.Any(l=>l.Contains("phase=begin source=orbit-soft-stuck"))==accepted,"attempt distinguished from observed jump");
            if(!accepted)check(Log.Lines.Any(l=>l.Contains("reason=not-started observed=False")),"rejected jump remains diagnostic");
        }
        {
            var(s,a)=Create();s.Recovery.Action=x=>Request(x);
            CheckUnchanged(check,a,()=>s.Awake(a),"same-tick request");
        }
        {
            var(s,a)=Create();var diag=a.Movement.AwakeMotion.Jump;
            diag.Request(a);diag.Observe(a,EPlayerState.Jump);diag.End(a,"test");
            Time.time=2;diag.Request(a);diag.Observe(a,EPlayerState.Jump);diag.End(a,"test");
            Time.time=12;diag.Request(a);diag.Observe(a,EPlayerState.Jump);diag.End(a,"test");
            check(Log.Lines.Count(l=>l.Contains("phase=request"))==2,"reports remain rate limited");
            check(Log.Lines.Any(l=>l.Contains("phase=suppressed episodes=1")),"suppressed count retained");
            Time.time=50;diag.Request(a);diag.Observe(a,EPlayerState.Jump);diag.End(a,"test");
            check(Log.Lines.Count(l=>l.Contains("phase=request"))==3,"later raid events remain observable");
        }
    }
}
