using Orbit.Entities;using Orbit.Systems;using UnityEngine;using UnityEngine.AI;
namespace Orbit.Systems {public partial class MovementSystem {internal void Retry(Agent a,Vector3 p)=>MoveRetry(a,p);}}
static class RetryTests {
 internal static void Run(Action<bool,string> check){
  foreach(bool ghost in new[]{false,true}){
   NavMesh.Sample=(p,r)=>p;Time.time=255;var bot=new EFT.BotOwner{Position=new(64.14f,23.41f,151.15f)};bot.Mover=new(){_owner=bot};var a=new Agent{Bot=bot,Player=new(){Owner=bot},IsActive=true,IsDormant=ghost};
   var target=new Vector3(57.36f,23.46f,171.96f);a.Movement.Target=target;a.Movement.Status=MovementStatus.Moving;a.Objective.Status=ObjectiveStatus.Moving;
   var m=new MovementSystem();m.Retry(a,target);var first=m._moveJobs.Peek().Job;
   for(int i=0;i<120;i++){Time.time+=.05f;m.Jobs();check(a.Movement.Status==MovementStatus.Moving&&!a.Movement.HasPath&&a.Objective.Status==ObjectiveStatus.Moving,"CynosuresB pending retry remains travel, not a stopped/failed arrival");}
   m.Retry(a,target);var current=m._moveJobs.Last().Job;first.Path=[bot.Position,new(999,0,0)];first.Status=NavMeshPathStatus.PathComplete;m.Jobs();check(!a.Movement.HasPath&&m._moveJobs.Count==1,"obsolete retry cannot overwrite current queued plan");
   current.Path=[bot.Position,target];current.Status=NavMeshPathStatus.PathComplete;m.Jobs();check(a.Movement.HasPath&&a.Movement.Path==current.Path&&a.Movement.Status==MovementStatus.Moving,"replacement route applies normally");
   m.Retry(a,target);var invalid=m._moveJobs.Peek().Job;invalid.Path=[];invalid.Status=NavMeshPathStatus.PathInvalid;m.Jobs();check(a.Movement.Status==MovementStatus.Failed,"real path failure still reported");
   a.Movement.Retry=10;int before=m._moveJobs.Count;m.Retry(a,target);check(a.Movement.Status==MovementStatus.Failed&&m._moveJobs.Count==before,"retry limit still fails without another job");
   check(a.Player.Teleports==0,"retry status does not add teleport behavior");
  }
 }
}
