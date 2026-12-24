using System.Diagnostics;
using System.Text.Json;
using Orbit.Server.Zones;
using Orbit.Systems;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Zones;
using UnityEngine;
using SPTarkov.Common.Models.Logging;

static class CatalogUpgradeTests
{
    public static void Run(Action<bool,string> check)
    {
        string At(string map,float x,float y,float z)=>FloorCatalog.For(map).Resolve(x,y,z);
        foreach(var (y,floor) in new[]{(-6f,"base"),(-2f,"2nd-floor"),(1f,"3rd-floor"),(3f,"4th-floor"),(6f,"5th-floor"),(-14f,"bunkers")})
            check(At("RezervBase",-120,y,50)==floor,"Reserve Pawns level "+floor);
        check(At("RezervBase",-80,-18,155)=="bunkers","D2 deep level inside its own footprint");
        check(At("RezervBase",-80,20,155)=="base","D2 footprint does not capture the surface above");
        check(At("RezervBase",0,10,180)=="bunkers","Dome tunnel remains underground at positive world height");
        check(At("RezervBase",0,20,180)=="base","Dome ground above tunnel");
        check(At("RezervBase",-8,23,180)=="2nd-floor" && At("RezervBase",-8,27,180)=="3rd-floor"
            && At("RezervBase",-8,32,180)=="4th-floor","Dome floors use their local height ranges");
        check(At("RezervBase",-255,-10,-65)=="bunkers","E1 bunker local bounds");
        check(At("RezervBase",100,-7.1f,100)=="base","Low surface outside bunker footprint stays Base");
        check(At("RezervBase",-120,5,50)=="5th-floor" && At("RezervBase",-120,4.999f,50)=="4th-floor","Reserve fifth-floor lower boundary");
        foreach(var (y,floor) in new[]{(2f,"base"),(5f,"2nd-floor"),(9f,"3rd-floor"),(12f,"4th-floor")})
            check(At("bigmap",265,y,-40)==floor,"Customs oilrig/panda level "+floor);
        check(At("bigmap",45,8,-55)=="3rd-floor","Warehouse17 upper floor in SPT footprint");
        check(At("bigmap",110,5,-50)=="2nd-floor" && At("bigmap",110,8,-50)=="3rd-floor"
            && At("bigmap",110,0,-50)=="underground","Boiler local floors and basement");
        check(At("bigmap",400,12,50)=="base","Customs upper floor cannot capture unrelated buildings");
        foreach(var id in new[]{"2nd-floor","3rd-floor","4th-floor","5th-floor"})
            check(FloorCatalog.For("RezervBase").Find(id).Svg==null && FloorCatalog.For("RezervBase").Find(id).TilePath!=null,"Reserve tile render "+id);
        check(FloorCatalog.For("bigmap").Floors.Where(f=>f.Id!="4th-floor").All(f=>f.Svg!=null)
            && FloorCatalog.For("bigmap").Find("4th-floor").TilePath.Contains("customs_0.16"),"Customs prefers classic plans, fourth floor keeps its available tile render");

        var routing=new WaypointSystem("RezervBase",new(-160,0));
        var scope=new ZoneScope{FloorId="5th-floor",BotTypes=["PMC"]};
        var squad=new Squad{Leader=new Agent{Position=new(-120,-6,60)}};
        squad.Leader.Bot.Profile.Info.Settings.Role=EFT.WildSpawnType.pmcUSEC;
        routing.Add(new WaypointSystem.Zone(new(4,5),100,2,1,scope,new(-120,-6,50),true));
        var lower=new Waypoint{Category=WaypointCategory.Synthetic,Position=new(-120,-6,50)};
        var upper=new Waypoint{Category=WaypointCategory.Synthetic,Position=new(-120,6,50)};
        routing.Add(lower);routing.Add(upper);
        check(routing.Attraction(squad,new(4,6)).magnitude>0,"New upper floor attracts a surface PMC");
        check(!routing.AllowsFloor("5th-floor",lower) && routing.AllowsFloor("5th-floor",upper),"New floor candidate selection excludes the ground below");
        check(!routing.HasReachedZoneFloor(squad,upper,lower.Position) && routing.HasReachedZoneFloor(squad,upper,upper.Position),"New floor arrival remains height-specific");
        check(routing.GetPositiveForceZoneAnchors(squad).Single().FloorId=="5th-floor","New floor Kill anchor uses actual upper POI");
        squad.Leader.Bot.Profile.Info.Settings.Role=EFT.WildSpawnType.assault;
        check(routing.Attraction(squad,new(4,6)).magnitude==0,"New floor preserves bot-type filters");

        var root=Path.Combine(AppContext.BaseDirectory,"catalog-upgrade-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"zones"));
        var cache=Path.Combine(root,"zones","native-floors.json");
        File.WriteAllText(cache,"""
        {"RezervBase":{"ZoneBarrack":"base|bunkers"},"bigmap":{"ZoneDormitory":"base"},"Shoreline":{"ZoneSanatorium1":"base|2nd-floor"}}
        """);
        var store=new ZoneStoreService(new TestLogger<ZoneStoreService>()){ModDirectory=root};
        check(!store.HasLiveNativeFloors("RezervBase","ZoneBarrack") && store.NativeFloorsFor("RezervBase","ZoneBarrack")=="base","Legacy Reserve cache is superseded by current defaults");
        check(!store.HasLiveNativeFloors("bigmap","ZoneDormitory") && store.NativeFloorsFor("bigmap","ZoneDormitory")=="base|2nd-floor","Legacy Customs cache is invalidated");
        check(store.HasLiveNativeFloors("Shoreline","ZoneSanatorium1") && store.NativeFloorsFor("Shoreline","ZoneSanatorium1")=="base|2nd-floor","Unchanged maps preserve legacy live cache");
        store.RecordNativeFloors("RezervBase",new(){["ZoneBarrack"]="base|2nd-floor|bunkers"},FloorCatalog.RevisionFor("RezervBase"));
        var reopened=new ZoneStoreService(new TestLogger<ZoneStoreService>()){ModDirectory=root};
        check(reopened.HasLiveNativeFloors("RezervBase","ZoneBarrack") && reopened.NativeFloorsFor("RezervBase","ZoneBarrack")=="base|2nd-floor|bunkers","Current revision persists and reopens");
        check(reopened.HasLiveNativeFloors("Shoreline","ZoneSanatorium1"),"New cache format retains untouched maps");
        var before=File.ReadAllText(cache);
        reopened.RecordNativeFloors("RezervBase",new(){["ZoneBarrack"]="bunkers"},0);
        reopened.RecordNativeFloors("RezervBase",new(){["ZoneBarrack"]="bunkers"},2);
        check(File.ReadAllText(cache)==before && reopened.NativeFloorsFor("RezervBase","ZoneBarrack")=="base|2nd-floor|bunkers","Older or future client catalogue cannot overwrite current metadata");
        var oldPack="""
        {"SchemaVersion":2,"BuiltinZones":{"ZoneBarrack":{"FloorId":"bunkers","Radius":{"Min":50,"Max":90},"Force":{"Min":4,"Max":6},"BotTypes":["Scav"]}},"CustomZones":[{"Name":"Old bunker","FloorId":"bunkers","Position":{"X":-120,"Y":50}},{"Name":"All floors","FloorId":null}]}
        """;
        var normalized=reopened.NormalizeAddon("RezervBase",oldPack);
        check(normalized.BuiltinZones["ZoneBarrack"].FloorId=="base|2nd-floor|bunkers" && normalized.BuiltinZones["ZoneBarrack"].Force.Max==6
            && normalized.BuiltinZones["ZoneBarrack"].BotTypes.SequenceEqual(new[]{"Scav"}),"Old addon native floors refresh while tuning stays unchanged");
        check(normalized.CustomZones[0].FloorId=="bunkers" && normalized.CustomZones[0].Name=="Old bunker"
            && normalized.CustomZones[1].FloorId==null,"Old custom floors and all-floor zones are preserved");
        var snapshots=reopened.DefaultSnapshot();snapshots["RezervBase"]=normalized;
        reopened.SelectSnapshot(snapshots,true);
        check(reopened.GetWorking("RezervBase").CustomZones[0].FloorId=="bunkers","Preset selection retains custom floor scope");
        using var report=JsonDocument.Parse(SPTushonka.Common.Http.RequestHandler.LastJson);
        check(report.RootElement.TryGetProperty("CatalogRevision",out _),"Native scene report includes its catalogue revision");

        for(var i=0;i<20000;i++) _=At("RezervBase",-120,i%12-7,50);
        var watch=Stopwatch.StartNew();var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++) _=At("RezervBase",-120,i%12-7,50);
        allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;watch.Stop();
        check(allocated==0,"Expanded floor resolver allocates nothing across 10000 lookups");
        Console.WriteLine($"Catalog resolver: 10000 lookups, {watch.Elapsed.TotalMilliseconds:F2}ms, {allocated} allocated bytes");
    }
}
