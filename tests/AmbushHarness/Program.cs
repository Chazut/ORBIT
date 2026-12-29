using Orbit.Tasks;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using Orbit.Sain;
using UnityEngine;
using UnityEngine.AI;

int checks=0, nextId=0;
void Check(bool ok,string reason) { checks++;if(!ok)throw new Exception(reason); }
Waypoint Point(int id,Vector3 p,WaypointCategory kind=WaypointCategory.Synthetic,MonoBehaviour target=null)=>new(id,kind,"test",p,1,new(),new(),target);
Squad Squad(int n=2) { var s=new Squad();for(int i=0;i<n;i++)s.Members.Add(new(){Id=++nextId,Squad=s,Position=new(100+i*5,0,100)});s.Objective.Location=Point(500,new(200,0,200));s.Objective.StartTime=10;s.Objective.Duration=200;return s; }
MainObjective Kill(float duration=60,string floor=null)=>new(){Type=MainObjectiveType.Kills,KillAmbush=true,Position=new(120,0,100),CellCoords=new(1,1),KillZoneCenter=new(120,0,100),KillZoneRadius=80,ZoneFloorId=floor,KillsRoamTargetDuration=duration};
(WaypointSystem,AmbushSite) World(CampSiteKind kind=CampSiteKind.Hotspot)
{
 var ws=new WaypointSystem();var s=Squad();
 if(kind==CampSiteKind.Hotspot){ws.Add(Point(1,new(120,0,100)));return(ws,ws.CreateKillMainCampSite(Kill()));}
 if(kind==CampSiteKind.Extract)ws.Add(Point(2,new(120,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 if(kind==CampSiteKind.Airdrop)ws.RegisterAmbushAirdrop(new(){transform=new(){position=new(120,0,100)}});
 var sites=new List<AmbushSite>();ws.CollectAmbushSites(s,kind,200,sites);Check(sites.Count==1,"catalog "+kind);return(ws,sites[0]);
}
void Begin(Squad s,WaypointSystem ws,AmbushSite site,MainObjective main=null)
{
 var positions=new Dictionary<Agent,CoverPoint>();for(int i=0;i<s.Size;i++)positions.Add(s.Members[i],new(new(130,0,110+i*5),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit));
 s.Camp.Begin(s,site,positions,ws,main);
}
void Arrive(Squad s){foreach(var a in s.Members){a.Position=a.Objective.Location.Position;a.Objective.Status=ObjectiveStatus.Finished;}}
void Reset(){Singleton<AbstractGame>.Instance=new();ServerConfig.Loot=new();Time.time=100;Time.frameCount=0;NavMesh.Route=null;ServerConfig.Ambush=new();ServerConfig.MainObjectives=new();ServerConfig.PlayerScav=new();Physics.Blocked=false;NavMesh.Reachable=true;NavMesh.SampleOk=true;NavMesh.SampleOffset=default;UnityEngine.Random.value=0;}
bool Start(AmbushDirector director,Squad squad,bool pending=false) {
 var result=pending?director.TryStartPending(squad):director.TryStart(squad);
 var field=typeof(AmbushDirector).GetField("_formations",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
 var jobs=(System.Collections.IDictionary)field.GetValue(director);
 for(int i=0;i<500&&jobs.Contains(squad);i++) {Time.frameCount++;result=pending?director.TryStartPending(squad):director.TryStart(squad);}
 Check(!jobs.Contains(squad),"formation calculation settles within bounded test frames");
 return result;
}
if (args.Contains("--kill-cover-only")) { KillCoverFallbackTests.Run(); return; }
AirdropContinuationTests.Run();
AirdropRouteTests.Run();
GeometryCoverTests.Run();
KillCoverFallbackTests.Run();
InitialKillSearchTests.Run();
Reset();
// Defaults, validation and the wire contract used by old presets without personality fields.
ServerConfig.Ambush.Validate();
foreach(var style in new[]{ServerConfig.Ambush.Timmy,ServerConfig.Ambush.Cautious,ServerConfig.Ambush.Average,ServerConfig.Ambush.Aggressive,ServerConfig.Ambush.VeryAggressive,ServerConfig.Ambush.PlayerScavStyle}) {
 Check(style.KillAmbushChance>=0&&style.KillAmbushChance<=1,"valid kill chance");
 Check(style.ExtractDurationMin<=style.ExtractDurationMax&&style.AirdropDurationMin<=style.AirdropDurationMax,"duration ordering");
}
Check(ServerConfig.Ambush.Cautious.ExtractMainChance>ServerConfig.Ambush.VeryAggressive.ExtractMainChance,"personality frequency");
Check(ServerConfig.Ambush.Cautious.AirdropDurationMin>ServerConfig.Ambush.VeryAggressive.AirdropDurationMax,"personality duration");
foreach(var mutate in new Action<AmbushSettings>[] {s=>s.Hotspots=null,s=>s.CheckInterval=0,s=>s.Cautious=null,s=>s.Average.ExtractDurationMax=1,s=>s.Extracts.DistanceMax=1,s=>s.Average.AirdropChance=float.NaN,s=>s.VeryAggressive.KillAmbushChance=2}) {
 var cfg=new AmbushSettings();mutate(cfg);var rejected=false;try{cfg.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"invalid config rejected");
}
var oldConfig=System.Text.Json.JsonSerializer.Deserialize<AmbushSettings>("{\"MaxActiveSquads\":1,\"MaxCampsPerSquad\":1,\"Hotspots\":{\"MaxSquads\":1,\"Chance\":0.9,\"SearchRadius\":125}}");
oldConfig.Validate();Check(oldConfig.Hotspots.SearchRadius==125&&oldConfig.Cautious.KillAmbushChance==.65f,"old presets retain geometry and seed new profiles");
var json=System.Text.Json.JsonSerializer.Serialize(oldConfig);Check(!json.Contains("MaxSquads")&&!json.Contains("MaxActiveSquads")&&!json.Contains("MaxCampsPerSquad"),"retired caps disappear on save");
// Each main has its own one-shot mode; extract camps take a share of main slots, not detours.
foreach(var archetype in Enum.GetValues<PersonalityArchetype>()) {
 Reset();var ws=new WaypointSystem();var s=Squad();s.Personality=new(){Archetype=archetype};var style=AmbushDirector.Style(s);style.ExtractMainChance=0;style.KillAmbushChance=1;
 var previous=s.MainObjectives;
 using var steps=MainObjectiveBuilder.GenerateSteps(s,ws,null).GetEnumerator();
 Check(steps.MoveNext() && ReferenceEquals(previous,s.MainObjectives),"deferred probes never publish a partial mission");
 while(steps.MoveNext()) {}
 Check(s.MainObjectives.Count==1&&s.MainObjectives[0].Type==MainObjectiveType.Kills&&s.MainObjectives[0].KillAmbush,"kill ambush generation "+archetype);
 Check(s.MainObjectives[0].KillsRoamTargetDuration==60&&s.MainObjectives[0].KillZoneRadius==80,"kill budget and zone preserved "+archetype);
 style.KillAmbushChance=0;MainObjectiveBuilder.Generate(s,ws);Check(!s.MainObjectives[0].KillAmbush,"zero chance means roam "+archetype);
 style.ExtractMainChance=1;ws.Add(Point(33,new(160,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));MainObjectiveBuilder.Generate(s,ws);
 Check(s.MainObjectives[0].Type==MainObjectiveType.ExtractCamp&&!s.ExtractRequested,"extract camp is a main without real extraction "+archetype);
 Check(s.MainObjectives[0].CampTargetDuration==0,"extract camp has no fixed hold budget "+archetype);
}
Reset();{
 var s=Squad();s.Leader.BotCategory="PlayerScav";s.Leader.Bot.Profile.PScav=true;s.Leader.Bot.Profile.Info.Settings.Role=Role.Scav;var ws=new WaypointSystem();
 Check(ReferenceEquals(AmbushDirector.Style(s),ServerConfig.Ambush.PlayerScavStyle),"PlayerScav separate profile");
 ServerConfig.Ambush.PlayerScavStyle.ExtractMainChance=0;ServerConfig.Ambush.PlayerScavStyle.KillAmbushChance=1;MainObjectiveBuilder.Generate(s,ws);Check(s.MainObjectives[0].KillAmbush,"PlayerScav main mode");
 ServerConfig.Ambush.PlayerScavStyle.ExtractMainChance=1;MainObjectiveBuilder.Generate(s,ws);Check(s.MainObjectives[0].Type==MainObjectiveType.LootValue,"missing extract loot fallback");
 ws.Add(Point(44,new(160,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));NavMesh.Reachable=false;MainObjectiveBuilder.Generate(s,ws);Check(s.MainObjectives[0].Type==MainObjectiveType.LootValue,"unreachable exit fallback");
}
Reset();{
 var(ws,site)=World();var s=Squad();var main=Kill(60);s.MainObjectives.Add(main);Begin(s,ws,site,main);
 Time.time+=25;Check(s.Camp.Tick(s,ws)&&!s.Camp.Holding&&main.CampElapsed==0,"approach never consumes hold budget");Arrive(s);Check(s.Camp.Tick(s,ws)&&main.CampStartedAt==Time.time,"arrival starts main hold");
 Time.time+=20;s.Camp.Tick(s,ws);Check(main.CampElapsed==20&&!main.Completed,"hold makes progress");
 s.Leader.Bot.Memory.HaveEnemy=true;Time.time+=1;Check(!s.Camp.Tick(s,ws)&&main.CampElapsed==20&&!main.Completed,"combat releases positions without consuming fight time");
 Time.time+=200;s.Leader.Bot.Memory.HaveEnemy=false;Begin(s,ws,site,main);Arrive(s);s.Camp.Tick(s,ws);Time.time+=39;Check(s.Camp.Tick(s,ws)&&!main.Completed,"resumed main uses remaining budget");
 Time.time+=1;Check(!s.Camp.Tick(s,ws)&&main.Completed&&main.CampElapsed==60,"kill completes exactly its existing duration");
 Check(!s.ExtractRequested&&s.Objective.Duration==0,"next mission may be selected after hold");
}
foreach(CampSiteKind kind in Enum.GetValues<CampSiteKind>()) {
 Reset();var(ws,site)=World(kind);var dir=new AmbushDirector(ws);var active=new List<Squad>();ServerConfig.Ambush.Average.AirdropChance=1;
 // More than the previous global cap, all targeting the exact same point, without releasing anyone.
 for(int i=0;i<8;i++) {
  var s=Squad();s.Camp.NextCheck=Time.time;
  if(kind==CampSiteKind.Hotspot)s.MainObjectives.Add(Kill());
  if(kind==CampSiteKind.Extract)s.MainObjectives.Add(new(){Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site,CampTargetDuration=60});
  Check(Start(dir,s),"shared target admits squad "+i+" "+kind);active.Add(s);Time.time+=1;
 }
 Check(active.All(s=>s.Camp.Active),"all formations remain active "+kind);dir.Prune(new List<Squad>());Check(active.All(s=>!s.Camp.Active),"removed formations cleaned "+kind);
}
Reset();{
 var(ws,site)=World();var s=Squad();var dir=new AmbushDirector(ws);s.Camp.NextCheck=Time.time;
 Check(!Start(dir,s),"standalone hotspot never starts without Kill main");
 s.MainObjectives.Add(new(){Type=MainObjectiveType.Kills,Position=site.Position,KillsRoamTargetDuration=60});Check(!Start(dir,s),"roaming Kill main never rerolls to ambush");
 s.MainObjectives[0]=Kill();s.Camp.NextCheck=Time.time+999;Check(Start(dir,s),"main camp ignores airdrop cooldown");
 var s2=Squad();s2.MainObjectives.Add(Kill());Check(!Start(dir,s2),"formation planning paced across squads");Time.time+=.5f;Check(Start(dir,s2),"pacing never reserves the target");
}
Reset();{
 var(ws,site)=World();var s=Squad();var rule=ServerConfig.Ambush.Hotspots;var occupied=new List<Vector3>();var budget=24;
 Check(ws.TryPickAmbushCover(s.Leader,site,rule,occupied,ref budget,out var first),"cover reachable");occupied.Add(first.Position);
 Check(ws.TryPickAmbushCover(s.Members[1],site,rule,occupied,ref budget,out var second)&&(first.Position-second.Position).sqrMagnitude>=16,"spacing within squad");
 var count=ws.CoverQueries;budget=24;ws.TryPickAmbushCover(s.Leader,site,rule,new(),ref budget,out _);Check(count==ws.CoverQueries,"cover lookup cached");
 NavMesh.Reachable=false;budget=2;var paths=NavMesh.Calls;Check(!ws.TryPickAmbushCover(s.Leader,site,rule,new(),ref budget,out _)&&NavMesh.Calls-paths<=2,"bounded path work");NavMesh.Reachable=true;
 Physics.Blocked=true;budget=24;Check(!ws.TryPickAmbushCover(s.Leader,site,rule,new(),ref budget,out _),"closed sightline refused");Physics.Blocked=false;
 site.ZoneRadius=5;budget=24;Check(!ws.TryPickAmbushCover(s.Leader,site,rule,new(),ref budget,out _),"watchpoints must stay inside Kill zone");
 var m=Kill(60,"upstairs");Check(ws.CreateKillMainCampSite(m)==null,"wrong-floor points refused");ws.Add(Point(78,new(130,6,100)));var scoped=ws.CreateKillMainCampSite(m);Check(scoped!=null&&scoped.Position.y==6,"Kill floor respected");
 m.KillZoneCenter=new(350,0,350);m.KillZoneRadius=20;Check(ws.CreateKillMainCampSite(m)==null,"cannot borrow another main zone");
}
foreach(var interrupt in new Action<Squad>[] {s=>s.GhostFightUntil=Time.time+10,s=>s.Members[0].IsActive=false,s=>s.Members[0].Bot.Memory.HaveEnemy=true,s=>s.Members[0].Bot.Memory.IsUnderFire=true,s=>s.ExtractRequested=true,s=>s.Members[0].SoloExtractRequested=true,s=>s.Members[0].Player.HealthController.IsAlive=false,s=>s.Members[0].Objective.Status=ObjectiveStatus.Failed,s=>s.CorpseEscort.Active=true,s=>s.Members.Add(new(){Id=4}),s=>s.Members.RemoveAt(0),s=>s.Objective.Location=null,s=>s.InvestigateNoisePosition=new(30,0,40)}) {
 Reset();var(ws,site)=World();var s=Squad();var main=Kill();Begin(s,ws,site,main);interrupt(s);Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active&&!main.Completed,"interrupted main remains pending");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);foreach(var status in Enum.GetValues<EExfiltrationStatus>()) {((ExfiltrationPoint)site.Exfil.Target).Status=status;Check(ws.IsAmbushSiteAvailable(site,"PMC")== (status is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown),"exit status "+status);}
 var s=Squad();((ExfiltrationPoint)site.Exfil.Target).Status=EExfiltrationStatus.RegularMode;var m=new MainObjective{Type=MainObjectiveType.ExtractCamp,CampTargetDuration=30,CampSite=site};Begin(s,ws,site,m);Arrive(s);s.Camp.Tick(s,ws);Time.time+=30;Check(s.Camp.Tick(s,ws)&&!m.Completed&&!s.ExtractRequested,"extract camp ignores old 30-second budget");
 Time.time+=1800;Check(s.Camp.Tick(s,ws)&&!m.Completed,"extract-only squad holds until raid-time request");
 s.ExtractRequested=true;Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active&&s.Camp.Slots.Count==0,"time-based extraction releases all camp orders");
}
// TiMBo's nearby exit must wait for every ordinary main, including multi-step goals.
foreach(var kind in new[]{MainObjectiveType.Kills,MainObjectiveType.LootValue,MainObjectiveType.Quest,MainObjectiveType.MultiStep}) {
 Reset();var(ws,site)=World(CampSiteKind.Extract);var s=Squad();var dir=new AmbushDirector(ws);
 var camp=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};
 var other=new MainObjective{Type=kind,Position=new(300,0,300)};s.MainObjectives.Add(camp);s.MainObjectives.Add(other);
 Check(!camp.CanPursue(s.MainObjectives)&&other.CanPursue(s.MainObjectives),"defer extraction attraction until "+kind);
 Check(MainObjective.HasPendingExtractCamp(s.MainObjectives),"planned camp delays routine loot departures "+kind);
 Check(!Start(dir,s)&&!s.Camp.Active,"nearby extract cannot preempt "+kind);
 other.Completed=true;Check(camp.CanPursue(s.MainObjectives)&&Start(dir,s),"extract becomes eligible after "+kind);
 Arrive(s);s.Camp.Tick(s,ws);Time.time+=90;
 Check(s.Camp.Tick(s,ws)&&!camp.Completed,"final camp remains active "+kind);
 s.Leader.Bot.Memory.HaveEnemy=true;Check(!s.Camp.Tick(s,ws)&&!camp.Completed,"combat interrupts without completing final camp "+kind);
 s.Leader.Bot.Memory.HaveEnemy=false;Time.time+=6;
 Check(Start(dir,s),"final camp resumes after combat "+kind);
 camp.Completed=true;Check(!camp.CanPursue(s.MainObjectives)&&!MainObjective.HasPendingExtractCamp(s.MainObjectives),"retired camp stops blocking departures "+kind);
}
foreach(var playerScav in new[]{false,true}) {
 Reset();var(ws,site)=World(CampSiteKind.Extract);var s=Squad();
 if(playerScav){s.Leader.Bot.Profile.PScav=true;s.Leader.Bot.Profile.Info.Settings.Role=Role.Scav;}
 var camp=new MainObjective{Type=MainObjectiveType.ExtractCamp,CampSite=site};s.MainObjectives.Add(camp);
 Begin(s,ws,site,camp);Arrive(s);s.Camp.Tick(s,ws);
 var timer=Singleton<AbstractGame>.Instance.GameTimer;
 timer.SessionTime=null;RaidTimeExtraction.Check(s);Check(float.IsNaN(s.TimeExtractThresholdSeconds),"wait for raid timer before rolling "+playerScav);
 timer.SessionTime=TimeSpan.FromSeconds(3600);timer.PastTime=TimeSpan.FromSeconds(3239);
 RaidTimeExtraction.Check(s);Check(!s.ExtractRequested&&!camp.Completed,"camp persists before time threshold "+playerScav);
 timer.PastTime=TimeSpan.FromSeconds(3240);RaidTimeExtraction.Check(s);
 Check(s.ExtractRequested&&s.RaidTimeDeparture&&camp.Completed&&s.ExtractRequestedReason.Contains("raid time low"),"time threshold completes camp and requests extraction "+playerScav);
 Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active,"time threshold releases formation "+playerScav);
}
foreach (var reason in new[] { "loot threshold", "all mains done" })
{
 Reset();
 var s=Squad();s.ExtractRequested=true;s.ExtractRequestedReason=reason;
 var timer=Singleton<AbstractGame>.Instance.GameTimer;
 timer.SessionTime=TimeSpan.FromSeconds(3600);timer.PastTime=TimeSpan.FromSeconds(3239);
 RaidTimeExtraction.Check(s);
 Check(!s.RaidTimeDeparture&&s.ExtractRequestedReason==reason,"ordinary departure before threshold "+reason);
 timer.PastTime=TimeSpan.FromSeconds(3240);RaidTimeExtraction.Check(s);
 var timedReason=s.ExtractRequestedReason;
 Check(s.RaidTimeDeparture&&timedReason.Contains("raid time low"),"time threshold supersedes "+reason);
 timer.PastTime=TimeSpan.FromSeconds(3250);RaidTimeExtraction.Check(s);
 Check(s.ExtractRequestedReason==timedReason,"time departure only triggers once "+reason);
}
Reset();{
 var s=Squad();var m=new MainObjective{Type=MainObjectiveType.ExtractCamp};s.MainObjectives.Add(m);
 Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(3500);ServerConfig.Loot.ExtractAllowedFor=ExtractFaction.None;
 RaidTimeExtraction.Check(s);Check(!s.ExtractRequested,"faction extraction opt-out preserved");
 ServerConfig.Loot.ExtractAllowedFor=ExtractFaction.Pmc;RaidTimeExtraction.Check(s);
 Check(s.ExtractRequested&&!m.Completed,"time limit leaves unreached camp unfinished");
}
Reset();{
 var ws=new WaypointSystem();ws.Add(Point(33,new(320,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 var s=Squad();s.Personality=new(){MainCount=3};AmbushDirector.Style(s).ExtractMainChance=1;
 MainObjectiveBuilder.Generate(s,ws);
 Check(s.MainObjectives.Count>1&&s.MainObjectives.Count(m=>m.Type==MainObjectiveType.ExtractCamp)==1,"at most one camp per squad");
 Check(s.MainObjectives.Last().Type==MainObjectiveType.ExtractCamp,"camp displayed after ordinary mains");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Airdrop);var s=Squad();Begin(s,ws,site);foreach(var a in s.Members)a.IsDormant=true;Check(s.Camp.Tick(s,ws)&&s.Members.All(a=>a.IsDormant),"camp does not force Ghost wakes");s.Camp.End(s,"test");ServerConfig.Ambush.Average.AirdropChance=1;Time.time=s.Camp.NextCheck;Check(!Start(new AmbushDirector(ws),s),"same squad cannot camp same drop repeatedly");
}
foreach(var outcome in new[]{"success","failed","combat","extract","target-gone","approach-timeout","disabled"}) {
 Reset();var(ws,site)=World(CampSiteKind.Airdrop);var squad=Squad();var mission=squad.Objective.Location;var duration=squad.Objective.Duration;
 Begin(squad,ws,site);
 foreach(var a in squad.Members){a.Position=a.Objective.Location.Position;a.Objective.Status=ObjectiveStatus.Finished;}
 squad.Camp.Tick(squad,ws);Time.time+=ServerConfig.Ambush.Average.AirdropDurationMax+1;
 Check(squad.Camp.Tick(squad,ws),"handoff "+outcome);var looter=squad.Camp.Looter;var target=looter.Objective.Location;
 Check(target.Target==site.Drop&&target.Category==WaypointCategory.ContainerLoot,"normal container pipeline "+outcome);
 Check(squad.Members.Count(a=>a.Objective.Location==target)==1,"one looter "+outcome);
 Check(squad.Camp.Owns(squad.Members[1])&&squad.Members[1].Objective.Status==ObjectiveStatus.Finished,"others cover "+outcome);
 Check(ws.Claims[target.Id]==looter.Id,"exclusive claim "+outcome);
 if(outcome=="approach-timeout") { Time.time+=ServerConfig.Ambush.TravelTimeout+1; }
 else {
  looter.InFlight=true;looter.Objective.Status=ObjectiveStatus.Looting;
  Check(squad.Camp.Tick(squad,ws),"own running loot preserves detour "+outcome);
  looter.InFlight=false;
 }
 if(outcome=="success") { squad.CompletedPoiIds.Add(target.Id);squad.Objective.Duration=0;looter.Objective.Status=ObjectiveStatus.Finished; }
 if(outcome=="failed")looter.Objective.Status=ObjectiveStatus.Failed;
 if(outcome=="combat")looter.Bot.Memory.HaveEnemy=true;
 if(outcome=="extract")squad.ExtractRequested=true;
 if(outcome=="target-gone")site.Drop=null;
 if(outcome=="disabled")ServerConfig.Ambush.Enabled=false;
 Check(!squad.Camp.Tick(squad,ws)&&!squad.Camp.Active,"terminal state "+outcome);
 Check(ws.Claims.Count==0,"claims released "+outcome);
 Check(squad.Objective.Location==mission&&squad.Objective.Duration==duration,"mission restored "+outcome);
 if(outcome=="success")Check(squad.CompletedPoiIds.Contains(target.Id),"consumed crate blacklist retained");
}
foreach(var refusal in new[]{"unreachable","looting-disabled","other-owner","consumed"}) {
 Reset();var(ws,site)=World(CampSiteKind.Airdrop);var squad=Squad();Begin(squad,ws,site);
 foreach(var a in squad.Members){a.Position=a.Objective.Location.Position;a.Objective.Status=ObjectiveStatus.Finished;}
 squad.Camp.Tick(squad,ws);Time.time+=ServerConfig.Ambush.Average.AirdropDurationMax+1;
 Check(ws.TryGetAmbushLoot(squad.Leader,site,out var target),"resolve shared loot target");
 if(refusal=="unreachable")NavMesh.Reachable=false;
 if(refusal=="looting-disabled")foreach(var a in squad.Members)a.LootEnabled=false;
 if(refusal=="other-owner")ws.TryClaim(target.Id,99);
 if(refusal=="consumed")squad.CompletedPoiIds.Add(target.Id);
 Check(!squad.Camp.Tick(squad,ws)&&!squad.Camp.Active,"unavailable crate resumes mission "+refusal);
 if(refusal=="other-owner")Check(ws.Claims[target.Id]==99,"foreign claim preserved");
}
Reset();{
 var ws=new WaypointSystem();var drop=new LootableContainer{transform=new(){position=new(120,400,100)}};
 var site=ws.RegisterReleasedAirdrop(drop,new(120,0,100));
 Check(site!=null&&!site.Landed&&site.Position.y==0,"release uses ground estimate before landing");
 Check(ws.RegisterReleasedAirdrop(drop,new(120,0,100))==null,"duplicate release ignored");
 var dir=new AmbushDirector(ws);var squads=Enumerable.Range(0,8).Select(_=>Squad()).ToList();
 ServerConfig.Ambush.Average.AirdropChance=1;
 foreach(var s in squads)s.Camp.NextCheck=Time.time+999;
 var paths=NavMesh.Calls;dir.OnAirdropReleased(site,squads);
 Check(squads.All(s=>s.Camp.PendingAirdrop==site),"release bypasses periodic timer for every eligible squad");
 Check(NavMesh.Calls==paths,"release roll does not run squad path queries");
 Check(squads.All(s=>s.Camp.AirdropStage=="approach"&&!s.Camp.Active),"temporary approach exists from decision");
 var row=squads[0].Camp.GetAirdropObjective();Check(row.Type=="Airdrop"&&row.AirdropStage=="approach"&&!row.AirdropLanded&&row.Y==0,"real telemetry DTO exposes accepted intent and ground target");
 Check(squads[0].MainObjectives.Count==0,"temporary telemetry never becomes a real strategic main");
 Check(!ws.TryGetAmbushLoot(squads[0].Leader,site,out _),"airborne crate cannot be looted");
 Check(Start(dir,squads[0],true)&&squads[0].Camp.Active,"accepted squad gets formation before landing");
 Check(dir.TryStartPending(squads[1])&&!squads[1].Camp.Active,"second formation waits for shared path budget");
 Time.time+=.5f;Check(Start(dir,squads[1],true)&&squads[1].Camp.Active,"second squad also targets same drop");
 var s0=squads[0];Arrive(s0);s0.Camp.Tick(s0,ws);Check(s0.Camp.AirdropStage=="waiting","arrival changes temporary stage");
 Time.time+=120;Check(s0.Camp.Tick(s0,ws)&&s0.Camp.Looter==null,"expired hold waits for crate landing");
 row=s0.Camp.GetAirdropObjective();Check(row.AirdropStage=="waiting"&&!row.AirdropLanded&&row.CampElapsed==row.CampTargetDuration,"waiting telemetry caps elapsed time at budget");
 var oldRevision=Orbit.Api.OrbitTelemetry.MainObjectivesRevision;drop.transform.position=new(121,0,101);ws.RegisterAmbushAirdrop(drop);
 Check(site.Landed&&site.Position==drop.transform.position,"landing updates same target identity and position");
 Check(Orbit.Api.OrbitTelemetry.MainObjectivesRevision>oldRevision,"landing refreshes RR immediately");
 Check(ws.RegisterReleasedAirdrop(drop,new(120,0,100))==null,"late duplicate cannot reset landed state");
 Check(s0.Camp.Tick(s0,ws)&&s0.Camp.AirdropStage=="loot"&&s0.Camp.Looter!=null,"landed crate hands off to one looter");
 row=s0.Camp.GetAirdropObjective();Check(row.AirdropStage=="loot"&&row.AirdropLanded&&row.AirdropId==drop.GetInstanceID().ToString()&&row.X==121,"loot telemetry preserves target identity and corrected position");
 Check(s0.Members.Count(a=>a.Objective.Location.Target==drop)==1,"remaining squad member keeps cover");
 s0.Camp.Looter.Objective.Status=ObjectiveStatus.Finished;Check(!s0.Camp.Tick(s0,ws)&&s0.Camp.AirdropTarget==null,"completion removes temporary detour");
 Check(s0.Camp.GetAirdropObjective()==null,"ended telemetry removes row");
 dir.Prune(new List<Squad>());Check(squads.All(s=>!s.Camp.Active&&s.Camp.PendingAirdrop==null),"prune clears queued and active detours");
}
foreach(var reason in new[]{"combat","extract","disabled","missing"}) {
 Reset();var ws=new WaypointSystem();var site=ws.RegisterReleasedAirdrop(new(){transform=new(){position=new(120,400,100)}},new(120,0,100));
 var s=Squad();var dir=new AmbushDirector(ws);ServerConfig.Ambush.Average.AirdropChance=1;dir.OnAirdropReleased(site,new[]{s});
 if(reason=="combat")s.Leader.Bot.Memory.HaveEnemy=true;
 if(reason=="extract")s.ExtractRequested=true;
 if(reason=="disabled")ServerConfig.Ambush.Enabled=false;
 if(reason=="missing")site.Drop=null;
 if(reason=="timeout")Time.time+=ServerConfig.Ambush.TravelTimeout;
 Check(!Start(dir,s,true)&&(reason=="combat" ? s.Camp.AirdropPaused && s.Camp.AirdropTarget==site : s.Camp.AirdropTarget==null),"pending interruption "+reason);
}
Reset();{
 var ws=new WaypointSystem();var site=ws.RegisterReleasedAirdrop(new(),new(120,0,100));var dir=new AmbushDirector(ws);
 var fighting=Squad();fighting.Leader.Bot.Memory.HaveEnemy=true;
 var distant=Squad();distant.Leader.Position=new(999,0,999);
 var cooldown=Squad();cooldown.Camp.AirdropCooldownUntil=Time.time+2;
 ServerConfig.Ambush.Average.AirdropChance=1;dir.OnAirdropReleased(site,new[]{fighting,distant,cooldown});
 Check(new[]{fighting,distant,cooldown}.All(s=>s.Camp.PendingAirdrop==null),"release respects combat distance and real cooldown");
 var unwilling=Squad();ServerConfig.Ambush.Average.AirdropChance=0;dir.OnAirdropReleased(site,new[]{unwilling});
 Check(unwilling.Camp.PendingAirdrop==null,"zero personality chance refuses release");
 var waiting=Squad();ServerConfig.Ambush.Average.AirdropChance=1;dir.OnAirdropReleased(site,new[]{waiting});ws.HaveCover=false;
 Check(Start(dir,waiting,true)&&waiting.Camp.Active&&waiting.Camp.PendingAirdrop==null,"no cover starts direct approach at release");
 Check(waiting.Camp.Duration==0&&waiting.Camp.Looter==null,"airborne crate has no ambush delay and cannot be looted");
 var paths=NavMesh.Calls;Time.time+=1;waiting.Camp.Tick(waiting,ws);Check(NavMesh.Calls==paths,"waiting for landing does not repeat navigation searches");
 Arrive(waiting);waiting.Camp.Tick(waiting,ws);Check(waiting.Camp.AirdropStage=="waiting","direct approach waits for landing in RR");
 ws.RegisterAmbushAirdrop(site.Drop);Check(waiting.Camp.Tick(waiting,ws)&&waiting.Camp.Looter!=null,"landing starts direct loot without an ambush timer");
 Check(waiting.Camp.AirdropStage=="loot"&&waiting.Camp.GetAirdropObjective().CampTargetDuration==0,"RR reports direct loot and zero hold");
}
foreach(var requireCover in new[]{true,false}) {
 Reset();ServerConfig.Ambush.RequireCover=requireCover;ServerConfig.Ambush.Average.AirdropChance=1;
 var(ws,site)=World(CampSiteKind.Airdrop);ws.HaveCover=false;var s=Squad();s.Camp.NextCheck=Time.time;
 var mission=s.Objective.Location;var duration=s.Objective.Duration;
 Check(Start(new AmbushDirector(ws),s)&&s.Camp.Looter!=null,"landed no-cover opportunity loots immediately "+requireCover);
 Check(s.Camp.Duration==0&&s.Members.Count(a=>a.Objective.Location.Target==site.Drop)==1,"one looter without a hold "+requireCover);
 Check(s.Members[1].Objective.Location.Category==WaypointCategory.Synthetic&&s.Camp.Owns(s.Members[1]),"followers approach nearby positions "+requireCover);
 Check((s.Members[1].Objective.Location.Position-site.Position).sqrMagnitude<225,"followers stay near the crate "+requireCover);
 s.Camp.Looter.Objective.Status=ObjectiveStatus.Finished;
 Check(!s.Camp.Tick(s,ws)&&ws.Claims.Count==0&&s.Objective.Location==mission&&s.Objective.Duration==duration,"direct loot releases claim and resumes mission "+requireCover);
}
foreach(var refusal in new[]{"combat","extract","disabled","other-owner","looting-disabled","target-gone"}) {
 Reset();var ws=new WaypointSystem{HaveCover=false};var site=ws.RegisterReleasedAirdrop(new(){transform=new(){position=new(120,0,100)}},new(120,0,100));
 var s=Squad();s.Camp.SelectAirdrop(s,site);Check(new AmbushDirector(ws).TryStartPending(s),"prepare direct approach "+refusal);
 if(refusal=="combat")s.Leader.Bot.Memory.HaveEnemy=true;
 if(refusal=="extract")s.ExtractRequested=true;
 if(refusal=="disabled")ServerConfig.Ambush.Enabled=false;
 if(refusal=="looting-disabled")foreach(var a in s.Members)a.LootEnabled=false;
 ws.RegisterAmbushAirdrop(site.Drop);
 if(refusal=="other-owner"){ws.TryGetAmbushLoot(s.Leader,site,out var target);ws.TryClaim(target.Id,999);}
 if(refusal=="target-gone")site.Drop=null;
 Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active&&s.Camp.Looter==null,"direct loot preserves interruption/availability checks "+refusal);
 if(refusal=="other-owner")Check(ws.Claims.Values.Single()==999,"direct fallback preserves foreign claim");
}
Reset();{
 var(ws,site)=World();ws.HaveCover=false;var s=Squad();s.MainObjectives.Add(Kill());
 Check(!Start(new AmbushDirector(ws),s)&&!s.Camp.Active,"hotspot without cover never becomes direct loot");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Airdrop);Physics.Blocked=true;var s=Squad();s.Camp.NextCheck=Time.time;ServerConfig.Ambush.Average.AirdropChance=1;
 Check(Start(new AmbushDirector(ws),s)&&s.Camp.Looter!=null,"blocked ambush sightline does not prevent reachable crate loot");
 Check(s.Camp.Duration==0,"failed sightline bypasses camp delay");
}
Reset();{
 var ws=new WaypointSystem{HaveCover=false};var site=ws.RegisterReleasedAirdrop(new(),new(120,0,100));var s=Squad();s.Camp.SelectAirdrop(s,site);
 NavMesh.Reachable=false;var dir=new AmbushDirector(ws);var paths=NavMesh.Calls;
 Check(Start(dir,s,true)&&!s.Camp.Active&&s.Camp.PendingAirdrop==site,"no reachable approach keeps bounded retry");
 Check(NavMesh.Calls-paths<=24,"direct fallback bounds path queries");
 Time.time+=ServerConfig.Ambush.TravelTimeout;Check(!Start(dir,s,true)&&s.Camp.AirdropTarget==null,"impossible direct approach expires");
}
Console.WriteLine($"PASS: {checks} combined ambush and airdrop handoff checks");

Reset();{
 var(ws,site)=World(CampSiteKind.Extract);var exit=(ExfiltrationPoint)site.Exfil.Target;var squad=Squad();
 foreach(var r in new[]{
  new ExfiltrationRequirement{Requirement=ERequirementState.Empty,RequiredSlot=EFT.InventoryLogic.EquipmentSlot.Backpack},
  new ExfiltrationRequirement{Requirement=ERequirementState.EmptyOrSize,RequiredSlot=EFT.InventoryLogic.EquipmentSlot.Backpack},
  new ExfiltrationRequirement{Requirement=ERequirementState.HasItem,Id="5c12688486f77426843c7d32"},
  new ExfiltrationRequirement{Requirement=ERequirementState.Reference,Id="Alpinist"}}) {
  exit.Requirements=new[]{r};Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"restricted camp rejected");
  Check(ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average)==null,"restricted extract never rolled");
  var sites=new List<AmbushSite>();ws.CollectAmbushSites(squad,CampSiteKind.Extract,200,sites);Check(sites.Count==0,"restricted extract excluded from nearby catalogue");
 }
 exit.Requirements=new[]{new ExfiltrationRequirement{Requirement=ERequirementState.WorldEvent}};
 exit.Conditional=true;
 Check(ws.IsAmbushSiteAvailable(site,"PMC"),"active switch exit can still be camped");
 exit.Requirements=new[]{new ExfiltrationRequirement{Requirement=ERequirementState.Empty,RequiredSlot=EFT.InventoryLogic.EquipmentSlot.ArmorVest}};
 Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"unsupported equipment requirement is excluded");
 exit.Status=EExfiltrationStatus.AwaitsManualActivation;Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"inactive exit remains excluded");
}
Console.WriteLine($"PASS {checks} including extract camp restrictions");

// FQ- on Woods: the same exit succeeded for ordinary extraction after the camp
// approach had exhausted its retries on the wrong side of the lake.
void WoodsCamp(bool reverse=false, bool direct=false, bool interrupted=false, bool slow=false)
{
 Reset();
 var ws=new WaypointSystem{RecordedMap="Woods"};
 var squad=Squad();
 var exit=reverse ? new Vector3(-56.91f,-5.34f,352.83f) : new Vector3(349.04f,-11.75f,358.58f);
 var start=reverse ? new Vector3(349.04f,-11.75f,358.58f)
  : slow ? new Vector3(-56.91f,-5.34f,352.83f) : new Vector3(-208.59f,-1.86f,202.66f);
 if(slow)ServerConfig.Ambush.TravelTimeout=15f;
 foreach(var member in squad.Members)member.Position=start;
 ws.Add(Point(623,exit,WaypointCategory.Exfil,new ExfiltrationPoint()));
 var main=ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average);
 squad.MainObjectives=[main];
 var ring=ServerConfig.Ambush.Extracts.DistanceMax;
 // Use independent coordinates from the recorded extraction mesh, not the planner's output.
 var shore=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"WoodsLakePaths.txt"))
  .Where(s=>!s.StartsWith("#")).SkipLast(1).Select(s=>{
   var p=s.Split(' ')[^1].Split(',').Select(v=>float.Parse(v,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
   return new Vector3(p[0],p[1],p[2]);
  }).ToList();
 if(reverse)shore.Reverse();else if(!slow)shore.RemoveAt(0);
 var next=0;
 NavMesh.Route=(a,b,path)=>{
  var atRing=MathF.Abs(Vector3.Distance(b,exit)-ring)<.1f;
  var connected=atRing ? direct || next==shore.Count : next<shore.Count && b==shore[next];
  path.status=connected?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
  path.corners=connected?[a,b]:[a,a];
  return true;
 };
 void Tick()
 {
  Time.frameCount++;Time.time+=1;var calls=NavMesh.Calls;
  ws.TickExtractCampApproach(squad);ws.PumpWork();
  Check(NavMesh.Calls-calls<=3,"shore guidance shares the route search budget");
 }
 for(int i=0;i<80 && !main.Completed;i++)
 {
  Tick();
  if(ExtractCampApproach.Category(squad,squad.Leader)=="SearchingAmbushExtract")break;
  if(squad.Leader.Objective.Location is not { Name:"Extract camp approach" } order)continue;
  Check(squad.Members.All(m=>m.Objective.Location?.Position==order.Position),"members follow the same camp leg");
  if(!direct && next<shore.Count)
  {
   Check(order.Position==shore[next],"connected shore guides are traversed in order");
   if(interrupted && next==1)
   {
    squad.Leader.Bot.Memory.HaveEnemy=true;Tick();
    Check(!ExtractCampApproach.Owns(squad,squad.Leader),"combat releases the shore order");
    squad.Leader.Bot.Memory.HaveEnemy=false;
    foreach(var member in squad.Members)member.Position=shore[^1];
    next=shore.Count;
    continue;
   }
   if(slow)
   {
    // At 23:35 FQ- had to move away from the exit for several consecutive legs.
    // Each leg takes longer than the idle timeout, but its guide gets closer.
    var origin=squad.Leader.Position;
    for(int step=1;step<=18;step++)
    {
     foreach(var member in squad.Members)member.Position=origin+(order.Position-origin)*(step/20f);
     Tick();
     Check(!main.Completed && squad.Leader.Objective.Location==order,"outward progress around the lake is not a stall");
    }
   }
   next++;
  }
  else Check(MathF.Abs(Vector3.Distance(order.Position,exit)-ring)<.1f,"direct camp routing stops at cover range");
  Arrive(squad);
 }
 Check(!main.Completed && main.Position==exit && !squad.ExtractRequested
  && ExtractCampApproach.Category(squad,squad.Leader)=="SearchingAmbushExtract"
  && MathF.Abs(Vector3.Distance(squad.Leader.Position,exit)-ring)<.1f,
  "FQ- reaches the original camp ring without extracting or abandoning the main");
}
WoodsCamp();
WoodsCamp(reverse:true);
WoodsCamp(direct:true);
WoodsCamp(interrupted:true);
WoodsCamp(slow:true);

Reset();{
 var ws=new WaypointSystem();var squad=Squad();
 ws.Add(Point(61,new(110,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 ws.Add(Point(62,new(350,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 NavMesh.Reachable=false;var before=NavMesh.Calls;
 UnityEngine.Random.value=0;var far=ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average);
 Check(far.Position.x==350,"far extract eligible even when direct path is unavailable");
 UnityEngine.Random.value=.9f;var near=ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average);
 Check(near.Position.x==110,"each exit can be rolled independently of spawn");
 UnityEngine.Random.value=1;Check(ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average)!=null,"inclusive random endpoint still selects an eligible exit");
 Check(NavMesh.Calls==before&&ws.ReachabilityQueries==0,"extract selection makes zero path queries");
 squad.MainObjectives=[far];NavMesh.Reachable=true;UnityEngine.Random.value=0;
 // Only local legs are connected in this model; the full route returns a useful partial endpoint.
 NavMesh.Route=(a,b,path)=>{var distance=Vector3.Distance(a,b);path.status=distance>85?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;path.corners=[a,Vector3.MoveTowards(a,b,MathF.Min(distance,80))];return true;};
 var legs=new List<float>();
 for(int tick=0;tick<100&&!far.Completed;tick++){
  Time.frameCount++;Time.time+=.5f;var calls=NavMesh.Calls;ws.TickExtractCampApproach(squad);ws.PumpWork();
  Check(NavMesh.Calls-calls<=3,"approach route work stays bounded");
  if(squad.Leader.Objective.Location is {} point && Vector3.Distance(squad.Leader.Position,point.Position)>3){legs.Add(point.Position.x);Arrive(squad);}
  if(Vector3.Distance(squad.Leader.Position,far.Position)<=55)break;
 }
 Check(legs.Count>=3&&legs.SequenceEqual(legs.OrderBy(x=>x)),"far extract approached with successive connected legs");
 Check(!far.Completed&&Vector3.Distance(squad.Leader.Position,far.Position)>=ServerConfig.Ambush.Extracts.DistanceMin,"approach stops outside extraction trigger");
 Time.frameCount++;Time.time+=.5f;ws.TickExtractCampApproach(squad);
 Check(squad.Members.All(x=>ExtractCampApproach.Owns(squad,x)),"waiting for cover retains movement ownership");
 squad.Leader.Bot.Memory.HaveEnemy=true;Time.frameCount++;Time.time+=.5f;ws.TickExtractCampApproach(squad);
 Check(squad.Members.All(x=>!ExtractCampApproach.Owns(squad,x)),"combat releases extract approach orders");
 squad.Leader.Bot.Memory.HaveEnemy=false;squad.ExtractRequested=true;Time.frameCount++;ws.TickExtractCampApproach(squad);
 Check(!ExtractCampApproach.Owns(squad,squad.Leader),"real extraction has priority over camping");
}
Reset();{
 var ws=new WaypointSystem();var squad=Squad();ws.Add(Point(71,new(350,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 var main=ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average);squad.MainObjectives=[main];NavMesh.SampleOk=false;
 for(int tick=0;tick<160&&!main.Completed;tick++){Time.frameCount++;Time.time+=.5f;ws.TickExtractCampApproach(squad);ws.PumpWork();}
 Check(main.Completed&&squad.Leader.Objective.Location?.Name!="Extract camp approach","unreachable objective fails after bounded staged attempts");
 Check(Orbit.Log.Messages.Any(x=>x.Contains("EXTRACT CAMP ROUTE:")&&x.Contains("failed")&&x.Contains("no advancing route")),"failed camp approach has diagnostic reason");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);var squad=Squad();var main=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};squad.MainObjectives=[main];
 for(int attempt=0;attempt<3;attempt++){Begin(squad,ws,site,main);squad.Camp.End(squad,"travel timeout");}
 Check(main.Completed,"repeated local cover-route failures retire extract main even if spawned near it");
}
Console.WriteLine($"PASS {checks} including staged extract-camp regressions");
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);var squad=Squad();var main=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};squad.MainObjectives=[main];
 ws.TickExtractCampApproach(squad);Check(ExtractCampApproach.Owns(squad,squad.Leader),"near exit waits at current position for cover");
 squad.Camp.SelectAirdrop(squad,ws.RegisterReleasedAirdrop(new(),new(300,0,100)));Time.frameCount++;Time.time+=.1f;ws.TickExtractCampApproach(squad);
 Check(!ExtractCampApproach.Owns(squad,squad.Leader),"pending airdrop supersedes deferred extract approach before landing");
 squad.Camp.End(squad,"test interruption");ServerConfig.Ambush.TravelTimeout=15;
 ws.HaveCover=false;var director=new AmbushDirector(ws);
 for(int i=0;i<90&&!main.Completed;i++){Time.frameCount++;Time.time+=1;director.TryStart(squad);ws.TickExtractCampApproach(squad);}
 Check(main.Completed,"nearby extract without cover cannot wait forever");
}
Console.WriteLine($"PASS {checks} including approach interruption and no-cover timeout");

Reset();{
 var(ws,site)=World(CampSiteKind.Extract);ws.HaveCover=false;var squad=Squad(1);
 var main=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};squad.MainObjectives=[main];
 var director=new AmbushDirector(ws);
 for(int i=1;i<=4;i++) {
  Time.time+=16;Start(director,squad);
  Check(main.CampSearchAttempt==i,"one new cover attempt per retry");
  Check(main.CampSearchRadius==new[]{45f,67.5f,90f,112.5f}[i-1],"local cover radius expands through four bounded attempts");
  if(i<4)Check(!main.Completed,"intermediate cover failure does not finish main");
 }
 Check(main.Completed&&main.CampState=="failed"&&main.CampFailure.Contains("cover search exhausted"),"four failures reported as abandoned camp");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);ws.HaveCover=false;var squad=Squad(1);
 var main=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};squad.MainObjectives=[main];
 var director=new AmbushDirector(ws);Start(director,squad);
 site.Covers.Add(new(site.Position+new Vector3(75,-5,0),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit));
 Time.time+=16;Check(!Start(director,squad),"second attempt refuses cover beyond its67.5m ring");
 Physics.LinecastQuery=(eye,target)=>target.z<site.Position.z+1;Time.time+=16;Check(Start(director,squad),"third attempt accepts 75m cover with a view of the exit perimeter");
 Physics.LinecastQuery=null;
 Check(main.CampSearchAttempt==3&&main.CampState=="approach","RR records successful attempt as approach");
 Arrive(squad);squad.Camp.Tick(squad,ws);Check(main.CampState=="holding","RR enters holding only after reaching cover");
}
Console.WriteLine($"PASS {checks} including local cover expansion and camp states");

foreach(var ghost in new[]{false,true})foreach(var blocked in new[]{false,true}) {
 Reset();var ws=new WaypointSystem();var squad=Squad(1);squad.Leader.IsDormant=ghost;
 ws.Add(Point(89,new(1000,0,100),WaypointCategory.Exfil,new ExfiltrationPoint()));
 var main=ws.RollExtractCampMain(squad,ServerConfig.Ambush.Average);squad.MainObjectives=[main];
 var director=new AmbushDirector(ws);var legs=new List<Vector3>();var reached=false;
 NavMesh.Route=(a,b,path)=> {
  var obstacle=a.x>=250&&a.z<=120;
  var sideways=!blocked&&b.z>120&&b.x<=a.x+85;
  var distance=Vector3.Distance(a,b);
  var end=obstacle?(sideways?b:a):Vector3.MoveTowards(a,b,MathF.Min(distance,80));
  path.status=obstacle&&!sideways||distance>85?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
  path.corners=[a,end];return true;
 };
 for(int tick=0;tick<1500&&!main.Completed;tick++) {
  Time.frameCount++;Time.time+=.1f;var calls=NavMesh.Calls;
  if(Vector3.Distance(squad.Leader.Position,main.Position)>55) {
   var probes=ws.CoverQueries;director.TryStart(squad);
   Check(ws.CoverQueries==probes&&main.CampSearchAttempt==0,"remote approach never consumes cover attempts");
  }
  ws.TickExtractCampApproach(squad);ws.PumpWork();
  Check(NavMesh.Calls-calls<=3,"obstacle search remains within3 navigation calls per frame");
  if(squad.Leader.Objective.Location is {} point&&Vector3.Distance(squad.Leader.Position,point.Position)>3) {
   Check(legs.All(p=>Vector3.Distance(p,point.Position)>=5),"staged approach never repeats an old leg");
   legs.Add(point.Position);Arrive(squad);
  }
  if(Vector3.Distance(squad.Leader.Position,main.Position)<=55){reached=true;break;}
 }
 Check(blocked?main.Completed&&!reached:reached&&!main.Completed,"obstacle outcome "+ghost+" "+blocked);
 if(!blocked)Check(legs.Count>8&&legs.Any(p=>p.z>120),"long approach takes a lateral detour then resumes toward exit");
 Check(main.CampSearchRadius==0,"navigation detour never expands cover radius");
}
foreach(var kind in new[]{CampSiteKind.Extract,CampSiteKind.Hotspot,CampSiteKind.Airdrop}) {
 Reset();var(ws,site)=World(kind);var squad=Squad(2);
 var main=new MainObjective{Type=kind==CampSiteKind.Extract?MainObjectiveType.ExtractCamp:MainObjectiveType.Kills,Position=site.Position,CampSite=site,KillsRoamTargetDuration=60};
 Begin(squad,ws,site,main);Check(!squad.Camp.IsExtractCamper(squad.Leader),"approach is not an installed camper");
 squad.Leader.Position=squad.Leader.Objective.Location.Position;squad.Leader.Objective.Status=ObjectiveStatus.Finished;
 squad.Camp.Tick(squad,ws);
 Check(squad.Camp.IsExtractCamper(squad.Leader)==(kind==CampSiteKind.Extract),"only an arrived extract camper receives snapshot eligibility");
 Check(!squad.Camp.IsExtractCamper(squad.Members[1]),"traveling squadmate cannot borrow hold state");
 squad.Leader.Position+=new Vector3(3.1f,0,0);Check(!squad.Camp.IsExtractCamper(squad.Leader),"displaced camper ineligible");
 squad.Leader.Position=squad.Leader.Objective.Location.Position;main.Completed=true;
 Check(!squad.Camp.IsExtractCamper(squad.Leader),"completed camp ineligible");
 main.Completed=false;squad.Camp.End(squad,"combat");Check(!squad.Camp.IsExtractCamper(squad.Leader),"released camp cannot initiate more hearing encounters");
}
Console.WriteLine($"PASS {checks} including raid236 obstacle navigation and extract camper membership");

{
 Reset();Check(ServerConfig.Ambush.Airdrops.SearchRadius==500,"500m default release and periodic radius");
 var site=new AmbushSite {Kind=CampSiteKind.Airdrop,Position=new(600,0,100)};
 var ws=new WaypointSystem();var director=new AmbushDirector(ws);var s=Squad();
 Orbit.Log.Messages.Clear();PerformanceJournal.Events.Clear();
 director.OnAirdropReleased(site,[s]);
 Check(s.Camp.PendingAirdrop==site,"500m release boundary accepted");
 Check(PerformanceJournal.Events.Any(x=>x.Contains("source=release reason=selected")&&x.Contains("roll=0.000")),"accepted release includes actual draw in journal");
 s=Squad();site.Position=new(601,0,100);director.OnAirdropReleased(site,[s]);
 Check(s.Camp.PendingAirdrop==null&&PerformanceJournal.Events.Last().Contains("reason=out of range")&&PerformanceJournal.Events.Last().Contains("roll=none"),"outside500 has no draw");
 site.Position=new(250,0,100);UnityEngine.Random.value=.9f;director.OnAirdropReleased(site,[s]);
 Check(PerformanceJournal.Events.Last().Contains("reason=roll rejected")&&PerformanceJournal.Events.Last().Contains("roll=0.900"),"failed probability is distinguished from eligibility");
 s.Leader.InFlight=true;director.OnAirdropReleased(site,[s]);
 Check(PerformanceJournal.Events.Last().Contains("reason=member looting")&&PerformanceJournal.Events.Last().Contains("roll=none"),"busy member records why draw skipped");
 Orbit.Log.InfoEnabled=false;UnityEngine.Random.value=0;s=Squad();director.OnAirdropReleased(site,[s]);
 Check(PerformanceJournal.Events.Last().Contains("reason=selected"),"Quiet leaves performance journal decision available");
 Orbit.Log.InfoEnabled=true;s=Squad();s.Leader.InFlight=true;var count=PerformanceJournal.Events.Count;
 for(int i=0;i<100;i++)director.TryStart(s);
 Check(PerformanceJournal.Events.Count==count+1,"periodic blocked diagnostics rate limited");
}
Console.WriteLine($"PASS {checks} including release decisions and500m radius");

Reset();{
 var(ws,site)=World();var dir=new AmbushDirector(ws);var squads=new[]{Squad(),Squad(),Squad()};
 foreach(var squad in squads)squad.MainObjectives=[Kill()];
 var first=Time.frameCount;
 for(int frame=0;frame<150&&!squads.All(s=>s.Camp.Active);frame++) {
  Time.frameCount++;Time.time+=.1f;
  var paths=NavMesh.Calls;var probes=ws.CoverQueries;
  dir.Prune(squads);ws.PumpFrameSearches();foreach(var squad in squads)dir.TryStart(squad);
  Check(NavMesh.Calls-paths+ws.CoverQueries-probes<=4,"shared per-frame camp query limit across squads");
 }
 Check(squads.All(s=>s.Camp.Active),"all paced formations finish without target reservation");
 Check(Time.frameCount>first+1,"formation spans frames");
}
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);var dir=new AmbushDirector(ws);var s=Squad();
 var main=new MainObjective{Type=MainObjectiveType.ExtractCamp,Position=site.Position,CampSite=site};s.MainObjectives=[main];
 Check(dir.TryStart(s)&&!s.Camp.Active,"pending search is accepted without premature camp assignment");
 s.Leader.InFlight=true;dir.Prune([s]);Time.frameCount++;ws.PumpFrameSearches();
 Check(!s.Camp.Active&&!main.Completed&&main.CampSearchAttempt==0,"temporary loot cancels search without consuming retry or failing main");
 s.Leader.InFlight=false;Time.time+=2;Check(Start(dir,s)&&s.Camp.Active,"cancelled formation restarts after loot");
}
// Raid227: no ordinary dispatch during the five-second retry or the paced search.
Reset();{
 var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill(87.90162f);s.MainObjectives=[main];
 Check(Start(dir,s)&&s.Camp.Active,"raid227 starts camp");
 s.Leader.Objective.Status=ObjectiveStatus.Failed;
 Check(!s.Camp.Tick(s,ws)&&s.Camp.RetryMain==main&&!main.Completed,"failed approach reserves same main");
 var retryAt=main.CampRetryAt;var ordinaryDispatches=0;var originalStart=s.Objective.StartTime;
 for(int tick=0;tick<9;tick++) {Time.time+=.5f;Time.frameCount++;if(!dir.TryStart(s))ordinaryDispatches++;}
 Check(ordinaryDispatches==0&&s.Leader.Objective.Location==null,"short retry never requests ordinary loot");
 Check(s.Objective.StartTime>originalStart&&main.CampElapsed==0,"retry pauses mission without consuming hold");
 Time.time=retryAt;Check(Start(dir,s)&&s.Camp.Active&&s.Camp.RetryMain==null,"same main resumes after paced search");
 Arrive(s);s.Camp.Tick(s,ws);Check(main.CampRouteFailures==0,"arrival resets consecutive route failures");
 Time.time+=87;s.Camp.Tick(s,ws);Check(!main.Completed&&main.CampElapsed==87,"raid227 hold not completed early");
 Time.time+=1;Check(!s.Camp.Tick(s,ws)&&main.Completed&&main.CampState=="completed","raid227 hold completes after 88s");
 Check(s.Camp.RetryMain==null,"successful camp never reserves retry");
}
Reset();{
 var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill();s.MainObjectives=[main];
 for(int attempt=1;attempt<=3;attempt++) {
  Check(Start(dir,s)&&s.Camp.Active,"bounded retry forms cover "+attempt);
  s.Leader.Objective.Status=ObjectiveStatus.Failed;s.Camp.Tick(s,ws);
  Check(main.CampRouteFailures==attempt,"route failure count "+attempt);
  if(attempt<3)Check(!main.Completed&&s.Camp.RetryMain==main,"retry holds reservation "+attempt);
  Time.time=main.CampRetryAt;Time.frameCount++;
 }
 Check(main.Completed&&main.CampState=="failed"&&main.CampElapsed==0&&s.Camp.RetryMain==null,"three bad covers fail explicitly without fake hold");
 Check(!Start(dir,s),"failed main cannot restart another ambush");
}
Reset();{
 var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill();s.MainObjectives=[main];Start(dir,s);
 s.Leader.Objective.Status=ObjectiveStatus.Failed;s.Camp.Tick(s,ws);ws.HaveCover=false;site.Covers.Clear();main.CampSite.Covers.Clear();
 for(int retry=0;retry<2;retry++){Time.time=main.CampRetryAt;Time.frameCount++;Start(dir,s);}
 Check(main.Completed&&main.CampState=="failed"&&s.Camp.RetryMain==null,"failed replacement cover searches are bounded too");
}
foreach(var interrupt in new Action<Squad>[] {s=>s.Leader.Bot.Memory.HaveEnemy=true,s=>s.Leader.Bot.Memory.IsUnderFire=true,
 s=>s.GhostFightUntil=Time.time+10,s=>s.ExtractRequested=true,s=>s.Leader.SoloExtractRequested=true,
 s=>s.CorpseEscort.Active=true,s=>s.InvestigateNoisePosition=new(1,0,1),s=>s.Objective.Location=null,
 s=>ServerConfig.Ambush.Hotspots.Enabled=false,s=>s.MainObjectives.Clear()}) {
 Reset();var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill();s.MainObjectives=[main];Start(dir,s);
 s.Leader.Objective.Status=ObjectiveStatus.Failed;s.Camp.Tick(s,ws);interrupt(s);dir.TryStart(s);
 Check(s.Camp.RetryMain==null&&!main.Completed,"combat emergency changed mission or settings releases retry");
}
Reset();{
 var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill();s.MainObjectives=[main];Start(dir,s);
 s.Leader.Objective.Status=ObjectiveStatus.Failed;s.Camp.Tick(s,ws);Time.time+=31;dir.TryStart(s);
 Check(main.Completed&&main.CampState=="failed"&&main.CampFailure=="cover retry timeout"&&s.Camp.RetryMain==null,"stalled reserved retry has deadline");
}
Reset();{
 var(ws,site)=World();var s=Squad(1);var dir=new AmbushDirector(ws);var main=Kill();s.MainObjectives=[main];Start(dir,s);
 s.Leader.Objective.Status=ObjectiveStatus.Failed;s.Camp.Tick(s,ws);
 s.Camp.SelectAirdrop(s,new AmbushSite{Kind=CampSiteKind.Airdrop});
 Check(s.Camp.RetryMain==null&&s.Camp.PendingAirdrop!=null,"deliberate airdrop replaces Kill retry");
 s.Camp.End(s,"strategy deactivated");Check(s.Camp.RetryMain==null,"deactivation releases reservations");
}
Console.WriteLine($"PASS {checks} including raid227 ambush retry lifecycle");

var campStart=checks;
foreach(var requirement in new[]{ERequirementState.ScavCooperation,ERequirementState.HasItem,
 ERequirementState.WearsItem,ERequirementState.Reference,ERequirementState.Train,ERequirementState.SkillLevel,
 ERequirementState.Empty,ERequirementState.EmptyOrSize,ERequirementState.NotEmpty,ERequirementState.SecretTransferItem,
 ERequirementState.WorldEvent,(ERequirementState)999}) {
 Reset();var(ws,site)=World(CampSiteKind.Extract);var exit=(ExfiltrationPoint)site.Exfil.Target;var s=Squad();
 exit.Requirements=[new(){Requirement=requirement,RequiredSlot=EFT.InventoryLogic.EquipmentSlot.ArmorVest}];
 Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"unusable requirement rejected: "+requirement);
 Check(ws.RollExtractCampMain(s,ServerConfig.Ambush.Average)==null,"no camp rolled for "+requirement);
 var nearby=new List<AmbushSite>();ws.CollectAmbushSites(s,CampSiteKind.Extract,200,nearby);
 Check(nearby.Count==0,"nearby search rejects "+requirement);
 // A site can become unavailable after assignment, while approaching or holding.
 exit.Requirements=null;var main=ws.RollExtractCampMain(s,ServerConfig.Ambush.Average);s.MainObjectives=[main];
 main.CampApproach=new(main);Check(main.CampApproach.Tick(s,ws),"valid approach starts");
 exit.Requirements=[new(){Requirement=requirement}];
 Check(!main.CampApproach.Tick(s,ws)&&main.Completed&&main.CampState=="failed","approach abandons invalid target");
 Check(s.Members.All(a=>a.Objective.Location==null),"approach orders released");
 exit.Requirements=null;Begin(s,ws,site);Arrive(s);Check(s.Camp.Tick(s,ws)&&s.Camp.Active,"valid camp holds");
 exit.Requirements=[new(){Requirement=requirement}];
 Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active,"running camp ends for "+requirement);
}
foreach(var id in new[]{"E9_sniper","Sniper_exit","customs_sniper_exit","wood_sniper_exit"})
foreach(var scene in new[]{false,true}) {
 Reset();var(ws,site)=World(CampSiteKind.Extract);var exit=(ExfiltrationPoint)site.Exfil.Target;var s=Squad();
 if(scene)exit.name=id.ToUpperInvariant();else exit.Settings.Name=id;
 Check(!ws.IsAmbushSiteAvailable(site,"PMC")&&ws.RollExtractCampMain(s,ServerConfig.Ambush.Average)==null,"flare camp excluded "+id);
 Begin(s,ws,site);Check(!s.Camp.Tick(s,ws)&&!s.Camp.Active,"existing flare camp ends "+id);
}
Reset();{
 var(ws,site)=World(CampSiteKind.Extract);var exit=(ExfiltrationPoint)site.Exfil.Target;var s=Squad();
 exit.Settings.ExfiltrationType=EExfiltrationType.SharedTimer;
 exit.Requirements=[new(){Requirement=ERequirementState.TransferItem}];
 Check(ws.IsAmbushSiteAvailable(site,"PMC"),"paid coop conversion can be camped");
 exit.Requirements=[new(){Requirement=ERequirementState.TransferItem},new(){Requirement=ERequirementState.ScavCooperation}];
 Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"payment cannot bypass coop requirement");
 exit.Requirements=[new(){Requirement=ERequirementState.TransferItem}];
 exit.Settings.ExfiltrationType=EExfiltrationType.Individual;
 Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"unsupported payment flow rejected");
 exit.Settings.ExfiltrationType=EExfiltrationType.SharedTimer;
 foreach(var status in new[]{EExfiltrationStatus.NotPresent,EExfiltrationStatus.Hidden,EExfiltrationStatus.AwaitsManualActivation,EExfiltrationStatus.UncompleteRequirements,EExfiltrationStatus.Pending}) {
  exit.Status=status;Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"unavailable paid exit rejected "+status);
 }
 exit.Conditional=true;exit.Requirements=[new(){Requirement=ERequirementState.WorldEvent}];
 foreach(var status in new[]{EExfiltrationStatus.RegularMode,EExfiltrationStatus.Countdown}) {
  exit.Status=status;Check(ws.IsAmbushSiteAvailable(site,"PMC"),"active supported switch exit allowed "+status);
  exit.Requirements=[new(){Requirement=ERequirementState.WorldEvent},new(){Requirement=ERequirementState.ScavCooperation}];
  Check(!ws.IsAmbushSiteAvailable(site,"PMC"),"switch must not bypass cooperation");
  exit.Requirements=[new(){Requirement=ERequirementState.WorldEvent}];
 }
 exit.Requirements=null;exit.Settings.Name="E2";
 Check(ws.RollExtractCampMain(s,ServerConfig.Ambush.Average)!=null,"Sewer River remains a camp target");
}
Console.WriteLine($"PASS {checks-campStart} new camp eligibility/lifecycle checks; {checks} total main-program checks");
