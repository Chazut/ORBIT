using UnityEngine;using UnityEngine.AI;using EFT;using Orbit.Systems;using Comfort.Common;
SPTushonka.Reflection.Patching.ModulePatch.OnEnable = HarmonyAdapter.Install;
int checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
if(args.Contains("--stairs")){StairLandingTests.Run(Check);Console.WriteLine($"Stair landing: {checks} checks passed.");return;}
if(args.Contains("--raid389")){Raid389Tests.Run(Check);Console.WriteLine($"Raid389 wake ground: {checks} checks passed.");return;}
if(args.Contains("--issue21")){CultistWakeTests.Run(Check,args.Contains("--baseline"));Console.WriteLine($"Issue21 cultist wake: {checks} checks passed.");return;}
if(args.Contains("--raid286")){Raid286Tests.Run(Check);Console.WriteLine($"Raid286 wake ground: {checks} checks passed.");return;}
if(args.Contains("--raid159")){Raid159Tests.Run(Check,args.Contains("--baseline"));Console.WriteLine($"Raid159 handoff: {checks} checks passed.");return;}
if(args.Contains("--raid165")){Raid165Tests.Run(Check,args);Console.WriteLine($"Raid165 wake/fall: {checks} checks passed.");return;}
BotOwner Fresh(){Physics.Reset();BotLandingGuard.Clear();Time.time=0;NavMesh.Available=true;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;Orbit.Navigation.DangerZones.Inside=false;Singleton<GameWorld>.Instance=new();Log.Lines.Clear();return new();}
foreach(var degrees in new[]{0,10,20,30,40,50})foreach(var meshOffset in new[]{-.3f,0,.3f}){
 var b=Fresh();Physics.Slope=MathF.Tan(degrees*Mathf.Deg2Rad);var surface=new Vector3(0,meshOffset,0);
 Check(BotGroundPlacement.TryResolve(b.GetPlayer,surface,out var p,out var reason),$"walkable slope {degrees} offset {meshOffset}: {reason}");
 var lower=p+new Vector3(0,.3f,0);Check(Vector3.Dot(lower,Physics.Normal)>=.3f,$"whole lower hemisphere clears slope {degrees}");
 b.GetPlayer.Position=p;Check(BotGroundPlacement.HasSupport(b.GetPlayer),$"physical slope support {degrees}");
}
foreach(var mode in new[]{"no-floor","ceiling","blocked","steep","other-floor","full-buffer","nan","missing-controller"}){
 var b=Fresh();Vector3 surface=default;
 switch(mode){case "no-floor":Physics.Floor=false;break;case "ceiling":Physics.Ceiling=1.6f;break;case "blocked":Physics.Blocked=true;break;case "steep":Physics.Slope=3;break;case "other-floor":Physics.FloorY=2;break;case "full-buffer":Physics.FullBuffer=true;break;case "nan":surface.x=float.NaN;break;case "missing-controller":b.GetPlayer.CharacterController=null;break;}
 Check(!BotGroundPlacement.TryResolve(b.GetPlayer,surface,out _,out _),"unsafe landing rejected: "+mode);
}
{
 var b=Fresh();var recovery=new OrbitMovementRecovery();
 recovery.Observe(b.GetPlayer.Position,b.Mover);Check(!recovery.HasAnchor,"first frame is not a stable anchor");
 Time.time=.3f;recovery.Observe(b.GetPlayer.Position,b.Mover);Check(!recovery.HasAnchor,"insufficient physical history");
 Time.time=.6f;recovery.Observe(b.GetPlayer.Position,b.Mover);Check(recovery.HasAnchor,"supported history stores anchor");
 b.GetPlayer.MovementContext.IsGrounded=false;b.GetPlayer.Position=new(0,-5,0);Time.time=1;recovery.Observe(b.GetPlayer.Position,b.Mover);Time.time=3.1f;
 Check(recovery.TryReturnPoint(out _) == null,"actual fall can return to stable anchor");
 recovery.Recovered(default);Check(!recovery.HasAnchor,"teleport cannot certify its own anchor");
}
{
 var b=Fresh();b.GetPlayer.MovementContext.IsGrounded=false;var r=new OrbitMovementRecovery();
 for(int i=0;i<10;i++){Time.time=i*.3f;r.Observe(default,b.Mover);}Check(!r.HasAnchor,"NavMesh alone never certifies a floating bot");
 b.GetPlayer.MovementContext.IsGrounded=true;Physics.Floor=false;
 for(int i=10;i<20;i++){Time.time=i*.3f;r.Observe(default,b.Mover);}Check(!r.HasAnchor,"stale grounded state without floor never certifies anchor");
}
{
 var b=Fresh();int repaths=0;Check(BotLandingGuard.TryPlace(b,default,"wake",()=>repaths++),"initial placement");
 b.GetPlayer.Position=new(0,-10,0);b.GetPlayer.MovementContext.IsGrounded=false;Time.time=.6f;BotLandingGuard.Tick();
 Check(b.GetPlayer.Teleports==2&&b.GetPlayer.Position.y>0,"deep fall moves locally to a physical landing");
 Check(repaths==1&&BotLandingGuard.IsRejected(b,default),"failed destination rejected, same objective repathed");
 var last=b.GetPlayer.Position;Check(last.x*last.x+last.z*last.z<=9,"recovery is local, not across the map");
 b.GetPlayer.MovementContext.IsGrounded=true;for(int i=1;i<7;i++){Time.time=.6f+i*.21f;BotLandingGuard.Tick();}
 Check(Log.Lines.Any(x=>x.Contains("stable source=")),"landing confirmed after real supported observations");
 Check(!BotLandingGuard.TryPlace(b,default,"again"),"failed initial point cannot restart loop");
 Time.time=122;Check(!BotLandingGuard.IsRejected(b,default),"rejection expires for world changes");
}
foreach(var mode in new[]{"busy","dead","sleep","human-near","visible","departed","normal-descent","disconnected","danger"}){
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"test");b.GetPlayer.Position=new(0,-5,0);b.GetPlayer.MovementContext.IsGrounded=false;
 switch(mode){case "combat":b.Memory.GoalEnemy=new();break;case "under-fire":b.Memory.IsUnderFire=true;break;case "busy":b.GetPlayer.Busy=true;break;case "dead":b.IsDead=true;break;case "sleep":b.gameObject.activeSelf=false;break;
 case "human-near":case "visible":var h=new Player();h.AIData.IsAI=false;h.Position=new(mode=="human-near"?2:30,0,0);Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(h);break;
 case "departed":b.GetPlayer.Position=new(10,-5,0);break;case "normal-descent":Physics.FloorY=-5;b.GetPlayer.MovementContext.IsGrounded=true;break;
 case "disconnected":NavMesh.PathStatus=NavMeshPathStatus.PathPartial;break;case "danger":Orbit.Navigation.DangerZones.Inside=true;break;}
 for(int i=0;i<45;i++){Time.time=.6f+i*.21f;BotLandingGuard.Tick();}
 Check(b.GetPlayer.Teleports==1,"no competing/unsafe post-placement rescue: "+mode);
}
{
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"repeated");for(int i=0;i<100;i++){b.GetPlayer.MovementContext.IsGrounded=false;b.GetPlayer.Position=new(b.GetPlayer.Position.x,-5,b.GetPlayer.Position.z);Time.time=i*.21f;BotLandingGuard.Tick();}
 Check(b.GetPlayer.Teleports<=3,"loop retry count bounded even with repeated physics failure");
 var count=Physics.Spheres;for(int i=0;i<100;i++){Time.time=30+i*.21f;BotLandingGuard.Tick();}Check(Physics.Spheres==count,"no perpetual world queries after watch ends");
 BotLandingGuard.Clear();Check(!BotLandingGuard.IsRejected(b,default),"raid cleanup clears rejection memory");
}
{
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"scope");b.GetPlayer.Position=new(0,-5,0);b.GetPlayer.MovementContext.IsGrounded=false;Time.time=.6f;BotLandingGuard.Tick();
 var second=new BotOwner();Check(!BotLandingGuard.IsRejected(second,default),"another bot does not inherit rejection");
}

foreach(var scale in new[]{.75f,1.2f}){
 var b=Fresh();Physics.Slope=.5f;b.GetPlayer.CharacterController.collider.transform.lossyScale=new(scale,scale,scale);
 Check(BotGroundPlacement.TryResolve(b.GetPlayer,default,out var pos,out _),"scaled controller physical placement");
 b.GetPlayer.Position=pos;Check(BotGroundPlacement.HasSupport(b.GetPlayer),"scaled controller support");
}
{
 var b=Fresh();b.GetPlayer.CharacterController.slopeLimit=0;Physics.Slope=.5f;
 Check(BotGroundPlacement.TryResolve(b.GetPlayer,default,out _,out _),"uncopied impostor slope uses movement context default");
 b.GetPlayer.MovementContext.IsInPronePose=true;Physics.Slope=1.5f;
 Check(!BotGroundPlacement.TryResolve(b.GetPlayer,default,out _,out _),"prone default slope limit retained");
}
{
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"timeout");b.GetPlayer.MovementContext.IsGrounded=false;
 for(int i=0;i<50;i++){Time.time=i*.21f;BotLandingGuard.Tick();}
 Check(!BotLandingGuard.IsRejected(b,default),"unsupported timeout alone does not classify normal placement as a fall");
 Check(b.GetPlayer.Teleports==1,"unsupported timeout alone does not move the bot again");
}
{
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"no-floor");b.GetPlayer.Position=new(0,-5,0);b.GetPlayer.MovementContext.IsGrounded=false;Physics.Floor=false;
 for(int i=0;i<50;i++){Time.time=i*.21f;BotLandingGuard.Tick();}
 Check(b.GetPlayer.Teleports==1,"missing physical floor cannot trigger arbitrary upward teleport");
}
{
 Fresh();NavMesh.Calls=0;Physics.Floor=false;
 for(int i=0;i<100;i++)BotLandingGuard.Wake(new BotOwner(),default);
 Check(NavMesh.Calls<=32,"mass wakes share at most 32 nearby navigation probes per interval");
}

foreach(var corner in new[]{new Vector3(40,0,0),new Vector3(0,5,0)}){
 var b=Fresh();BotLandingGuard.Wake(b,corner);
 Check(b.GetPlayer.Teleports==1&&b.GetPlayer.Position.x==0&&b.GetPlayer.Position.y<.2f,"stale wake corner cannot trigger a distant or wrong-floor teleport");
}
{
 var b=Fresh();BotLandingGuard.TryPlace(b,default,"wake");b.GetPlayer.Position=new(0,-5,0);b.GetPlayer.MovementContext.IsGrounded=false;Time.time=.6f;BotLandingGuard.Tick();
 b.GetPlayer.Position=new(0,0,0);Time.time=1;BotLandingGuard.Wake(b,default);
 for(int i=0;i<8&&b.GetPlayer.Position.x*b.GetPlayer.Position.x+b.GetPlayer.Position.z*b.GetPlayer.Position.z<1;i++){Time.time+=.3f;BotLandingGuard.Wake(b,default);}
 Check(b.GetPlayer.Position.x*b.GetPlayer.Position.x+b.GetPlayer.Position.z*b.GetPlayer.Position.z>=1,"next bounded wake search avoids a known failed point");
}
HandoffTests.Run(Check);

{
 var b=Fresh();Physics.Floor=false;
 Check(BotLandingGuard.Accepts(b,new(2,0,0)),"ordinary rescue keeps old NavMesh acceptance despite unavailable physics floor");
 Check(BotLandingGuard.TryPlace(b,new(2,0,0),"spawn-rescue")&&b.GetPlayer.Position.y==.25f,"normal spawn rescue keeps original offset");
 b=Fresh();Physics.Floor=false;BotLandingGuard.Wake(b,new(0,0,0));
 Check(b.GetPlayer.Teleports==0&&b.GetPlayer.Position.y==0,"wake never trusts NavMesh without physical ground");
 b=Fresh();b.GetPlayer.Position=new(0,-5,0);b.GetPlayer.MovementContext.IsGrounded=false;
 Check(BotLandingGuard.TryRecover(b,default,"anchor-return",null,out _),"confirmed body below solid floor opts into physical placement");
 Check(b.GetPlayer.Position.y<.1f&&b.GetPlayer.Position.y>0,"actual fall uses resolved capsule instead of normal quarter-metre offset");
 Physics.Blocked=true;
 Check(!BotLandingGuard.Accepts(b,new(2,0,0)),"confirmed fall keeps physical guards for subsequent rescue");
 Time.time=121;Check(BotLandingGuard.Accepts(b,new(2,0,0)),"special mode expires instead of changing all future placements");
}
foreach(var unsafeFloor in new[]{"absent","blocked","steep"}){
 var b=Fresh();if(unsafeFloor=="absent")Physics.Floor=false;if(unsafeFloor=="blocked")Physics.Blocked=true;if(unsafeFloor=="steep")Physics.Slope=3;
 Check(!BotLandingGuard.TryPlace(b,new(2,0,0),"local-floor-escape",validateGround:true),"nearby floor escape rejects unsafe physics: "+unsafeFloor);
 Check(b.GetPlayer.Teleports==0,"unsafe floor validation runs before placement");
}
{
 var b=Fresh();b.GetPlayer.Position=new(0,6,0);
 Check(BotLandingGuard.TryPlace(b,new(2,0,0),"local-floor-escape",validateGround:true),"physically supported nearby lower floor accepted");
 Check(BotGroundPlacement.HasSupport(b.GetPlayer),"lower-floor body has physical support at its final pose");
 Physics.Floor=false;
 Check(BotLandingGuard.TryPlace(b,new(8,0,0),"spawn-rescue")&&b.GetPlayer.Position.y==.25f,"one-off physical validation does not activate persistent fall correction");
}

{
 var b=Fresh();var player=b.GetPlayer;var ghost=new Vector3(262.270f,-52.660f,-80.952f);player.Position=ghost;Physics.FloorY=ghost.y;BotLandingGuard.PrepareWake(b);ghost=player.Position;
 player.Transform.rotation=new(){y=.5f,w=.5f};var pose=new GhostWakePose(player);var before=player.Teleports;
 foreach(var stage in new[]{"body activation","patrol resume","post activation","before navigation"}) {
  player.Position=new(267.483f,-54.474f,-182.446f);player.Transform.rotation=default;pose.RestoreIfMoved(stage);
  Check(Vector3.Distance(player.Position,ghost)<.001f,"101m wake relocation restored after "+stage);
  Check(player.Transform.rotation.y==.5f,"wake rotation preserved after "+stage);
 }
 Check(player.Teleports==before+4,"only displaced stages require correction");
 pose.RestoreIfMoved("unchanged");Check(player.Teleports==before+4,"unchanged body is not teleported");
 player.Position=ghost+new Vector3(0,.1f,0);pose.RestoreIfMoved("small offset");Check(player.Teleports==before+4,"minor activation adjustment left to landing guard");
 Check(Log.Lines.Any(x=>x.Contains("GHOST WAKE POSITION:")&&x.Contains("patrol resume")),"wake correction records exact stage");
 player.Position=new(float.NaN,0,0);var invalid=new GhostWakePose(player);player.Position=ghost;invalid.RestoreIfMoved("invalid source");
 Check(player.Teleports==before+4,"invalid captured pose never applied");
}
Console.WriteLine($"Ground placement: {checks} checks passed.");

{
 var b=Fresh();b.GetPlayer.Position=new(-494.51f,-51.25f,391.86f);Physics.FloorY=-46.43f;
 b.gameObject.activeSelf=false;
 for(int i=0;i<8;i++){Check(!BotLandingGuard.PrepareWake(b),"unproven floor 4.82m above Ghost is refused");Time.time+=.3f;}
 Check(!b.gameObject.activeSelf&&b.GetPlayer.Teleports==0,"unsafe floor keeps body inactive without teleport");
}
{
 var b=Fresh();Physics.Floor=false;b.gameObject.activeSelf=false;var before=b.GetPlayer.Teleports;
 Check(!BotLandingGuard.PrepareWake(b),"no physical floor defers activation");
 Check(!b.gameObject.activeSelf&&b.GetPlayer.Teleports==before,"no-floor wake never performs unchecked teleport");
 Physics.Floor=true;Time.time+=.3f;Check(BotLandingGuard.PrepareWake(b),"deferred wake can resume when ground becomes available");
}
{
 var b=Fresh();b.GetPlayer.Position=new(0,-5,0);var pose=new GhostWakePose(b.GetPlayer);b.GetPlayer.Position=new(0,.03f,0);
 pose.RestoreIfMoved("patrol resume");Check(b.GetPlayer.Position.y>0,"unsafe pre-wake pose is never restored");
}
Console.WriteLine($"PASS {checks} including physical pre-activation ground checks");

{
 float next=0; var p=new Vector3(10,.5f,20); NavMesh.Calls=0;
 NavMesh.Sampler=(v,r)=>new Vector3(v.x,0,v.z);
 var fixedHeight=Orbit.Navigation.GhostPathHeight.Project(p,100,1000,ref next);
 Check(fixedHeight.x==p.x&&fixedHeight.z==p.z&&fixedHeight.y==0,"ghost follows local terrain without horizontal relocation");
 Orbit.Navigation.GhostPathHeight.Project(p,100.1f,1001,ref next);
 Check(NavMesh.Calls==1,"terrain projection throttled per bot");
 foreach(var offset in new[]{new Vector3(0,-1,0),new Vector3(.1f,0,0),new Vector3(float.NaN,0,0)}) {
  NavMesh.Sampler=(v,r)=>v+offset;next=0;
  var result=Orbit.Navigation.GhostPathHeight.Project(p,101,1002,ref next);
  Check(Vector3.Distance(result,p)==0,"another floor, lateral mesh snap and invalid sample refused");
 }
 NavMesh.Sampler=(v,r)=>v;var before=NavMesh.Calls;
 for(int i=0;i<100;i++){next=0;Orbit.Navigation.GhostPathHeight.Project(p,102,1003,ref next);}
 Check(NavMesh.Calls-before==8,"terrain sampling has a shared eight-query frame limit");
 Check(next==0,"budget-deferred bot remains due for next frame");
 Orbit.Navigation.GhostPathHeight.Project(p,102,1004,ref next);
 Check(next>102,"next frame resumes deferred terrain sampling");
 NavMesh.Sampler=null;
}
StairLandingTests.Run(Check);
Console.WriteLine($"PASS {checks} including bounded Ghost terrain projection and stair landings");
