using UnityEngine;
using UnityEngine.AI;
using EFT;
using Orbit.Systems;
using Comfort.Common;
static class Raid389Tests
{
 internal static void Run(Action<bool,string> check)
 {
  BotOwner Fresh(){Physics.Reset();BotLandingGuard.Clear();Time.time=0;NavMesh.Available=true;NavMesh.Sampler=null;NavMesh.Router=null;NavMesh.Calls=0;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;Orbit.Navigation.DangerZones.Inside=false;Singleton<GameWorld>.Instance=new();Log.Lines.Clear();return new();}
  foreach(float offset in new[]{.4f,.5f,.6f})
  {
   var bot=Fresh();bot.gameObject.activeSelf=false;bot.GetPlayer.Position=new(0,offset,0);
   // The center of the capsule is above a gap; nearby mesh is on the same physical floor.
   Physics.FloorAt=p=>p.x*p.x+p.z*p.z>.16f;
   check(BotLandingGuard.PrepareWake(bot),"same-floor mesh beyond old .35m vertical sample is usable "+offset);
   check(BotGroundPlacement.HasSupport(bot.GetPlayer),"physical support independently certified");
   check(!bot.gameObject.activeSelf,"placement does not activate bot");
  }
  {
   var bot=Fresh();bot.GetPlayer.Position=new(0,.5f,0);
   Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new Player{Position=bot.GetPlayer.Position});
   check(BotLandingGuard.PrepareWake(bot),"overlapping squad finds outer free radius in first batch");
   check(bot.GetPlayer.Position.magnitude>=1,"no overlap teleport");
   check(NavMesh.Calls<=8,"same bounded search batch");
  }
  {
   var bot=Fresh();Physics.Floor=false;check(!BotLandingGuard.PrepareWake(bot),"missing floor still defers");
   var rays=Physics.Rays;Time.time=.1f;check(!BotLandingGuard.PrepareWake(bot)&&Physics.Rays==rays,"retry cadence retained");
   Physics.Floor=true;Time.time=.3f;check(BotLandingGuard.PrepareWake(bot),"deferred current position can recover");
   check(Log.Lines.Any(x=>x.Contains("elapsedMs="+(300f).ToString("F1"))&&x.Contains("source=current")&&x.Contains("attempts=2")),"successful retry logs total wait and attempts");
  }
  {
   var bot=Fresh();Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new Player{Position=bot.GetPlayer.Position});NavMesh.Available=false;
   check(!BotLandingGuard.PrepareWake(bot),"body conflict cannot activate without a safe alternative");
   check(Log.Lines.Any(x=>x.Contains("initialReason=another-body")),"initial reason identifies actual obstruction");
  }

  {
   var bot=Fresh();Physics.Floor=false;check(!BotLandingGuard.PrepareWake(bot),"no unsupported wake");
   var meshCalls=NavMesh.Calls;Physics.Floor=true;bot.GetPlayer.Position=new(.5f,0,0);Time.time=.05f;
   check(BotLandingGuard.PrepareWake(bot),"moving ghost wakes on newly supported position before lateral retry deadline");
   check(NavMesh.Calls==meshCalls,"moving recovery does not issue another mesh batch");
  }
 }
}
