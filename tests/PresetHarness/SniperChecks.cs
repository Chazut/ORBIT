using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Settings;

static class SniperChecks
{
    internal static void Run(Func<string,(ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets)> open, Action<bool,string> check, Action<Action,string> reject)
    {
        var old = JsonNode.Parse(ConfigService.DefaultJson)!;
        var rush = old["rush"]!.AsObject();
        rush.Remove("sniper_catalogue_version"); rush.Remove("sniper_min_zoom");
        foreach (var map in rush["maps"]!.AsObject())
        {
            var points = map.Value!.AsArray();
            for (int i=points.Count-1;i>=0;i--) if (points[i]!["kind"]!.GetValue<string>() == "Sniper") points.RemoveAt(i);
        }
        rush["aggressive"]!["chance"] = .91;
        var service = open("sniper"); service.Configs.ImportJson(old.ToJsonString());
        check(service.Configs.Config.Rush.Points("Interchange").Any(p=>p.Kind=="Sniper"), "Old catalogue gains sniper seeds once");
        check(service.Configs.Config.Rush.Aggressive.Chance==.91f, "Upgrade preserves current personality chance");
        service.Configs.Config.Rush.Maps["Interchange"].RemoveAll(p=>p.Kind=="Sniper");
        service.Configs.Config.Rush.SniperMinZoom=6;
        service.Configs.Config.Rush.Cautious.SniperHoldMin=240;
        service.Configs.Config.Rush.Maps["RezervBase"].First(p=>p.Kind=="Sniper").WatchYaw=135;
        service.Presets.Save();
        var reopened=open("sniper");
        check(!reopened.Configs.Config.Rush.Points("Interchange").Any(p=>p.Kind=="Sniper"), "Deleted seed stays deleted after reload");
        check(reopened.Configs.Config.Rush.SniperMinZoom==6&&reopened.Configs.Config.Rush.Cautious.SniperHoldMin==240,"Custom sniper settings survive reload");
        var pack=reopened.Zones.ExportPack(["RezervBase"],"Sniper", "", "", reopened.Configs.Config.Rush);
        var target=open("sniper-import");target.Zones.ImportPack(pack,target.Configs.Config.Rush);
        check(target.Configs.Config.Rush.Points("RezervBase").First(p=>p.Kind=="Sniper").WatchYaw==135,"Zone pack retains sniper sector");
        foreach (var (key,value) in new[]{("sniper_min_zoom",0f),("sniper_disengage_distance",1f)})
        {
            var bad=JsonNode.Parse(ConfigService.DefaultJson)!;bad["rush"]![key]=value;
            reject(()=>ConfigService.NormalizeJson(bad.ToJsonString()),"Reject invalid "+key);
        }
        var invalid=new RushSettings();invalid.Cautious.SniperHoldMax=1;
        reject(invalid.Validate,"Reject inverted sniper durations");
        var p=new RushPoint{Id="sniper",Name="Sniper",Kind="Sniper",WatchArc=400};
        reject(p.Validate,"Reject invalid watch arc");
        foreach(var mode in new[]{"Search","Camp","Loot","CampThenLoot"})
        {
            var other=open("other-"+mode);
            other.Configs.Config.Rush.Maps["bigmap"].Add(new RushPoint{Id="custom-test",Name="Other",Kind="Custom",CustomMode=mode,CampSeconds=72,LootRadius=13,LootSeconds=200});
            other.Presets.Save();
            var reloaded=open("other-"+mode);var point=reloaded.Configs.Config.Rush.Points("bigmap").Single(x=>x.Id=="custom-test");
            check(point.CustomMode==mode&&point.CampSeconds==72&&point.LootRadius==13&&point.LootSeconds==200,"Other behavior survives save/reload "+mode);
            var exported=reloaded.Zones.ExportPack(["bigmap"],"Other","","",reloaded.Configs.Config.Rush);
            var imported=open("other-import-"+mode);imported.Zones.ImportPack(exported,imported.Configs.Config.Rush);
            point=imported.Configs.Config.Rush.Points("bigmap").Single(x=>x.Id=="custom-test");
            check(point.CustomMode==mode&&point.CampSeconds==72&&point.LootRadius==13&&point.LootSeconds==200,"Other behavior survives zone pack "+mode);
        }
        check(new RushPoint().CustomMode=="Search","old points default to Search");
        foreach(var bad in new[]{new RushPoint{CustomMode="invalid"},new RushPoint{CampSeconds=-1},new RushPoint{LootRadius=0},new RushPoint{LootSeconds=float.NaN}})
            reject(bad.Validate,"invalid Other setting rejected");
    }
}
