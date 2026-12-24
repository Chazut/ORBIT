using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Presets;
using Orbit.Server.Config;
using Orbit.Server.Zones;
using Orbit.Settings;

static class Raid267Checks
{
    internal static void Run(Func<string,(ConfigService Configs,ZoneStoreService Zones,EditHistoryService History,PresetService Presets)> open,Action<bool,string> check,Action<Action,string> reject)
    {
        var author=open("raid267-author");author.Presets.Duplicate("Authored");
        author.Configs.Config.Rush.Maps["Shoreline"]=new(){new(){Id="snip-test",Name="Upper roof",Kind="Sniper",X=123,Y=15,Z=66,WatchYaw=215,WatchArc=45}};
        author.Configs.Config.Rush.Maps["Interchange"]=new();
        author.Configs.Config.Rush.Aggressive.Chance=.71f;author.Presets.Save();
        var id=author.Presets.ActiveId;author.Presets.Duplicate("Current");
        var active=author.Presets.ActiveId;author.Configs.Config.Loot.DetectDistance=133;
        var pending=author.Configs.ToJson();
        author.Presets.Rename(id,"Renamed source");
        check(author.Presets.ActiveId==active&&author.Configs.ToJson()==pending,"rename inactive preserves selection and pending edits");
        check(author.Presets.Choices.Single(x=>x.Id==id).Name=="Renamed source","inactive row has new name");
        reject(()=>author.Presets.Rename(id,"Current"),"duplicate rename");
        reject(()=>author.Presets.Rename("default","New default"),"protected rename");
        reject(()=>author.Presets.Rename(id,"  "),"blank rename");
        check(open("raid267-author").Presets.Choices.Single(x=>x.Id==id).Name=="Renamed source","rename persists");
        foreach(var parts in Enum.GetValues<PresetParts>())
        {
            var export=author.Presets.Export("Map points",parts);
            using var zip=new ZipArchive(new MemoryStream(export.Bytes));
            foreach(var entry in zip.Entries)
            {
                using var reader=new StreamReader(entry.Open());var json=reader.ReadToEnd();
                var doc=JsonNode.Parse(json)!;
                if(entry.Name=="config.json") check(doc["rush"]!["maps"]==null&&doc["rush"]!["aggressive"]!["chance"]!.GetValue<float>()==.71f,"config exports behavior without map points");
                else
                {
                    var pack=JsonSerializer.Deserialize<ZonePackModel>(json)!;pack.ValidateRushPoints();
                    check(pack.RushPoints!["Shoreline"].Single().WatchYaw==215&&pack.RushPoints["Interchange"].Count==0,"zones export custom sniper fields and explicit empty maps");
                }
            }
            var receiver=open("raid267-import-"+parts);
            receiver.Configs.Config.Rush.Aggressive.Chance=.19f;receiver.Presets.Save();
            var before=JsonSerializer.Serialize(receiver.Configs.Config.Rush.Maps);
            foreach(var entry in zip.Entries)
            {using var reader=new StreamReader(entry.Open());var dir=Path.Combine(receiver.Presets.AddonDirectory,"Map points");Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,entry.Name),reader.ReadToEnd());}
            receiver.Presets.RefreshAddons(true);receiver.Presets.Switch(receiver.Presets.Choices.Single(p=>p.Source=="Map points/").Id);
            check(parts==PresetParts.ConfigOnly?JsonSerializer.Serialize(receiver.Configs.Config.Rush.Maps)==before:receiver.Configs.Config.Rush.Points("Shoreline").Single().Id=="snip-test","installed addon respects exported point scope");
            check(receiver.Configs.Config.Rush.Aggressive.Chance==(parts==PresetParts.ZonesOnly?.19f:.71f),"installed addon respects behavior scope");
        }
        foreach(var parts in new[]{PresetParts.ConfigOnly,PresetParts.ZonesOnly})
        foreach(var legacy in new[]{false,true})
        {
            var r=open("raid267-select-"+parts+legacy);r.Presets.Duplicate("Source");
            r.Configs.Config.Rush.Maps["Shoreline"]=author.Configs.Config.Rush.Maps["Shoreline"];
            r.Configs.Config.Rush.Aggressive.Chance=.71f;r.Presets.Save();var source=r.Presets.ActiveId;
            if(legacy){File.WriteAllText(Path.Combine(r.Presets.AddonDirectory,"old-config.json"),r.Configs.ToJson());r.Presets.RefreshAddons(true);source=r.Presets.Choices.Single(p=>p.Source=="old-config.json").Id;}
            r.Presets.Duplicate("Target");r.Configs.Config.Rush.Maps["Shoreline"]=new();r.Configs.Config.Rush.Aggressive.Chance=.19f;
            r.Presets.Switch(source,parts);
            check(r.Configs.Config.Rush.Points("Shoreline").Count==(parts==PresetParts.ZonesOnly?1:0),"partial old/personal selection puts points in Zones: "+legacy+parts);
            check(r.Configs.Config.Rush.Aggressive.Chance==(parts==PresetParts.ZonesOnly?.19f:.71f),"partial old/personal selection isolates behavior: "+legacy+parts);
        }
    }
}
