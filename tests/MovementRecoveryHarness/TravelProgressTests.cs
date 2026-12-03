using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Systems
{
 public partial class MovementSystem {internal bool ProgressTick(Agent a)=>CheckTravelProgress(a);}
}
static class TravelProgressTests
{
 internal static void Run(Action<bool,string> check)
 {
  var watch=new TravelProgressWatch();int retries=0,failures=0;
  // Raid399: little horizontal displacement, repeated jumps and path changes.
  for(int i=0;i<160;i++)
  {
   int stage=watch.Observe(new((i%2)*.1f,(i%15)*.08f,0),i*.1f);
   if(stage==1)retries++;if(stage==2)failures++;
   if(i%20==0)watch.TryAssist();
  }
  check(retries==1&&failures==1,"wobbling and repeated vertical motion cannot reset recovery forever");
  check(watch.Assists==4&&!watch.TryAssist(),"bounded physical assist attempts until real progress");
  watch.Observe(new(5,0,0),16);check(watch.Assists==0&&watch.Seconds==0,"real movement restores ordinary assistance");
  watch.Reset();for(int i=0;i<500;i++)check(watch.Observe(new(i*.1f,0,0),i*.1f)==0,"ordinary slow forward walking never fails");
  watch.Reset();watch.Observe(default,0);watch.Observe(default,1);check(watch.Seconds==0,"a pause or long hitch is not attempted travel");
  watch.Observe(default,5);check(watch.Seconds==0,"long intentional stop resets episode");
  var owner=new EFT.BotOwner{Position=new(-245.876f,-4.051f,-302.9f)};owner.Mover=new(){_owner=owner};
  var a=new Agent{Bot=owner,Player=new(){Owner=owner},IsActive=true};
  a.Movement.Target=new(-251.28f,4.13f,-327.08f);a.Movement.Status=MovementStatus.Moving;
  var system=new MovementSystem();int revised=0;
  for(int i=0;i<135;i++)
  {
   Time.time=20+i*.1f;Time.frameCount++;
   if(system.ProgressTick(a))revised++;
  }
  check(revised==2&&a.Movement.Status==MovementStatus.Failed,"actual adapter retries then fails stalled route");
  check(a.Player.Teleports==0,"watchdog does not bypass safe landing checks");
  check(a.Stuck.IdleRescueIntent&&Time.time-a.Stuck.IdleRescueSince>=25,"existing bounded escape search is eligible");
  check(Log.Lines.Any(x=>x.Contains("MOVEMENT PROGRESS:")&&x.Contains("failed-route")),"failure evidence emitted");
  foreach(var status in new[]{ObjectiveStatus.Looting,ObjectiveStatus.Finished,ObjectiveStatus.Extracting})
  {
   a.Objective.Status=status;
   for(int i=0;i<150;i++){Time.time+=.1f;check(!system.ProgressTick(a),"intentional "+status+" protected");}
  }
  a.Objective.Status=ObjectiveStatus.Moving;owner.Memory.IsUnderFire=true;
  for(int i=0;i<150;i++){Time.time+=.1f;check(!system.ProgressTick(a),"combat protected");}
 }
}
