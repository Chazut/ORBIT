using Comfort.Common;
using Orbit.Brain;
using Orbit.Core;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid159Tests
{
 internal static void Run(Action<bool,string> check,bool baseline=false)
 {
  var from=new Vector3(-161.42f,-1.44f,384.85f);var spawn=new Vector3(-537.79f,-1.21f,295.99f);
  HandoffAgent Fresh(){Physics.Reset();BotLandingGuard.Clear();Time.time=10;NavMesh.Sampler=null;NavMesh.Available=true;
   Singleton<EFT.GameWorld>.Instance=new();Singleton<BotRoster>.Instance=new();
   var a=new HandoffAgent();a.Bot.GetPlayer.Position=from;Physics.FloorY=from.y;
   a.Bot.Mover._prevSuccessLinkedFrom=spawn;a.Bot.Mover.PositionOnWayInner=spawn;a.Bot.Mover._linkedToNavmeshInitially=true;
   Singleton<BotRoster>.Instance.Agents[a.Bot]=a;return a;}
  var before=Fresh();before.Bot.Mover.NativeTick();check((before.Position-spawn).sqrMagnitude<.01f,"engine control reproduces 387m spawn teleport");
  if(!baseline){new OrbitMoverHandoffFallbackPatch().Enable();new OrbitMoverHandoffLinkedPatch().Enable();}
  if (!baseline)
  {
   // Shuai_Ge on Streets, frame 34693. No layer has acquired movement yet.
   var a=Fresh();a.IsActive=false;
   var ground=new Vector3(-174.29f,.94f,107.64f);a.Bot.GetPlayer.Position=ground;
   Physics.FloorY=ground.y;a.Bot.Mover._prevSuccessLinkedFrom=default;
   a.Bot.Mover._linkedToNavmeshInitially=false;
   NavMesh.Sampler=(p,r)=>r>=100?new Vector3(ground.x,34.57f,ground.z):null;
   a.Bot.Mover.NativeTick();
   check((a.Position-ground).sqrMagnitude<.01f,"initial unlinked frame rejects a remote roof");
   NavMesh.Sampler=null;a.Bot.Mover.LinkWorks=true;a.Bot.Mover.SetPlayerToNavMesh(ground);
   check(!a.Stuck.Recovery.HandoffPending,"first local native link ends spawn protection");
  }
  foreach(var mode in new[]{"no-floor","no-navmesh","airborne"})
  {
   var a=Fresh();if(mode=="no-floor")Physics.Floor=false;
   if(mode=="airborne")a.Bot.GetPlayer.MovementContext.IsGrounded=false;
   if(mode=="no-navmesh")NavMesh.Sampler=(p,r)=>r>=100?spawn:null;
   if(mode=="rejected")Physics.Blocked=true;
   var layer=new OrbitBrainLayer(a);layer.Handoff();
   check(a.Stuck.Recovery.HandoffPending&&!a.Bot.Mover._linkedToNavmeshInitially,"failed handoff invalidates old native link: "+mode);
   check(float.IsNegativeInfinity(a.Bot.Mover._prevPosLinkedTime),"failed handoff never certifies current location");
   a.Bot.Mover._prevSuccessLinkedFrom=spawn; // A queued native route still carrying its old anchor.
   for(int i=0;i<12;i++){Time.time+=.3f;a.Bot.Mover.NativeTick();}
   check((a.Position-from).sqrMagnitude<9,"first and subsequent native ticks cannot use distant spawn: "+mode);
   check(a.Stuck.Recovery.HandoffPending,"superFail keeps protection until actual link");
   // A native path can recover normally; no freeze or changes to the chosen combat action.
   NavMesh.Sampler=null;NavMesh.Available=true;Physics.Floor=true;Physics.Blocked=false;a.Bot.GetPlayer.MovementContext.IsGrounded=true;
   a.Bot.Mover.LinkWorks=true;a.Bot.Mover.SetPlayerToNavMesh(a.Position);
   check(!a.Stuck.Recovery.HandoffPending,"actual supported link releases temporary protection");
  }
  {
   var a=Fresh();NavMesh.Sampler=(p,r)=>p.x>from.x+1?new(p.x,from.y,p.z):r>=100?spawn:null;
   new OrbitBrainLayer(a).Handoff();Time.time+=1;a.Bot.Mover.NativeTick();
   check((a.Position-from).sqrMagnitude>1&&(a.Position-from).sqrMagnitude<=9,"off-mesh handoff uses nearby supported ground without full path");
   check(BotGroundPlacement.HasSupport(a.Bot.GetPlayer),"recovery landing has physical support");
   check(!a.Stuck.Recovery.HasAnchor&&a.Stuck.Recovery.HandoffPending,"teleport does not certify native link or stable rescue anchor");
  }
  foreach(var mode in new[]{"visible","occupied","danger","different-floor","busy","budget"})
  {
   var a=Fresh();new OrbitBrainLayer(a).Handoff();Time.time+=1;
   if(mode=="visible")Singleton<EFT.GameWorld>.Instance.AllAlivePlayersList.Add(new(){AIData=new(){IsAI=false},Position=from});
   if(mode=="occupied")foreach(var d in new[]{Vector3.zero,new Vector3(1.25f,0,0),new Vector3(2.5f,0,0)})Singleton<EFT.GameWorld>.Instance.AllAlivePlayersList.Add(new(){Position=from+d});
   if(mode=="danger")Orbit.Navigation.DangerZones.Inside=true;
   if(mode=="different-floor")Physics.FloorY=from.y+3;
   if(mode=="busy")a.Bot.GetPlayer.Busy=true;
   if(mode=="budget"){Physics.Floor=false;BotLandingGuard.TryHandoffLanding(a.Bot,out _);BotLandingGuard.TryHandoffLanding(a.Bot,out _);Physics.Floor=true;}
   if(mode=="occupied")NavMesh.Sampler=(p,r)=>new(from.x,from.y,from.z);
   check(!BotLandingGuard.TryHandoffLanding(a.Bot,out _),"unsafe/budgeted local recovery refused: "+mode);
   Orbit.Navigation.DangerZones.Inside=false;
  }
  foreach(var mode in new[]{"unregistered","active","dormant","complete","wrong-owner"})
  {
   var a=Fresh();new OrbitBrainLayer(a).Handoff();
   if(mode=="unregistered")Singleton<BotRoster>.Instance.Agents.Clear();
   if(mode=="active")a.IsActive=true;if(mode=="dormant")a.IsDormant=true;
   if(mode=="complete")a.Stuck.Recovery.CancelHandoff();
   if(mode=="wrong-owner")Singleton<BotRoster>.Instance.Agents[a.Bot]=new HandoffAgent();
   a.Bot.Mover._prevSuccessLinkedFrom=spawn;
#if SPT5
   check(a.Bot.Mover.FindBetterPosition(from,out var betterPosition) && (betterPosition-spawn).sqrMagnitude<.01f,"unrelated native fallback preserved: "+mode);
#else
   check((a.Bot.Mover.FindBetterPosition(from)-spawn).sqrMagnitude<.01f,"unrelated native fallback preserved: "+mode);
#endif
  }
  Fresh();
 }
}
