using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
namespace Orbit.Systems
{
    public class RushStub
    {
        public ShiftStub Sniper = new();
        public bool WalkingRoom;
        public bool OwnsRoomWalk(Agent agent) => WalkingRoom;
    }
    public class ShiftStub
    {
        public bool Active=true, Allow=true; public int Checks;
        public bool IsPostShift(Agent a)=>Active&&a.IsActive;
        public bool AllowPostShiftPath(Agent a,Vector3 t,IReadOnlyList<Vector3> p,NavMeshPathStatus s)
        {Checks++;return !IsPostShift(a)||Allow;}
    }
}
static class SniperShiftMovementTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var ghost in new[]{false,true})foreach(var allowed in new[]{false,true})
        {
            var bot=new EFT.BotOwner{Position=new(0,10,0)};bot.Mover=new(){_owner=bot};
            var a=new Agent{Bot=bot,Player=new(){Owner=bot},IsActive=true,IsDormant=ghost};
            a.Squad.Rush=new();a.Squad.Rush.Sniper.Allow=allowed;
            var movement=new MovementSystem();var path=new[]{bot.Position,new Vector3(5,10,0)};
            var job=new NavJob(bot.Position,path[1]){Path=path,Status=NavMeshPathStatus.PathComplete};
            movement._moveJobs.Enqueue((a,job,a.Movement.PathRevision));movement.Jobs();
            check(a.Squad.Rush.Sniper.Checks==1,"actual queued path is checked");
            check(allowed ? a.Movement.Path==path : a.Movement.Path==null&&a.Objective.Status==ObjectiveStatus.Failed,"reject happens before path application");
            check(a.Player.Teleports==0,"reject never triggers Ghost path rescue");
            if(!ghost&&allowed)
            {
                a.Movement.CurrentCorner=1;movement.Awake(a);
                check(movement.Recovery.Calls==0,"optional movement does not invoke jump or teleport remediation");
                a.Squad.Rush.Sniper.Active=false;movement.Awake(a);
                check(movement.Recovery.Calls>0,"ordinary movement recovery remains enabled");
            }
            // Obsolete paths must be discarded before the optional guard or native application.
            var count=a.Squad.Rush.Sniper.Checks;
            movement._moveJobs.Enqueue((a,job,a.Movement.PathRevision-1));movement.Jobs();
            check(a.Squad.Rush.Sniper.Checks==count,"cancelled route cannot return from queue");
        }
        {
            var bot=new EFT.BotOwner{Position=new(0,10,0)};bot.Mover=new(){_owner=bot};
            var a=new Agent{Bot=bot,Player=new(){Owner=bot},IsActive=true,IsDormant=true};a.Squad.Rush=new();
            a.Movement.Path=[bot.Position,new Vector3(1,10,0)];var system=new MovementSystem();
            NavMesh.Sample=(p,r)=>null;
            system.MoveToByPath(a,new(5,10,0),styledTravel:true);
            check(a.Position.Equals(new Vector3(0,10,0))&&a.Player.Teleports==0,"off-mesh optional movement never snaps Ghost origin");
            check(system._moveJobs.Count==1&&system._moveJobs.Peek().Job.Travel==null,"optional move bypasses travel-style detours");
        }
    }
}
