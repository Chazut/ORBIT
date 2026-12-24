using System.Text.Json;
using Orbit.Server.Zones;
using Orbit.Zones;
using Orbit.Systems;
using SPTushonka.Common.Http;
using SPTarkov.Common.Models.Logging;
var checks=0;void Check(bool ok,string text){checks++;if(!ok)throw new Exception(text);}
void Reject(Action run,string text){try{run();}catch(InvalidDataException){checks++;return;}throw new Exception(text);}
var root=Path.Combine(AppContext.BaseDirectory, "native-floors", Guid.NewGuid().ToString("N"));
var fixture = Environment.GetEnvironmentVariable("ORBIT_ICEBREAKER_BASE") ??
    OrbitTestPaths.Spt("SPT_Runtime/user/mods/ManimalIcebreaker/db/base.json");
// The map is optional on SPT 5. Only its original database Id is used by this test.
using var data=JsonDocument.Parse(File.Exists(fixture) ? File.ReadAllText(fixture) : """{"Id":"icebreaker"}""");
var map=data.RootElement.GetProperty("Id").GetString()!;
var store=new ZoneStoreService(new TestLogger<ZoneStoreService>()){ModDirectory=root};
var changes=0;store.ZonesReplaced+=()=>changes++;
foreach(var unsupported in new[]{map,"unlisted_custom_map","../Woods"})
{
 store.RecordNativeFloors(unsupported,new(){["BotZoneMash_t1"]=null});
 store.RecordNativeFloors(unsupported,new(){["BotZoneMash_t1"]="custom_floor"},999);
 Check(!Directory.Exists(root)&&changes==0,"unknown map report acknowledged without file or editor mutation");
}
Reject(()=>store.RecordNativeFloors("",new()),"missing map remains invalid");
Reject(()=>store.RecordNativeFloors(null!,new()),"null map remains invalid");
Reject(()=>store.RecordNativeFloors(map,null!),"null payload remains invalid");
Reject(()=>store.RecordNativeFloors(map,Enumerable.Range(0,1001).ToDictionary(i=>i.ToString(),i=>(string?)null)),"oversized unknown report remains invalid");
foreach(var id in new[]{"Woods",map})foreach(var zone in new[]{"",new string('x',201)})
 Reject(()=>store.RecordNativeFloors(id,new(){[zone]=null}),"malformed zone name remains invalid");
// Known-map sync and unsaved editor changes continue to work.
store.GetWorking("RezervBase");store.RecordNativeFloors("RezervBase",new(){["ZoneSubStorage"]="base|bunkers"});
Check(store.NativeFloorsFor("RezervBase","ZoneSubStorage")=="base|bunkers"&&changes==1,"supported native floors persisted");
store.GetWorking("RezervBase").CustomZones.Add(new(){Name="Pending user edit"});
store.RecordNativeFloors("RezervBase",new(){["ZoneSubStorage"]="bunkers"});
Check(store.GetWorking("RezervBase").CustomZones.Any(z=>z.Name=="Pending user edit"),"metadata sync preserves unsaved custom zones");
var cache=File.ReadAllText(Path.Combine(root,"zones/native-floors.json"));
var snapshot=JsonSerializer.Serialize(store.SnapshotWorking());
var count=changes;
store.RecordNativeFloors(map,new(){["BotZoneMash_t1"]=null});
Check(changes==count&&File.ReadAllText(Path.Combine(root,"zones/native-floors.json"))==cache&&JsonSerializer.Serialize(store.SnapshotWorking())==snapshot,"old client's Icebreaker report cannot overwrite valid caches or pending edits");
store.RecordNativeFloors("RezervBase",new(){["ZoneSubStorage"]="base"},0);
Check(store.NativeFloorsFor("RezervBase","ZoneSubStorage")=="bunkers"&&changes==count,"obsolete known catalog revision still ignored");
Reject(()=>store.RecordNativeFloors("RezervBase",new(){["ZoneSubStorage"]="wrongfloor"}),"unknown floor in supported map still rejected");
var saved=FloorCatalog.Maps["Woods"];
try { FloorCatalog.Maps.Remove("Woods");store.RecordNativeFloors("Woods",new(){["BotZoneTest"]=null});Check(changes==count,"editor map without floor catalog also safely ignored"); }
finally {FloorCatalog.Maps["Woods"]=saved;}
var client=new WaypointSystem();
foreach(var unsupported in new[]{map,"unlisted_custom_map"})
{
 var result=client.Collect(unsupported,new(){name="A",ForbidPointRead=true},null!,new(){name="B",ForbidPointRead=true});
 Check(result.Count==2&&result["A"]==null&&result["B"]==null,"unknown map retains every native zone with unrestricted floor, including advection dictionary lookups");
 Check(RequestHandler.Requests.Count==0,"no optional native floor request on unsupported map");
}
Check(Orbit.Log.Lines.Count(x=>x.Contains("editor sync skipped"))==2&&!Orbit.Log.Lines.Any(x=>x.Contains("floors=unknown")),"one informational skip per collection instead of per-zone warnings");
RequestHandler.Send=json=>{using var d=JsonDocument.Parse(json);store.RecordNativeFloors(d.RootElement.GetProperty("MapId").GetString()!,JsonSerializer.Deserialize<Dictionary<string,string?>>(d.RootElement.GetProperty("Floors"))!,d.RootElement.GetProperty("CatalogRevision").GetInt32());};
var resolved=client.Collect("Woods",new Zone(){name="NativeZone",Spawns=[new(){Position=new(0,0,0)}],PatrolWays=[new(){Points=[new(){Position=new(10,1,10),Sub=[new(){Position=new(20,2,20)}]}]}]});
Check(resolved["NativeZone"]=="base"&&RequestHandler.Requests.Count==1,"known map still resolves spawn and patrol metadata and posts once");
Check(store.NativeFloorsFor("Woods","NativeZone")=="base","actual client report accepted by actual server service");
RequestHandler.Send=null;RequestHandler.Fail=true;
resolved=client.Collect("Woods",new Zone(){name="NativeZone",Spawns=[new(){Position=new(0,0,0)}]});
Check(resolved["NativeZone"]=="base"&&Orbit.Log.Lines.Any(x=>x.Contains("editor sync failed: simulated disconnect")),"known map HTTP failure retains local native floors and existing warning");
Console.WriteLine($"PASS {checks} Icebreaker client/server, known maps, payload and persistence checks");
Console.WriteLine("Test state isolated under "+root);
ContinuationAudit.Run(map);
