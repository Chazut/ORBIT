using EFT;
using Orbit.Helpers;
using System.Text.Json;
using Orbit.Config;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Server.Zones;
using Orbit.Server.Web;
using System.Text;
using System.Xml.Linq;
using Orbit.Systems;
using Orbit.Zones;
using SPTarkov.Common.Models.Logging;
using UnityEngine;
using Json = System.Text.Json.JsonSerializer;

var checks=0;
void Check(bool ok,string name) { if(!ok)throw new Exception(name);checks++; }
bool Floor(string map,string floor,float x,float y,float z)=>FloorCatalog.Matches(map,floor,x,y,z);
Check(Floor("factory4_day","base",0,0,0),"Factory ground");
Check(Floor("factory4_day","2nd-floor",0,3,0),"Lower bound belongs to upper floor");
Check(!Floor("factory4_day","2nd-floor",0,6,0),"Upper bound does not overlap");
Check(Floor("factory4_day","3rd-floor",0,6,0),"Factory third floor");
Check(Floor("factory4_day","tunnels",0,-2,0),"Factory tunnels");
Check(!Floor("factory4_day","base",0,6,0),"Base does not include upper floor");
Check(Floor("bigmap","3rd-floor",200,6,150),"Dorms overlapping metadata resolves to upper floor");
Check(!Floor("bigmap","2nd-floor",200,6,150),"Dorms lower overlapping extent excluded");
Check(!Floor("bigmap","3rd-floor",0,6,0),"Local building bounds respected");
Check(Floor("bigmap","base",0,6,0),"Outside building stays base");
Check(Floor("Sandbox","garage",80,20,100),"Garage inside bounds");
Check(!Floor("Sandbox","garage",0,20,0),"Garage outside bounds");
#if SPT5
const string mall = "Interchange";
#else
const string mall = "Interchange@rework";
#endif
Check(Floor(mall,"2nd-floor",0,28,0),"Mall floor");
Check(!Floor("Interchange","2nd-floor",300,28,0),"Mall bounds respected");
Check(Floor("laboratory","technical",-150,-2,-320),"Labs technical");
Check(Floor("unknown",null,0,99,0),"Legacy unknown map all floors");
Check(!Floor("unknown","base",0,0,0),"Unknown scoped floor fails closed");
Check(!Floor("factory4_day","future-floor",0,0,0),"Unknown floor fails closed");
Check(FloorCatalog.For("laboratory").Find("technical").TilePath!=null,"Labs has tile render");
Check(FloorCatalog.For(mall).Find("2nd-floor").HideLayers.Length==2,"Mall layers isolate the floor");
#if SPT5
Check(FloorCatalog.For("Interchange").Find("2nd-floor").Svg.EndsWith("Interchange.svg") && FloorCatalog.For("Interchange@rework")==null,"Only the active SPT 5 map has a render");
#else
Check(FloorCatalog.For("Interchange").Find("2nd-floor").Svg!=FloorCatalog.For("Interchange@rework").Find("2nd-floor").Svg,"Vanilla and rework renders remain distinct");
#endif
var svgFixture="""
<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" xml:space="preserve" viewBox="0 0 1127 947" width="1127" height="947">
  <defs><path id="outline" d="M0 0h10v10z" /></defs>
  <g id="Ground_Level"><use xlink:href="#outline" /></g>
  <g id="First_Floor" style="opacity:0.8"><use xlink:href="#outline" /></g>
  <g id="Second_Floor"><use xlink:href="#outline" /></g>
</svg>
""";
XElement SvgDocument(MapRenders.InlineRender render)=>XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(render.ImageUrl.Split(',')[1])));
XElement SvgLayer(XElement svg,string id)=>svg.Descendants().Single(e=>(string)e.Attribute("id")==id);
var groundSvg=SvgDocument(MapRenders.PrepareSvg(svgFixture,["First_Floor","Second_Floor"]));
Check(groundSvg.GetNamespaceOfPrefix("xlink")=="http://www.w3.org/1999/xlink"
    && groundSvg.Descendants().First(e=>e.Name.LocalName=="use").Attribute(XName.Get("href","http://www.w3.org/1999/xlink")).Value=="#outline",
    "Filtered SVG stays a valid standalone document with xlink references");
Check((string)groundSvg.Attribute("viewBox")=="0 0 1127 947" && (string)groundSvg.Attribute("width")=="1127"
    && (string)groundSvg.Attribute(XNamespace.Xml+"space")=="preserve","Filtering retains root geometry and XML attributes");
Check(SvgLayer(groundSvg,"Ground_Level").Attribute("style")==null
    && ((string)SvgLayer(groundSvg,"First_Floor").Attribute("style")).Contains("display:none")
    && ((string)SvgLayer(groundSvg,"Second_Floor").Attribute("style")).Contains("display:none"),"Ground render hides only the two upper floors");
Check(((string)SvgLayer(groundSvg,"First_Floor").Attribute("style")).Contains("opacity:0.8"),"Filtering preserves existing floor styles");
var upperSvg=SvgDocument(MapRenders.PrepareSvg(svgFixture,["Ground_Level","Second_Floor"]));
Check((string)SvgLayer(upperSvg,"First_Floor").Attribute("style")=="opacity:0.8"
    && ((string)SvgLayer(upperSvg,"Ground_Level").Attribute("style")).Contains("display:none"),"Each floor image filters the original independently");
foreach(var mapId in new[]{"laboratory","Labyrinth"})
    Check(FloorCatalog.For(mapId).Floors[0].Svg==null && FloorCatalog.For(mapId).Floors[0].TilePath!=null,
        "Convergence background has a base tile layer for "+mapId);
foreach(var entry in FloorCatalog.Maps)
{
    Check(entry.Value.Floors.Select(f=>f.Id).Distinct().Count()==entry.Value.Floors.Length,"Unique floor IDs: "+entry.Key);
    Check(entry.Value.Floors.All(f=>f.Extents.All(e=>e.MinY<e.MaxY)),"Ordered extents: "+entry.Key);
}
var all=new ZoneScope();
Check(all.Allows("Other"),"Missing type filter includes custom bots");
var pmc=new ZoneScope{BotTypes=["PMC"],FloorId="2nd-floor"};
Check(pmc.Allows("PMC")&&!pmc.Allows("Scav"),"Type allow list");
Check(!new ZoneScope{BotTypes=[]}.Allows("PMC"),"Empty type filter disables zone");
var copy=pmc.Copy();copy.BotTypes[0]="Scav";
Check(pmc.BotTypes[0]=="PMC","Scope copy is deep");

var roles=new (WildSpawnType Role,string Expected)[] {
    (WildSpawnType.pmcUSEC,"PMC"),(WildSpawnType.pmcBEAR,"PMC"),(WildSpawnType.assault,"Scav"),
    (WildSpawnType.pmcBot,"Raider"),(WildSpawnType.exUsec,"Rogue"),(WildSpawnType.bossKnight,"Goons"),
    (WildSpawnType.bossKilla,"Boss"),(WildSpawnType.followerBully,"Follower"),(WildSpawnType.sectantPriest,"Cultist"),
    (WildSpawnType.arenaFighter,"Bloodhound"),(WildSpawnType.untarTest,"UNTAR"),(WildSpawnType.ruafTest,"RUAF"),
    (WildSpawnType.remnantTest,"RUAF"),(WildSpawnType.blackDivTest,"BlackDivision"),(WildSpawnType.ISBTest,"ISB"),
    (WildSpawnType.CombineTest,"Combine"),(WildSpawnType.unclassifiedTest,"Other")
};
foreach(var (role,expected) in roles)
{
    var bot=new BotOwner();bot.Profile.Info.Settings.Role=role;
    Check(ZoneBotType.For(bot)==expected,"Role classification: "+role);
}
var playerScav=new BotOwner();playerScav.Profile.Info.Settings.Role=WildSpawnType.assault;
playerScav.Profile.Info.MainProfileNickname="test-player";
Check(ZoneBotType.For(playerScav)=="PlayerScav","PlayerScav distinguished from assault role");
var system=new WaypointSystem("factory4_day");
var squad=new Squad{Leader=new Agent{Position=new Vector3(10,0,10)}};
system.Add(new WaypointSystem.Zone(new Vector2(4,4),100,1,1,pmc,new Vector3(40,0,40),true));
Check(system.Attraction(squad,new(1,1)).magnitude>0,"Upstairs zone attracts from downstairs");
squad.Leader.Bot.Profile.Info.Settings.Role=WildSpawnType.assault;
Check(system.Attraction(squad,new(1,1)).magnitude==0,"Wrong type gets no attraction");
Check(system.GetPositiveForceZoneAnchors(squad).Count==0,"Wrong type gets no kill main");
squad.Leader.Bot.Profile.Info.Settings.Role=WildSpawnType.pmcUSEC;
Check(system.Floor(squad,new(4,4))=="2nd-floor","Target cell commits to zone floor");
// A positive ground-only zone reaches the edge of the Sanatorium. Its floor filter
// must not shadow the stronger all-floor destination in the centre of the resort.
var resort = new WaypointSystem("Shoreline");
var lobby = new Waypoint { Category = WaypointCategory.Synthetic, Position = new(40, .99f, 40) };
var restricted = new WaypointSystem.Zone(new(1,4), 50, 1, 1, new ZoneScope { FloorId = "base" });
var open = new WaypointSystem.Zone(new(4,4), 50, 1, 1, new ZoneScope());
resort.Add(restricted);
Check(!resort.HasReachedZoneFloor(squad,lobby,lobby.Position),"Overlapping ground zone alone restricts the landing");
resort.Add(open);
Check(resort.Floor(squad,new(4,4)) == null && resort.HasReachedZoneFloor(squad,lobby,lobby.Position),
    "Sanatorium all-floor destination overrides the weaker ground-only influence");
Check(resort.Floor(squad,new(1,4)) == "base","Stronger ground-only anchor still owns its floor");
var reversed = new WaypointSystem("Shoreline");
reversed.Add(open);
reversed.Add(restricted);
Check(reversed.Floor(squad,new(4,4)) == null && reversed.Floor(squad,new(1,4)) == "base","Order does not affect the stronger zone");
foreach (bool first in new[] { true, false })
{
    var tied = new WaypointSystem("Shoreline");
    var local = new WaypointSystem.Zone(new(4,4), 50, 1, 1, new ZoneScope { FloorId = "base" });
    tied.Add(first ? open : local);
    tied.Add(first ? local : open);
    tied.Add(new WaypointSystem.Zone(new(4,4), 50, 2, 1, new ZoneScope { BotTypes = new[] { "Scav" } }));
    Check(tied.Floor(squad,new(4,4)) == "base","Explicit floor wins equal strength and ignores other roles");
}
var below=new Waypoint{Category=WaypointCategory.Synthetic,Position=new(40,0,40)};
var upstairs=new Waypoint{Category=WaypointCategory.Synthetic,Position=new(40,4,40)};
Check(!system.AllowsFloor("2nd-floor",below)&&system.AllowsFloor("2nd-floor",upstairs),"Candidate height filter");
Check(!system.HasReachedZoneFloor(squad,upstairs,below.Position),"Arrival directly below rejected");
Check(system.HasReachedZoneFloor(squad,upstairs,upstairs.Position),"Arrival on target floor accepted");
#if SPT5
{
    var patrolMap = new WaypointSystem("Interchange",new(-60,-40));
    var scav = new Squad();
    scav.Members.Add(scav.Leader);
    scav.Leader.Squad = scav;
    scav.Leader.Bot.Profile.Info.Settings.Role = WildSpawnType.assault;
    var point = new Waypoint { Category=WaypointCategory.Synthetic, Position=new(-24,27,-1) };
    var cell = patrolMap.WorldToCell(point.Position);
    patrolMap.Add(new WaypointSystem.Zone(new(cell.x,cell.y),50,1,1,new ZoneScope {FloorId="3rd-floor"}));
    Check(!patrolMap.HasReachedZoneFloor(scav,point,point.Position), "Ordinary points still require the hotspot floor");
    point.RecoveryPatrolFloor = "2nd-floor";
    Check(patrolMap.HasReachedObjectiveFloor(scav.Leader,point,point.Position), "Private recovery completes on its recorded floor");
    Check(!patrolMap.HasReachedZoneFloor(scav,point,new(-24,36,-1)), "Hotspot floor cannot complete a downstairs recovery");
    Check(!patrolMap.HasReachedZoneFloor(scav,point,new(-24,27,1)), "A recovery cannot finish across the cell boundary");
    scav.MainObjectives.Add(new MainObjective {Type=MainObjectiveType.Kills,CellCoords=cell,ZoneFloorId="3rd-floor"});
    Check(!patrolMap.HasReachedZoneFloor(scav,point,point.Position), "Explicit kill objectives retain their floor");
    Check(patrolMap.Floor(scav,cell)=="3rd-floor" && !patrolMap.AllowsFloor("3rd-floor",point), "Ordinary dispatch filters stay strict");
}
#endif
var smallZone=new WaypointSystem("factory4_day");
smallZone.Add(new WaypointSystem.Zone(new Vector2(4.45f,4.45f),1,1,1,pmc,new Vector3(49.5f,0,49.5f)));
Check(smallZone.Floor(squad,new(4,4))=="2nd-floor","Small zone near cell corner keeps its floor");
Check(smallZone.Floor(squad,new(6,6))==null,"Small zone does not constrain distant cells");
system.Add(below);system.Add(upstairs);
var sliced=new List<WaypointSystem.ZoneAnchor>();
var simultaneous=new List<WaypointSystem.ZoneAnchor>();
using(var a=system.ProbeZoneAnchors(squad,sliced).GetEnumerator())
using(var b=system.ProbeZoneAnchors(squad,simultaneous).GetEnumerator())
{
    Check(a.MoveNext() && b.MoveNext(),"independent zone probes yield after one path check");
    while(a.MoveNext()) {}
    while(b.MoveNext()) {}
    Check(sliced.Count==1 && simultaneous.Count==1,"resumed squads retain distinct candidates");
}
var anchors=system.GetPositiveForceZoneAnchors(squad);
Check(anchors.Count==1&&anchors[0].Position.y==4&&anchors[0].FloorId=="2nd-floor","Kill main anchors to actual floor POI");
upstairs.Reachable=false;
Check(system.GetPositiveForceZoneAnchors(squad).Count==0,"Unreachable upper floor never falls back downstairs");
squad.ExtractRequested=true;
Check(system.Attraction(squad,new(1,1)).magnitude==0,"Extraction bypasses scoped attraction");
Check(system.Floor(squad,new(4,4))==null,"Extraction bypasses floor preference");
Check(system.HasReachedZoneFloor(squad,upstairs,below.Position),"Extraction arrival unrestricted");
squad.ExtractRequested=false;
Check(system.AllowsFloor("2nd-floor",new Waypoint{Category=WaypointCategory.Quest,Position=below.Position}),"Precise quest destinations retain priority");
var repel=new WaypointSystem("factory4_day");
repel.Add(new WaypointSystem.Zone(new Vector2(4,4),100,-2,1,pmc,new Vector3(40,0,40)));
Check(repel.Attraction(squad,new(1,1)).magnitude==0,"Upper floor repeller leaves lower floor alone");
squad.Leader.Position=new(10,4,10);
Check(repel.Attraction(squad,new(1,1)).magnitude>0,"Repeller applies on selected floor");
Check(repel.Weight(squad,upstairs)<repel.Weight(squad,below),"Repeller lowers upstairs destination weight");
Check(repel.Weight(squad,upstairs)>0,"Repeller is a preference, not a hard wall");

var serverZone=new CustomZoneModel{Position=new(){X=20,Y=40},BotTypes=["PMC","RUAF"],FloorId="2nd-floor"};
#if SPT5
static WaypointConfig.CustomZone ReadZone(string text) => OrbitJson.Deserialize<WaypointConfig.CustomZone>(text);
static string WriteZone(WaypointConfig.CustomZone zone) => OrbitJson.Serialize(zone);
#else
static WaypointConfig.CustomZone ReadZone(string text) => Newtonsoft.Json.JsonConvert.DeserializeObject<WaypointConfig.CustomZone>(text);
static string WriteZone(WaypointConfig.CustomZone zone) => Newtonsoft.Json.JsonConvert.SerializeObject(zone);
#endif
var wire=Json.Serialize(serverZone);
var clientZone=ReadZone(wire);
Check(clientZone.Position.x==20&&clientZone.Position.y==40,"XZ contract unchanged");
Check(clientZone.Allows("RUAF")&&!clientZone.Allows("Scav")&&clientZone.FloorId=="2nd-floor","Server/client scoped contract");
var roundtrip=Json.Deserialize<CustomZoneModel>(WriteZone(clientZone));
Check(roundtrip.FloorId==serverZone.FloorId&&roundtrip.BotTypes.SequenceEqual(serverZone.BotTypes),"Client/server roundtrip");
var legacy=ReadZone("{\"Position\":{\"x\":0,\"y\":0},\"Radius\":{\"Min\":100,\"Max\":150},\"Force\":{\"Min\":1,\"Max\":1},\"Decay\":1}");
Check(legacy.BotTypes==null&&legacy.FloorId==null&&legacy.KillMains,"Legacy client JSON remains all types and floors");
var store=new ZoneStoreService(new TestLogger<ZoneStoreService>());
var model=new MapZoneModel{CustomZones=[serverZone],BuiltinZones=new(){["test"]=new(){BotTypes=["Scav"],FloorId="base"}}};
var pack=Json.Serialize(new ZonePackModel{Maps=new(){["Sandbox"]=model}});
store.ImportPack(pack);
store.CopyWorking("Sandbox","Sandbox_high");
store.GetWorking("Sandbox_high").CustomZones[0].BotTypes[0]="Scav";
Check(store.GetWorking("Sandbox").CustomZones[0].BotTypes[0]=="PMC","Sibling copy isolates arrays");
var snapshot=store.SnapshotWorking();
store.GetWorking("Sandbox").CustomZones[0].FloorId="base";
store.RestoreWorking(snapshot.ToDictionary(p=>p.Key,p=>p.Value.Current));
Check(store.GetWorking("Sandbox").CustomZones[0].FloorId=="2nd-floor","History restore retains floor");
var exported=Json.Deserialize<ZonePackModel>(store.ExportPack(["Sandbox"],"scoped","tester",""));
Check(exported.Maps["Sandbox"].CustomZones[0].BotTypes.SequenceEqual(new[]{"PMC","RUAF"}),"Pack export retains types");
Check(exported.Maps["Sandbox"].BuiltinZones["test"].FloorId==null,"Unknown built-in does not retain a manually imposed floor");
Check(exported.Maps["Sandbox"].BuiltinZones["test"].BotTypes.SequenceEqual(new[]{"Scav"}),"Builtin bot types survive migration and export");

Check(NativeFloorResolver.Resolve("RezervBase",[new(-104,-14.5f,33),new(-99,-14.3f,27)])=="bunkers","Native underground points choose Bunkers");
Check(NativeFloorResolver.Resolve("factory4_day",[new(0,8,0),new(0,-3,0),new(0,0,0),new(0,4,0)])=="base|2nd-floor|3rd-floor|tunnels","Native multi-floor union follows catalogue order");
Check(NativeFloorResolver.Resolve("RezervBase",[])==null,"Missing native points stay unknown");
var sceneSystem=new WaypointSystem("factory4_day");
var nativeReport=sceneSystem.NativeMetadata(new NativeBotZone
{
    name="fixture",SpawnPoints=[new(){Position=new(0,0,0)}],
    PatrolWays=[new(){Points=[new(){Position=new(0,4,0),SubPoints=[new(){Position=new(0,8,0)}]},null]}]
});
Check(nativeReport["fixture"]=="base|2nd-floor|3rd-floor","Actual collector includes spawn, patrol and subpoint floors");
Check(TestRequests.LastUrl=="/orbit/zones/native-floors"&&TestRequests.LastJson.Contains("base|2nd-floor|3rd-floor"),"Client reports scene floors to editor endpoint");
Check(FloorSelection.Contains("base|bunkers","bunkers")&&!FloorSelection.Contains("base|bunkers","bunker"),"Floor union matches whole IDs");
Check(FloorSelection.IsKnown("RezervBase","base|bunkers")&&!FloorSelection.IsKnown("RezervBase","base|future"),"Union validation checks every member");
var multiSystem=new WaypointSystem("factory4_day");
multiSystem.Add(new WaypointSystem.Zone(new(4,4),100,1,1,new ZoneScope{FloorId="base|2nd-floor"},new(40,0,40),true));
multiSystem.Add(below);upstairs.Reachable=true;multiSystem.Add(upstairs);
Check(multiSystem.AllowsFloor("base|2nd-floor",below)&&multiSystem.AllowsFloor("base|2nd-floor",upstairs),"Native routing retains both occupied floors");
Check(!multiSystem.HasReachedZoneFloor(squad,upstairs,below.Position),"Multi-floor arrival cannot validate upstairs from below");
Check(multiSystem.HasReachedZoneFloor(squad,upstairs,upstairs.Position),"Multi-floor arrival accepts the target floor");
Check(!multiSystem.GetPositiveForceZoneAnchors(squad)[0].FloorId.Contains('|'),"Kill anchor commits to its actual native floor");

var zoneDir=Path.Combine(AppContext.BaseDirectory,"zones");
Directory.CreateDirectory(zoneDir);
var fixturePaths=new[]{Path.Combine(zoneDir,"RezervBase.json"),Path.Combine(zoneDir,"RezervBase.json.pre-native-floors.bak"),Path.Combine(zoneDir,"native-floors.json")};
var originals=fixturePaths.ToDictionary(p=>p,p=>File.Exists(p)?File.ReadAllBytes(p):null);
try
{
    foreach(var p in fixturePaths) if(File.Exists(p))File.Delete(p);
    var oldFile="""
    {"BuiltinZones":{"ZoneSubCommand":{"Radius":{"Min":45,"Max":99},"Force":{"Min":2,"Max":3},"Decay":2,"KillMains":false,"FloorId":"base","BotTypes":["PMC"]}},"CustomZones":[{"Name":"Legacy custom","Position":{"x":10,"y":20},"Radius":{"Min":40,"Max":90},"Force":{"Min":1,"Max":2},"Decay":1},{"Name":"Scoped custom","FloorId":"base","BotTypes":["Scav"]}]}
    """;
    File.WriteAllText(fixturePaths[0],oldFile);
    var migratedStore=new ZoneStoreService(new TestLogger<ZoneStoreService>());
    migratedStore.MigrateExistingZoneFiles();
    Check(Json.Deserialize<MapZoneModel>(File.ReadAllText(fixturePaths[0])).BuiltinZones["ZoneSubCommand"].FloorId=="bunkers","Startup migration runs before opening the editor");
    var migrated=migratedStore.GetWorking("RezervBase");
    var built=migrated.BuiltinZones["ZoneSubCommand"];
    Check(migrated.SchemaVersion==ZoneStoreService.CurrentZoneSchema&&built.FloorId=="bunkers","Legacy file migrates to automatic Bunkers");
    Check(built.Radius.Min==45&&built.Radius.Max==99&&built.Force.Min==2&&built.Force.Max==3&&built.Decay==2&&!built.KillMains&&built.BotTypes.SequenceEqual(new[]{"PMC"}),"Migration preserves all built-in tuning except floor");
    Check(migrated.CustomZones[0].FloorId==null&&migrated.CustomZones[0].Name=="Legacy custom"&&migrated.CustomZones[0].Position.X==10,"Legacy custom stays all floors at its position");
    Check(migrated.CustomZones[1].FloorId=="base"&&migrated.CustomZones[1].BotTypes[0]=="Scav","Scoped custom stays untouched");
    Check(File.ReadAllText(fixturePaths[1])==oldFile,"Original zone file backed up byte for byte");
    var firstSave=File.ReadAllText(fixturePaths[0]);
    migratedStore.GetZones("RezervBase");
    Check(firstSave==File.ReadAllText(fixturePaths[0])&&oldFile==File.ReadAllText(fixturePaths[1]),"Migration is idempotent and preserves first backup");
    Check(migratedStore.GetPendingMaps().Count==0,"Automatic migration does not create unsaved user edits");
    built.Force.Max=8;
    migratedStore.RecordNativeFloors("RezervBase",new(){["ZoneSubCommand"]="base|bunkers"});
    Check(built.FloorId=="base|bunkers"&&built.Force.Max==8,"Live scene update preserves pending sliders");
    Check(migratedStore.GetPendingMaps().SequenceEqual(new[]{"RezervBase"}),"User edits remain pending after scene update");
    migratedStore.DiscardAllPending();
    Check(migratedStore.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].Force.Max==3,"Discard retains saved force after scene update");
    Check(migratedStore.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].FloorId=="base|bunkers","Discard cannot restore obsolete native floor");
    var reopened=new ZoneStoreService(new TestLogger<ZoneStoreService>());
    Check(reopened.NativeFloorsFor("RezervBase","ZoneSubCommand")=="base|bunkers"&&reopened.HasLiveNativeFloors("RezervBase","ZoneSubCommand"),"Scene metadata persists across server restart");
    var import=new ZonePackModel{Maps=new(){["RezervBase"]=new(){BuiltinZones=new(){["ZoneSubCommand"]=new(){FloorId="future",BotTypes=["Scav"]}}}}};
    reopened.ImportPack(Json.Serialize(import));
    Check(reopened.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].FloorId=="base|bunkers","Old pack cannot override automatic native floors");
    reopened.RestoreWorking(new Dictionary<string,string>{{"RezervBase",oldFile}});
    Check(reopened.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].FloorId=="base|bunkers","Undo snapshots cannot override automatic native floors");
    var rejected=false;
    var beforeIgnoredReport=File.ReadAllBytes(fixturePaths[2]);
    try{reopened.RecordNativeFloors("../bad",new());}catch(InvalidDataException){rejected=true;}
    Check(!rejected && beforeIgnoredReport.SequenceEqual(File.ReadAllBytes(fixturePaths[2])),"Unsupported optional native report is ignored without changing saved metadata");
    rejected=false;
    try{reopened.RecordNativeFloors("RezervBase",new(){["ZoneSubCommand"]="future"});}catch(InvalidDataException){rejected=true;}
    Check(rejected,"Native report rejects unknown floors");
    // An unwritable backup must leave the original file intact and keep personal settings in memory.
    File.WriteAllText(fixturePaths[0],oldFile);
    File.Delete(fixturePaths[1]);
    Directory.CreateDirectory(fixturePaths[1]);
    try
    {
        var blockedSave=reopened.GetZones("RezervBase");
        Check(blockedSave.BuiltinZones["ZoneSubCommand"].Force.Max==3&&blockedSave.CustomZones.Count==2,"Failed migration save never falls back to default tuning");
        Check(File.ReadAllText(fixturePaths[0])==oldFile,"Failed backup leaves the original config untouched");
    }
    finally { Directory.Delete(fixturePaths[1]); }
}
finally
{
    foreach(var (path,bytes) in originals)
        if(bytes==null){if(File.Exists(path))File.Delete(path);}else File.WriteAllBytes(path,bytes);
}
CatalogUpgradeTests.Run(Check);
{
    var customs = new WaypointSystem("bigmap", new(150,150));
    var target = new Waypoint { Category=WaypointCategory.Synthetic, Position=new(180.02f,5.86f,183.03f) };
    var group = new Squad(); group.Leader.Squad=group;
    group.MainObjectives.Add(new MainObjective { Type=MainObjectiveType.Kills,
        CellCoords=customs.WorldToCell(target.Position), ZoneFloorId="2nd-floor" });
    var feet = new Vector3(180.02f,5.83f,183.03f);
    Check(!customs.HasReachedObjectiveFloor(group.Leader,target,feet),"ordinary arrival still respects Kills floor");
    group.Rush = new();
    Check(customs.HasReachedObjectiveFloor(group.Leader,target,feet),"raid217 Marked arrival uses actual third floor");
    Check(!customs.HasReachedObjectiveFloor(group.Leader,target,new(180.02f,2.85f,183.03f)),"Rush cannot arrive through ceiling");
    group.Rush.Active=false;
    Check(!customs.HasReachedObjectiveFloor(group.Leader,target,feet),"paused Rush no longer owns ordinary floor");
    group.Rush=null; group.Operation=new();
    Check(customs.HasReachedObjectiveFloor(group.Leader,target,feet),"multi-step owned target uses its actual floor");
    Check(!customs.HasReachedObjectiveFloor(group.Leader,target,new(180.02f,2.85f,183.03f)),"multi-step cannot interact from floor below");
}
// Raid391: two squads arrived on the corpse but inherited an unrelated zone floor.
{
    var map=new WaypointSystem("bigmap",new(150,150));
    var corpseGroup=new Squad();corpseGroup.Leader.Squad=corpseGroup;
    var corpse=new Waypoint {Category=WaypointCategory.Corpse,Position=new(172.02f,1.16f,-136.02f)};
    corpseGroup.MainObjectives.Add(new MainObjective {Type=MainObjectiveType.Kills,CellCoords=map.WorldToCell(corpse.Position),ZoneFloorId="2nd-floor"});
    Check(map.HasReachedObjectiveFloor(corpseGroup.Leader,corpse,new(172.02f,1.15f,-136.02f)),"raid391 corpse uses its actual floor");
    corpse.Position=new(180.02f,5.86f,183.03f);
    Check(map.HasReachedObjectiveFloor(corpseGroup.Leader,corpse,new(180.02f,5.83f,183.03f)),"upstairs corpse accepts its own floor");
    Check(!map.HasReachedObjectiveFloor(corpseGroup.Leader,corpse,new(180.02f,2.85f,183.03f)),"corpse still rejects arrival from below");
    corpse.Category=WaypointCategory.ContainerLoot;corpse.IsAirdrop=true;
    Check(map.HasReachedObjectiveFloor(corpseGroup.Leader,corpse,corpse.Position),"airdrop owns its floor even after approach ownership ends");
    Check(!map.HasReachedObjectiveFloor(corpseGroup.Leader,corpse,new(180.02f,2.85f,183.03f)),"airdrop retains physical floor check");
}
// Raid227: enjoyingtarkov's base-floor ambush overlaps an upstairs TerraGroup loot zone.
foreach (var map in new[] { "Sandbox", "Sandbox_high" })
{
    var groundZero = new WaypointSystem(map, new(-80, 0));
    groundZero.Add(new WaypointSystem.Zone(new(5.3f,5.1f),55,.9f,1,
        new ZoneScope {FloorId="2nd-floor",BotTypes=["PMC"]}));
    var group = new Squad(); group.Leader.Squad=group;
    var cover = new Waypoint {Category=WaypointCategory.Synthetic,Position=new(-15.6832f,24.2266f,28.2936f)};
    var cell = groundZero.WorldToCell(cover.Position);
    Check(groundZero.Floor(group,cell)=="2nd-floor",map+" overlapping office prefers upstairs for ordinary loot");
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" reproduced ordinary floor conflict");
    var main = new MainObjective { Type=MainObjectiveType.Kills,KillAmbush=true,CellCoords=cell,ZoneFloorId=null };
    group.MainObjectives=[main];
    Check(groundZero.Floor(group,cell)==null,map+" all-floor Kill never borrows office floor");
    main.ZoneFloorId="2nd-floor";
    Check(groundZero.Floor(group,cell)=="2nd-floor",map+" explicit Kill restriction retained");
    main.ZoneFloorId=null;
    main.CellCoords=new(0,0); // A cover can lie in another cell inside the same main zone.
    group.Camp=new();
    Check(groundZero.HasReachedObjectiveFloor(group.Leader,cover,new(-15.6832f,24.19f,28.2936f)),map+" actual raid feet accepted");
    Check(groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" exact cover arrival accepted");
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,new(-15.6832f,29.71f,28.2936f)),map+" camp cannot arrive from floor above");
    var upper = new Waypoint {Category=WaypointCategory.Synthetic,Position=new(-15.6832f,29.71f,28.2936f)};
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,upper,cover.Position),map+" upstairs camp cannot arrive from below");
    Check(groundZero.HasReachedObjectiveFloor(group.Leader,upper,upper.Position),map+" upstairs camp accepts its own floor");
    group.Camp.Active=false;
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" released camp does not override ordinary loot");
    group.Camp.Approach = new();
    Check(groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" staged airdrop uses its own floor");
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,upper.Position),map+" airdrop cannot arrive from floor above");
    group.Camp.Approach.Active=false;
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" released airdrop no longer overrides floor");
    group.CorpseEscort.Target=cover;
    Check(groundZero.HasReachedObjectiveFloor(group.Leader,cover,cover.Position),map+" corpse escort owns its target floor");
    Check(!groundZero.HasReachedObjectiveFloor(group.Leader,cover,upper.Position),map+" corpse escort cannot arrive from floor above");
    group.CorpseEscort.Target=null;
    main.CellCoords=cell;main.Completed=true;
    Check(groundZero.Floor(group,cell)=="2nd-floor",map+" completed Kill restores ordinary office preference");
}
Raid150Tests.Run(Check);
Console.WriteLine($"PASS: {checks} zone scope checks (engine doubles, no Unity raid)");
