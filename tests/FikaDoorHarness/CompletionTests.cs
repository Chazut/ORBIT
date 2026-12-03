using EFT;using EFT.Interactive;using Orbit.Api;using UnityEngine;
namespace EFT {public enum EPlayerState{Idle,DoorInteraction} }
internal class DoorBot {public bool IsDead;public DoorMemory Memory=new();public DoorMedicine Medecine=new();}
internal class DoorMemory{public bool IsUnderFire;public object GoalEnemy;}
internal class DoorMedicine{public bool Using;}
internal class DoorPlayer {public DoorContext MovementContext=new();public DoorState CurrentState=new();}
internal class DoorState {public EPlayerState Name=EPlayerState.DoorInteraction;}
internal class DoorInfo {public WorldInteractiveObject WorldInteractiveObject;}
internal class DoorContext {public DoorInfo InteractionInfo=new();public int Stops;public bool Throw;public void StopAnyInteractions(){Stops++;if(Throw)throw new Exception("test");InteractionInfo=new();}}
static class CompletionTests {
 public static void Run(Action<bool,string> check){
  foreach(var state in new[]{EDoorState.Interacting,EDoorState.Open,EDoorState.Breaching}){
   Time.time=0;var door=new Door{DoorState=state};var a=new MovementDoorProbe.Agent();a.Player.MovementContext.InteractionInfo.WorldInteractiveObject=door;
   var probe=new MovementDoorProbe();probe.Watch(a,door);Time.time=2.9f;probe.Tick();check(a.Player.MovementContext.Stops==0,"animation receives its full completion window");
   Time.time=3.1f;probe.Tick();check(a.Player.MovementContext.Stops==1&&probe.Pending==0,"owned completed door releases body animation "+state);
   probe.Tick();check(a.Player.MovementContext.Stops==1,"completion callback cannot repeat");
  }
  foreach(var reason in new[]{"foreign","cleared","idle","ghost","inactive","dead","combat","underfire","medical","shut","locked","revision","missingplayer","missingbot"}){
   Time.time=0;var d=new Door{DoorState=EDoorState.Interacting};var a=new MovementDoorProbe.Agent();a.Player.MovementContext.InteractionInfo.WorldInteractiveObject=d;var ctx=a.Player.MovementContext;
   var p=new MovementDoorProbe();p.Watch(a,d);
   switch(reason){case "foreign":ctx.InteractionInfo.WorldInteractiveObject=new Door();break;case "cleared":ctx.InteractionInfo.WorldInteractiveObject=null;break;case "idle":a.Player.CurrentState.Name=EPlayerState.Idle;break;case "ghost":a.IsDormant=true;break;case "inactive":a.IsActive=false;break;case "dead":a.Bot.IsDead=true;break;case "combat":a.Bot.Memory.GoalEnemy=new();break;case "underfire":a.Bot.Memory.IsUnderFire=true;break;case "medical":a.Bot.Medecine.Using=true;break;case "shut":d.DoorState=EDoorState.Shut;break;case "locked":d.DoorState=EDoorState.Locked;break;case "revision":OrbitDoorEvents.NotifyExternalInteraction(d);break;case "missingplayer":a.Player=null;break;case "missingbot":a.Bot=null;break;}
   Time.time=3.1f;p.Tick();check(ctx.Stops==0&&p.Pending==0,"completion cannot touch "+reason);
  }
  Time.time=0;var fail=new Door{DoorState=EDoorState.Open};var b=new MovementDoorProbe.Agent();b.Player.MovementContext.InteractionInfo.WorldInteractiveObject=fail;b.Player.MovementContext.Throw=true;var q=new MovementDoorProbe();q.Watch(b,fail);Time.time=4;q.Tick();q.Tick();check(q.Pending==0&&b.Player.MovementContext.Stops==1,"failed callback is isolated and never replayed");
 }
}
