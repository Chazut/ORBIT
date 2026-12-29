using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid233Tests
{
    internal static void Run(Action<bool,string> check)
    {
        var owner=new BotOwner{Position=Vector3.zero};owner.Mover=new(){_owner=owner};
        var player=new Player{Owner=owner};
        var a=new Agent{Bot=owner,Player=player,IsActive=true};
        void Flat()
        {
            Time.time=10;NavMesh.Edge=false;NavMesh.Calls=0;Physics.RayCalls=0;
            NavMesh.Sample=(p,r)=>MathF.Abs(p.y)<=r?new(p.x,0,p.z):null;
            Physics.Floor=(p,r)=>new(){point=new(p.x,0,p.z),normal=Vector3.up};
            a.Movement.Failures.Reset();owner.Position=Vector3.zero;
        }
        Flat();
        var system=new MovementSystem();
        // A valid precomputed route must survive the local probe failures observed in raid233.
        // The production UpdateMovement and door hold are extracted by prepare.py, not mocked.
        foreach(var direction in new[]{new Vector3(1,0,0),new Vector3(0,0,1),new Vector3(1,.5f,1)})
        {
            var path=new[]{Vector3.zero,direction*20};
            a.Movement.Path=path;a.Movement.CurrentCorner=1;a.Movement.Target=path[1];
            a.Movement.Status=MovementStatus.Moving;
            NavMesh.Edge=true;NavMesh.Sample=(p,r)=>null;Physics.Floor=(p,r)=>null;
            var nav=NavMesh.Calls;var paths=NavMesh.PathCalls;var rays=Physics.RayCalls;
            for(int tick=0;tick<60;tick++){Time.time=10+tick/60f;system.Awake(a);}
            check(a.Movement.Path==path && a.Movement.Status==MovementStatus.Moving,"local probe failures cannot discard a valid route");
            check(player.InputDirection.x!=0 || player.InputDirection.y!=0,"ordinary movement still issues input");
            check(NavMesh.Calls==nav && NavMesh.PathCalls==paths && Physics.RayCalls==rays,"ordinary step has no new geometry query");
            a.Movement.DoorInteractHoldUntil=Time.time+2;owner.Position=direction;
            system.Awake(a);
            check(a.Movement.Path==path && a.Movement.Status==MovementStatus.Moving,"door backoff cannot invalidate the route");
            check(player.CharacterController.Direction.x*direction.x+player.CharacterController.Direction.z*direction.z<0,"door hold still backs away");
            owner.Position=Vector3.zero;system.Awake(a);
            check(player.InputDirection.x==0 && player.InputDirection.y==0,"at door hold point prior input is cleared");
            a.Movement.DoorInteractHoldUntil=0;
        }
        player.MovementContext.IsGrounded=false;var stuckCalls=system.Recovery.Calls;
        system.Awake(a);
        check(a.Movement.Status==MovementStatus.Moving && a.Movement.HasPath,"airborne pause retains target and path");
        check(player.InputDirection.x==0 && player.InputDirection.y==0 && system.Recovery.Calls==stuckCalls,"airborne pause clears input without a new vault");
        player.MovementContext.IsGrounded=true;
        system.Recovery.Action=a=>{a.Movement.PathRevision++;};
        system.Awake(a);
        check(player.InputDirection.x==0 && player.InputDirection.y==0,"recovery replacing route does not issue stale steering");
        system.Recovery.Action=null;
        a.Movement.Path=null;player.Move(new(1,1));player.Physical.Sprinting=true;system.Awake(a);
        check(player.InputDirection.x==0 && player.InputDirection.y==0 && !player.Physical.Sprinting,"missing route clears input and sprint");
        // Clearing failed/pending/finished paths must stop only ORBIT's awake owner.
        foreach(var owned in new[]{true,false})foreach(var ghost in new[]{true,false})
        {
            a.IsActive=owned;a.IsDormant=ghost;player.Move(new(1,1));var calls=player.MoveCalls;
            MovementSystem.ClearPath(a);
            check((player.MoveCalls>calls)==(owned&&!ghost),"reset never overwrites SAIN or Ghost input");
        }
        a.IsActive=true;a.IsDormant=false;Flat();
        owner.Position=new(283.95f,3.65f,-172.23f);
        a.Movement.Target=new(287.32f,3.33f,-172.43f);
        a.Movement.Retry=0;
        system.BlockedGate(a);
        check(a.Movement.Retry==1 && a.Movement.Status==MovementStatus.Moving,"Old Gas can request a detour");
        Time.time+=1f/60f;
        system.BlockedGate(a);
        check(a.Movement.Status==MovementStatus.Failed,"a second identical blocked gate path ends the retry loop");
        Time.time+=3.1f;
        system.BlockedGate(a);
        check(a.Movement.Status==MovementStatus.Moving,"a later arrival can recheck a reopened gate");
        Flat();
        for(int i=0;i<3;i++){Time.time=10+i;a.Movement.Failures.FailedRoute(a.Position);}
        check(a.Movement.Failures.RepeatedFailures(a.Position),"different failed targets share position failure history");
        check(!a.Movement.Failures.RepeatedFailures(new(4,0,0)),"real progress ends rapid-failure recovery");
        Time.time=23;check(!a.Movement.Failures.RepeatedFailures(a.Position),"stale failures expire");
        a.Movement.Failures.Reset();check(!a.Movement.Failures.RepeatedFailures(a.Position),"combat/rescue reset discards failures");
        // Actual idle-rescue path, with a connected, hidden, physically supported local landing.
        Flat();Physics.Blocked=true;MovementSystem.SourceSafe=true;
        NavMesh.PathResult=null;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;
        BotGroundPlacement.Supported=p=>true;DangerZones.Contains=p=>false;
        a.Objective.Status=ObjectiveStatus.Moving;a.Objective.Location.Position=new(100,0,0);
        a.Squad=new();a.Stuck.IdleRescueSince=-1;a.Stuck.IdleRescueLastObservedAt=-1;
        var movement=new MovementSystem();movement.SetAgents(new(){a});var tp=player.Teleports;
        for(int i=0;i<=8;i++)
        {
            Time.time=30+i;a.Movement.Failures.FailedRoute(a.Position);movement.Idle(a);
            if(i<8)check(player.Teleports==tp,"no premature teleport before sustained failure");
        }
        check(player.Teleports==tp+1,"repeated route failures trigger safe local rescue at eight seconds");
    }
}
