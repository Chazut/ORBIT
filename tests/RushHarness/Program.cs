using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
#if !BASELINE_ROUTE
if(args.Contains("--destination")){DestinationTests.Run();return;}
#endif
if(args.Contains("--point-repair")){PointRepairPlanTests.Run();return;}
if(args.Contains("--sniper-survey")){SniperSurveyTests.Run();return;}
if(args.Contains("--sniper-floor-audit")){SniperSurveyTests.FloorAudit();return;}
if(args.Contains("--sniper-shift")){SniperShiftTests.Run();return;}
if(args.Contains("--sniper-alert")){SniperAlertTests.Run();return;}
if(args.Contains("--sniper-spacing")){SniperSpacingTests.Run();return;}
if(args.Contains("--custom")){CustomTests.Run();return;}
if(args.Contains("--custom-camp")){CustomCampTests.Run();return;}
if(args.Contains("--custom-camp-floor")){CustomCampFloorTests.Run();return;}
if(args.Contains("--boss-loot")){BossLootTests.Run();return;}
if(args.Contains("--other-floor")){OtherFloorTests.Run();return;}

if(args.Contains("--spawn-start") || args.Contains("--spawn-start-baseline")) { SpawnStartTests.Run(args.Contains("--spawn-start-baseline")); return; }
if(args.Contains("--spawn-random")) { SpawnRandomTests.Run(); return; }
if(args.Contains("--own-kill")) { OwnKillTests.Run(); return; }
if(args.Contains("--voron-11kk")) { VoronRaidChecks.Run(); return; }
if(args.Contains("--marked-floor")) { MarkedFloorTests.Run(); return; }
if(args.Contains("--tarcone")) { TarconeTests.Run(); return; }
if(args.Contains("--marked-exclusion")) { MarkedExclusionTests.Run(); return; }
if(args.Contains("--sniper-relocation")) { SniperRelocationTests.Run(); return; }
if(args.Contains("--route-fallback")) { RouteFallbackTests.Run(); return; }

int checks = 0;
void Check(bool ok,string message) { checks++; if(!ok) throw new Exception(message); }
void Reset() { Time.time=1; Time.frameCount=0; ServerConfig.Rush=new(); ServerConfig.Rush.Average.Chance=1;ServerConfig.Rush.Average.SpawnWeight=1; NavMesh.Reachable=true; NavMesh.SampleOk=true;NavMesh.SampleOffset=default;NavMesh.Route=null;NavMesh.Calls=0;UnityEngine.Random.value=0;Singleton<AbstractGame>.Instance=new(); }
Squad Squad(string category="PMC") { var s=new Squad();s.Members.Add(new(){Squad=s,BotCategory=category,Position=new(0,0,0)});return s; }
RushPoint Point(string kind,float x,string name="sector")=>new(){Id=name,Name=name,Kind=kind,X=x,Boss=kind=="Boss"?"bossSanitar":"",SearchSeconds=1,Radius=1,DoorId=kind=="Marked"?"door":"",LootX=x+2};
(Squad,WaypointSystem,MainObjective) Setup(string kind,List<RushPoint> points=null) {Reset(); var w=new WaypointSystem(); w.Setup(points??[Point(kind,200)]);if(kind=="Marked")w.Door(new(){transform=new(){position=new(200,0,0)}}); var s=Squad();var m=w.RollRushMain(s);s.MainObjectives=[m];return(s,w,m); }
void Tick(Squad s,WaypointSystem w,bool combat=false,float delta=.2f) {Time.time+=delta;Time.frameCount++;w.TickRush(s,combat);w.PumpWork();}
void Move(Squad s) {foreach(var a in s.Members)if(a.Objective.Location!=null){a.Position=a.Objective.Location.Position;a.Objective.Status=ObjectiveStatus.Finished;}}
void Run(Squad s,WaypointSystem w,int count=150) {for(var i=0;i<count&&!s.MainObjectives[0].Completed;i++){Tick(s,w);Move(s);}}

if (args.Contains("--dump-defaults"))
{
 Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new RushSettings(), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy=System.Text.Json.JsonNamingPolicy.SnakeCaseLower }));
 return;
}
Check(RushDefaults.IsResident("RezervBase","bossGluhar") && !RushDefaults.IsResident("Lighthouse","bossGluhar"),"Glukhar on Reserve and absent from Lighthouse");
#if SPT5
const string mall = "Interchange", otherMall = "Interchange@rework";
#else
const string mall = "Interchange@rework", otherMall = "Interchange";
#endif
Check(RushDefaults.IsResident(mall,"bossTagilla") && !RushDefaults.IsResident(otherMall,"bossTagilla"),"Tagilla limited to "+mall);
Check(!RushDefaults.IsResident("Lighthouse","bossPartisan") && !RushDefaults.IsResident("Lighthouse","bossKnight"),"Lighthouse excludes roaming bosses");
foreach(var role in new[]{"bossKillaAgro","bossTagillaAgro"}) Check(RushDefaults.IsResident("Labyrinth",role),"Labyrinth resident "+role);
Check(!RushDefaults.IsResident("laboratory","bossKilla"),"Labs has no invented boss");
foreach(var map in new[]{"Lighthouse", "lighthouse"})
{
 Reset();
 var island=ServerConfig.Rush.Points(map).Single(p=>p.Id=="bossZryachiy-Zone_Island-1");
 Check(!island.Enabled,"island disabled by default on "+map);
 island.Enabled=true; // Simulate an existing customized preset from before the exclusion.
 ServerConfig.Rush.Validate();
 var w=new WaypointSystem();w.Setup([island],map);
 Check(w.RollRushMain(Squad())==null,"enabled legacy Zryachiy point cannot create Boss Rush on "+map);
 Check(!RushDefaults.IsBossRushTarget(map,"bossZryachiy"),"Zryachiy absent from editor target choices on "+map);
}
{
 Reset();var w=new WaypointSystem();var point=Point("Boss",200);point.Boss="bossGluhar";w.Setup([point],"RezervBase");
 Check(w.RollRushMain(Squad())!=null,"runtime uses map for resident eligibility");
 w.Setup([point],"Lighthouse");Check(w.RollRushMain(Squad())==null,"runtime rejects nonresident on Lighthouse");
}
foreach(var (map,floor,x,z) in new[]{("bigmap","3rd-floor",181f,182f),(mall,"3rd-floor",-50f,-50f),(mall,"2nd-floor",-50f,-50f),(mall,"base",-50f,-50f),("laboratory","second-level",-170f,-340f),("laboratory","technical",-170f,-340f),("factory4_day","3rd-floor",0f,0f),("Labyrinth","base",0f,0f)})
{
 var height=Orbit.Server.Web.RushPointPlacement.SuggestHeight(map,floor,x,z);
 Check(Orbit.Zones.FloorCatalog.Matches(map,floor,x,height,z),"placement matches floor "+map+" "+floor+" height="+height);
 if(floor!="base")Check(height!=0 && Math.Abs(height)<100,"sensible nonzero floor height "+map+" "+floor);
}
Reset();ServerConfig.Rush.Validate();
foreach(var map in ServerConfig.Rush.Maps) {
 Check(map.Value.Select(p=>p.Id).Distinct().Count()==map.Value.Count,"unique IDs "+map.Key);
 foreach(var p in map.Value.Where(p=>p.Kind=="Boss")) Check(RushDefaults.IsResident(map.Key,p.Boss),"resident "+p.Boss);
 if(map.Key!="Lighthouse")Check(map.Value.Any(p=>p.Kind=="Spawn"),"spawn suggestions "+map.Key);
}
Check(!RushDefaults.IsResident("Shoreline","bossPartisan"),"wandering bosses excluded");
Check(RushDefaults.IsResident("TarkovStreets","bossBoar")&&RushDefaults.IsResident("TarkovStreets","bossKolontay"),"both Streets residents supported");
foreach(var kind in new[]{"Spawn","Boss","Marked","Custom"}) {
 var(s,w,m)=Setup(kind);Check(m!=null,"eligible "+kind);
 foreach(var category in new[]{"PlayerScav","Scav","Boss"})Check(w.RollRushMain(Squad(category))==null,"excluded "+category+" "+kind);
 var fake=Squad();fake.Leader.Bot.Profile.PScav=true;Check(w.RollRushMain(fake)==null,"profile-level PlayerScav exclusion "+kind);
 s.MainObjectives.Add(new(){Type=MainObjectiveType.LootValue});s.MainObjectives.Add(new(){Type=MainObjectiveType.ExtractCamp});
 Check(!s.MainObjectives[1].CanPursue(s.MainObjectives)&&!s.MainObjectives[2].CanPursue(s.MainObjectives),"opening priority "+kind);
 Check(w.RollRushMain(Squad())!=null,"no target reservation "+kind);
 Run(s,w);Check(m.Completed,"eventual finish "+kind);Check(s.MainObjectives[1].CanPursue(s.MainObjectives),"ordinary mains resume "+kind);
}
{
 var(s,w,m)=Setup("Spawn");Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(121);Check(w.RollRushMain(Squad())==null,"late spawn cannot reset start window");
 Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(301);Tick(s,w);Check(m.Completed&&m.Rush.Status.Contains("window"),"absolute spawn deadline");
}
{
 var(s,w,m)=Setup("Custom");for(var i=0;i<10;i++)Tick(s,w);var anchor=m.Position;Tick(s,w,true,2);Check(m.Rush.Status=="paused"&&!m.Completed,"combat pause");
 Check(!m.Rush.Owns(s.Leader),"combat releases movement");Run(s,w);Check(m.Completed,"combat resumes");
}
{
 var(s,w,m)=Setup("Boss",[Point("Boss",10,"near-straight"),Point("Boss",30,"short-path")]);
 NavMesh.Route=p=>p.x==10?[new(),new(500,0,0),p]:[new(),p];
 // Match the real helper: sum every segment, including the detour.
 for(var i=0;i<3;i++)Tick(s,w);
 Check(m.Position.x==30,"path cost wins over Euclidean proximity");
 var enemy=new Enemy {IsVisible=false};enemy.Person.Profile.Info.Settings.Role=Role.bossSanitar;s.Leader.Bot.EnemiesController.EnemyInfos["boss"]=enemy;
 Tick(s,w);Check(!m.Completed,"unknown boss presence does not finish search");enemy.IsVisible=true;Tick(s,w,true);Check(m.Completed&&m.Rush.Status=="boss seen","local native perception finishes search in combat");
}
{
 var(s,w,m)=Setup("Boss");NavMesh.Reachable=false;Run(s,w,160);Check(m.Completed&&m.Rush.Snapshot()[0].State.StartsWith("skipped"),"unreachable sector skipped with reason");
}
{
 var(s,w,m)=Setup("Custom");Tick(s,w);s.ExtractRequested=true;Tick(s,w);Check(m.Completed&&m.Rush.Status.Contains("extraction"),"urgent extraction supersedes rush");
}
{
 var(s,w,m)=Setup("Marked");var door=w.RushDoor("door");Run(s,w);Check(door.UnlockCalls==1&&door.DoorState==EDoorState.Open,"100 percent local marked unlock");
 (s,w,m)=Setup("Marked");door=w.RushDoor("door");door.DoorState=EDoorState.Open;Run(s,w);Check(door.UnlockCalls==0&&m.Completed,"open door skips unlock");
}
{
 var(s,w,m)=Setup("Marked");w.Exhausted=false;w.Loot=new(500,WaypointCategory.ContainerLoot,"loot",new(202,0,0),1,new(),new(),new());
 for(var i=0;i<20;i++){Tick(s,w);Move(s);if(m.Rush.Status=="looting")break;}
 Tick(s,w);Tick(s,w,true);w.Exhausted=true;Run(s,w);Check(m.Completed,"loot interruption cannot strand plan");
}
{
 var(s,w,m)=Setup("Custom");var before=NavMesh.Calls;Tick(s,w);Check(NavMesh.Calls-before<=1,"sorting path budget per tick");var second=Squad();var other=w.RollRushMain(second);second.MainObjectives=[other];before=NavMesh.Calls;w.TickRush(second,false);Check(NavMesh.Calls==before,"shared work budget across squads in same frame");
}
{
 var(s,w,m)=Setup("Custom");s.Personality=new(){MainCount=2};ServerConfig.Rush.Average.Chance=1;
 Orbit.Sain.MainObjectiveBuilder.Generate(s,w);
 Check(s.MainObjectives.Count==2&&s.MainObjectives.Count(x=>x.Type==MainObjectiveType.Rush)==1&&s.MainObjectives[0].Type==MainObjectiveType.Rush,"rush consumes exactly one opening main slot");
 var scav=Squad("PlayerScav");scav.Leader.Bot.Profile.PScav=true;Orbit.Sain.MainObjectiveBuilder.Generate(scav,w);
 Check(scav.MainObjectives.All(x=>x.Type!=MainObjectiveType.Rush),"builder excludes PlayerScavs");
 var settings=new RushSettings();settings.Maps["bigmap"]=[Point("Custom",100,"wire")];settings.Maps["Interchange"]=new();
 var wire=System.Text.Json.JsonSerializer.Serialize(settings,new System.Text.Json.JsonSerializerOptions{PropertyNamingPolicy=System.Text.Json.JsonNamingPolicy.SnakeCaseLower});
#if SPT5
 var loaded=OrbitJson.Deserialize<RushSettings>(wire, OrbitJson.With(System.Text.Json.JsonNamingPolicy.SnakeCaseLower));
#else
 var loaded=Newtonsoft.Json.JsonConvert.DeserializeObject<RushSettings>(wire,new Newtonsoft.Json.JsonSerializerSettings {
     ContractResolver=new Newtonsoft.Json.Serialization.DefaultContractResolver {
         NamingStrategy=new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy { ProcessDictionaryKeys=false }
     }
 });
#endif
 Check(loaded.Points("bigmap").Count==1&&loaded.Points("bigmap")[0].Id=="wire","client wire replaces native points without duplicates");
 Check(loaded.Points("Interchange").Count==0,"client preserves empty map");
}
{
 var(s,w,m)=Setup("Custom");UnityEngine.Random.value=1;Check(w.RollRushMain(s)!=null,"100% rush survives inclusive random endpoint");
 ServerConfig.Rush.Average.Chance=0;UnityEngine.Random.value=0;Check(w.RollRushMain(s)==null,"0% never rushes");
}

void Equip(Agent a, float zoom=4, string weapon="assaultRifle") {
 a.Player.HandsController.Item=new(){WeapClass=weapon,Sights=new(){new(){Zoom=zoom}}};
}
(Squad,WaypointSystem,MainObjective) Sniper(bool elevated=false) {
 Reset();Physics.Blocked=false;Physics.Roof=elevated;Physics.HitDistance=0;SniperCombat.Clear();
 ServerConfig.Rush.Average.SniperHoldMin=10;ServerConfig.Rush.Average.SniperHoldMax=10;
 var s=Squad();Equip(s.Leader);var w=new WaypointSystem();w.Setup([new(){Id="watch",Name="Watch",Kind="Sniper",X=150,Elevated=elevated}]);
 var m=w.RollRushMain(s);s.MainObjectives=[m];return(s,w,m);
}
{
 var(s,w,m)=Sniper();Check(m!=null&&m.Rush.Kind=="Sniper","scoped PMC can select sniper");
 foreach(var category in new[]{"Scav","PlayerScav","Boss"}){var other=Squad(category);Equip(other.Leader);Check(w.RollRushMain(other)==null,"sniper excludes "+category);}
 var noScope=Squad();Check(w.RollRushMain(noScope)==null,"no optic prevents roll");
 Equip(noScope.Leader,3);Check(w.RollRushMain(noScope)==null,"zoom threshold enforced");
 Equip(noScope.Leader,6,"pistol");Check(w.RollRushMain(noScope)==null,"scoped pistol excluded");
 Equip(noScope.Leader,6);Check(w.RollRushMain(noScope)!=null,"maximum magnification accepted");
 Check(w.RollRushMain(noScope)!=null,"sniper target shared across squads");
 Run(s,w);Check(m.Completed&&m.Rush.Status=="completed","sniper holds then resumes");
 Check(m.CampElapsed>=10&&m.CampTargetDuration==10,"hold timer exposed to RR");
 Check(s.Leader.Objective.Location==null&&s.Leader.Guard.CoverPoint==null,"end releases orders and guard");
}
{
 var(s,w,m)=Sniper(true);Run(s,w);Check(m.Completed&&m.Position.y>=3,"elevated seed resolves roof");
 (s,w,m)=Sniper(true);Physics.Roof=false;Run(s,w);Check(m.Completed&&m.Rush.Status.Contains("roof missing"),"roof never falls back to ground");
 (s,w,m)=Sniper();NavMesh.Reachable=false;Run(s,w,600);Check(m.Completed&&m.Rush.Status=="no advancing site approach","unconnected perch rejected");
 (s,w,m)=Sniper();NavMesh.SampleOffset=new(0,3,0);Run(s,w);Check(m.Completed&&m.Rush.Status.Contains("post height mismatch"),"wrong floor rejected: "+m.Rush.Status);
 (s,w,m)=Sniper();Physics.Blocked=true;Run(s,w);Check(m.Completed&&m.Rush.Status.Contains("sightline blocked"),"wall-facing post rejected");
}
{
 var(s,w,m)=Sniper();s.Members.Add(new(){Id=2,Squad=s});
 for(int i=0;i<30&&!m.Completed;i++){var before=NavMesh.Calls;Tick(s,w);Check(NavMesh.Calls-before<=1,"one sniper path per shared tick");Move(s);}
 Check(m.Rush.Status=="holding","hold established");
 Check(s.Members[1].Objective.Location!=null&&s.Members[1].Objective.Location.Position!=s.Leader.Objective.Location.Position,"distinct follower position");
 var held=m.CampElapsed;Tick(s,w,true);Check(m.Rush.Status=="paused"&&!m.Rush.Owns(s.Leader),"combat releases ORBIT control");
 Run(s,w);Check(m.Completed&&m.CampElapsed>=held,"returns after combat without resetting duration");
}
{
 var(s,w,m)=Sniper();Tick(s,w);Equip(s.Leader,1);for(int i=0;i<30;i++)Tick(s,w);Check(m.Completed&&m.Rush.Status=="scoped weapon unavailable","equipment revalidated");
 (s,w,m)=Sniper();s.Leader.IsDormant=true;s.Leader.GhostBestWeapon=s.Leader.Player.HandsController.Item;s.Leader.Player.HandsController.Item=null;
 Run(s,w);Check(m.Completed&&m.CampElapsed>=10,"ghost equipment and holding supported");
 (s,w,m)=Sniper();Tick(s,w);s.ExtractRequested=true;Tick(s,w);Check(m.Completed,"extraction ends sniper");
 (s,w,m)=Sniper();m.Rush.End(s,w,"strategy deactivated");Check(m.Completed,"end before first tick safe");
}
{
 var(s,w,m)=Sniper();for(int i=0;i<10;i++){Tick(s,w);Move(s);}var bot=s.Leader.Bot;
 var enemy=new Enemy{IsVisible=true};enemy.Person.Position=s.Leader.Position+new Vector3(100,0,0);bot.Memory.GoalEnemy=enemy;
 Check(SniperCombat.CanHold(bot),"safe distant visible target retains post");
 bot.Memory.IsUnderFire=true;Check(!SniperCombat.CanHold(bot),"incoming fire releases combat bias");bot.Memory.IsUnderFire=false;
 enemy.Person.Position=s.Leader.Position+new Vector3(40,0,0);Check(!SniperCombat.CanHold(bot),"close enemy releases combat bias");enemy.Person.Position=s.Leader.Position+new Vector3(100,0,0);
 var near=new Enemy{IsVisible=true};near.Person.Position=s.Leader.Position+new Vector3(30,0,0);bot.EnemiesController.EnemyInfos["near"]=near;
 Check(!SniperCombat.CanHold(bot),"other close threat releases combat bias");bot.EnemiesController.EnemyInfos.Clear();
 enemy.CanShoot=false;Check(!SniperCombat.CanHold(bot),"no firing line retains original combat");enemy.CanShoot=true;
 bot.WeaponManager.Reload.Reloading=true;Check(!SniperCombat.CanHold(bot),"reload retains original combat");bot.WeaponManager.Reload.Reloading=false;
 s.Leader.LastHpDropTime=Time.time;Check(!SniperCombat.CanHold(bot),"fresh wound retains original combat");s.Leader.LastHpDropTime=-999;
 Time.time+=3;Check(!SniperCombat.CanHold(bot),"stale lease expires");
}
{
 var(s,w,m)=Sniper();s.Members.Add(new(){Id=2,Squad=s});
 for(int i=0;i<15;i++){Tick(s,w);Move(s);}
 var follower=s.Members[1];var old=follower.Objective.Location;
 follower.Objective.Status=ObjectiveStatus.Failed;Tick(s,w);
 Check(follower.Objective.Location!=null&&follower.Objective.Location!=old,"failed cover retries another position");
 for(int i=0;i<10&&!m.Completed;i++){follower.Objective.Status=ObjectiveStatus.Failed;Tick(s,w);}
 Check(!m.Completed&&m.Rush.Status=="holding","repeated follower placement failures preserve the sniper hold");
 Run(s,w);Check(m.Completed&&m.Rush.Status=="completed","hold still completes normally without mandatory cover");
}

WorkQueueScenarios.Run(Check);
{
 var(first,w,m)=Setup("Boss");
 var squads=new List<Squad>{first};
 for(int i=0;i<7;i++){var next=Squad();next.MainObjectives=[w.RollRushMain(next)];squads.Add(next);}
 // The first squad never arrives and never enters combat. All others still get routes.
 for(int frame=1;frame<=180;frame++) {
  Time.frameCount=frame;Time.time=1+frame/60f;
  if(frame%30==1)foreach(var squad in squads)w.TickRush(squad,false);
  w.PumpWork();
 }
 Check(squads.All(x=>x.Leader.Objective.Location!=null),"all eight fixed-order squads depart within three seconds while first is walking");
 Check(squads.All(x=>!x.MainObjectives[0].Completed),"work fairness does not skip objectives");
 var pending=Squad();pending.MainObjectives=[w.RollRushMain(pending)];
 Time.frameCount++;Time.time+=.5f;w.TryOperationWork(m.Rush);w.TickRush(pending,false);
 pending.Leader.IsActive=false;Time.frameCount++;Time.time+=.02f;w.PumpWork();
 Check(pending.MainObjectives[0].Rush.Status=="paused"&&pending.Leader.Objective.Location==null,"deferred work rechecks combat before assigning movement");
 pending.Leader.IsActive=true;pending.ExtractRequested=true;Time.frameCount++;w.TickRush(pending,false);
 Check(pending.MainObjectives[0].Completed,"extraction cancels waiting rush");
}
{
 var(s,w,m)=Sniper();for(int i=0;i<100&&m.Rush.Status!="holding";i++){Tick(s,w);Move(s);}
 Check(m.Rush.Status=="holding","sniper ready for shared-budget regression");
 w.Setup([Point("Boss",250)]);var other=Squad();other.MainObjectives=[w.RollRushMain(other)];
 Time.frameCount++;Time.time+=.5f;var count=NavMesh.Calls;w.TickRush(s,false);w.TickRush(other,false);
 Check(NavMesh.Calls>count,"holding sniper leaves calculation slot available to another squad");
}
Console.WriteLine($"PASS {checks} rush checks (production planner, selection, settings and route search)");

{
 var(s,w,m)=Sniper(true);
 Tick(s,w);Check(m.Rush.Status=="approaching site"&&s.Leader.Objective.Location!=null,"distant sniper first receives a building approach");
 Check(m.Position.y==0,"remote survey does not prematurely select roof");
 Move(s);Run(s,w);Check(m.Rush.Status=="completed","roof surveyed after actual approach");
}
Console.WriteLine($"PASS {checks} including staged sniper site approach");

// Raid215: own-kill looting is temporary, including when it begins after combat.
{
 var(s,w,m)=Setup("Boss",[Point("Boss",20,"near"),Point("Boss",100,"far")]);
 for(int i=0;i<4;i++)Tick(s,w);
 var target=m.Position;var snapshot=m.Rush.Snapshot();
 Tick(s,w,true);s.Leader.InFlight=true;
 var corpse=new Waypoint(999,WaypointCategory.Corpse,"own kill",new(15,0,0),1,new(),new(),new());
 s.Leader.Objective.Location=corpse;
 for(int i=0;i<20;i++)Tick(s,w,delta:50);
 Check(!m.Completed && m.Rush.Status=="looting own kill","loot does not terminate Boss Rush or consume travel timeout");
 Check(m.Position==target && m.Rush.Index==0,"pause preserves current site and visit progress");
 Check(s.Leader.Objective.Location==corpse,"rush does not steal corpse objective");
 s.Leader.InFlight=false;s.Leader.Objective.Location=null;Run(s,w);
 Check(m.Completed && m.Rush.Index==2 && m.Rush.Status=="boss not found","after loot visits all remaining boss sites");
}
{
 var(s,w,m)=Setup("Boss");s.Leader.InFlight=true;Tick(s,w);
 Check(!m.Completed&&m.Rush.Status=="looting own kill","busy before initial ranking waits");
 s.Leader.InFlight=false;Run(s,w);Check(m.Rush.Index==1,"initial busy member resumes");
 (s,w,m)=Setup("Boss");s.Leader.Bot.IsDead=true;Tick(s,w);
 Check(m.Completed&&m.Rush.Status=="no remaining member","actual death remains terminal");
}
{
 var(s,w,m)=Setup("Boss",[Point("Boss",1000,"far-complete"),Point("Boss",550,"near-staged")]);
 NavMesh.Result=p=>p.x==550?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
 NavMesh.Route=p=>p.x==550?[new(),new(80,0,0)]:[new(),p];
 for(int i=0;i<6;i++){var before=NavMesh.Calls;Tick(s,w);Check(NavMesh.Calls-before<=1,"one ranking query per shared tick");}
 Check(m.Position.x==550&&m.Rush.Status=="approach","staged nearby site competes with complete distant site");
 NavMesh.Result=null;
 (s,w,m)=Setup("Boss",[Point("Boss",1000,"first-far"),Point("Boss",550,"last-near")]);
 NavMesh.SampleOk=false;for(int i=0;i<9;i++)Tick(s,w);
 Check(m.Position.x==550,"all unresolved uses distance estimate instead of catalogue order");
}
Console.WriteLine($"PASS {checks} including raid215 busy rush and staged ranking regressions");

Raid216Tests.Run(Check); Console.WriteLine($"PASS {checks} including raid216 staged Rush regressions");

foreach (var ghost in new[]{false,true})
{
 var(s,w,m)=Setup("Marked"); s.Leader.IsDormant=ghost;
 var door=w.RushDoor("door"); var openedAt=-1f; var calls=0;
 w.OpenRushDoor=(a,d)=>{calls++;openedAt=Time.time;d.DoorState=EDoorState.Interacting;return true;};
 for(var i=0;i<100 && openedAt<0;i++){Tick(s,w);Move(s);}
 Check(openedAt>0 && calls==1,"marked delegates real opening after local unlock");
 for(var i=0;i<40;i++)
 {
  s.Leader.Objective.Status=ObjectiveStatus.Failed; Tick(s,w);
  Check(!m.Completed && m.Rush.Status=="opening door","delayed door animation does not consume navigation retries");
  Check(s.Leader.Position.x==200,"bot waits outside until door actually opens");
 }
 Check(calls==1,"no duplicate interaction while native door is busy");
 door.DoorState=EDoorState.Open; Tick(s,w);
 Check(m.Rush.Status=="entering room" && !m.Completed,"open state starts room entry, not completion");
 Run(s,w); Check(m.Completed && m.Rush.Status=="completed" && s.Leader.Position.x==202,"marked enters room before finishing");
}
{
 var(s,w,m)=Setup("Marked"); var calls=0; w.OpenRushDoor=(a,d)=>{calls++;return false;};
 Run(s,w,200); Check(m.Completed && m.Rush.Status=="failed: door interaction failed" && calls==2,"rejected open is bounded and never counts as a visit");
}
Console.WriteLine($"PASS {checks} including raid217 delayed marked door regressions");
Raid218Tests.Run(Check); Console.WriteLine($"PASS {checks} including raid218 native room and complete collection regressions");

Raid221Tests.Run(Check); Console.WriteLine($"PASS {checks} including height-aware approaches");
{
 var(s,w,m)=Sniper(true); s.Leader.Position=new(150,0,0);
 NavMesh.SampleQuery=(p,r)=>(p.x>=140 && p.x<=160 && Math.Abs(p.z)<=10,p);
 NavMesh.PathQuery=(a,b,p)=> { var ok=(b-new Vector3(150,7,0)).sqrMagnitude>9 && b.y>=6;
   p.status=ok?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathInvalid;p.corners=ok?[a,b]:[a];return ok; };
 Run(s,w,1000);
 Check(m.Completed && m.Rush.Status=="completed","unreachable first sniper post replaced by connected alternative");
 Check((m.Position-new Vector3(150,7,0)).sqrMagnitude>=9,"failed post not selected repeatedly");
 NavMesh.SampleQuery=null;NavMesh.PathQuery=null;
}
Console.WriteLine($"PASS {checks} including alternate sniper posts");
{
 var s=Squad();s.TimeExtractThresholdSeconds=float.NaN;
 Check(Orbit.Tasks.RaidTimeExtraction.SecondsUntilDeparture(s)==null&&float.IsNaN(s.TimeExtractThresholdSeconds),"telemetry never rolls extraction threshold");
 s.TimeExtractThresholdSeconds=600;
 Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(1800);
 Check(Orbit.Tasks.RaidTimeExtraction.SecondsUntilDeparture(s)==1200,"countdown uses actual raid timer and existing threshold");
 Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(3500);
 Check(Orbit.Tasks.RaidTimeExtraction.SecondsUntilDeparture(s)==0,"departure countdown clamps at zero");
}
Console.WriteLine($"PASS {checks} including raid231 departure telemetry");
WoodsRushTests.Run(Check);
Console.WriteLine($"PASS {checks} including Woods Custom rush handoffs");
