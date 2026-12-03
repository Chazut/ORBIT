using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Settings;

static class SquadLootWaitChecks
{
    public static void Run(Func<string,(ConfigService Configs,ZoneStoreService Zones,EditHistoryService History,PresetService Presets)> open,
        Action<bool,string> check,Action<Action,string> reject)
    {
        var state=open("squad-loot-wait");var legacy=JsonNode.Parse(ConfigService.DefaultJson)!;
        foreach(var name in new[]{"timmy","cautious","average","aggressive","very_aggressive"})
            legacy["personalities"]![name]!.AsObject().Remove("squad_loot_wait");
        legacy["personalities"]!["timmy"]!["sprint_propensity"]=.17f;
        state.Configs.ImportJson(legacy.ToJsonString());state.Presets.Save();
        state=open("squad-loot-wait");var p=state.Configs.Config.Personalities;
        foreach(var (name,cfg) in new[]{("Timmy",p.Timmy),("Cautious",p.Cautious),("Average",p.Average),("Aggressive",p.Aggressive),("VeryAggressive",p.VeryAggressive)})
        {
            var defaults=SquadLootWaitStyle.For(name);
            check(cfg.SquadLootWait.CoverChance==defaults.CoverChance && cfg.SquadLootWait.StayBehindChance==defaults.StayBehindChance,"legacy archetype gets correct waiting defaults");
        }
        check(p.Timmy.SprintPropensity==.17f,"legacy custom setting retained");
        p.Cautious.SquadLootWait.CoverChance=.23f;p.Cautious.SquadLootWait.StayBehindChance=.81f;
        p.VeryAggressive.SquadLootWait.CoverChance=0;state.Presets.Save();
        var json=state.Configs.ToJson();check(json.Contains("squad_loot_wait") && json.Contains("stay_behind_chance"),"client wire uses snake case");
        state=open("squad-loot-wait");p=state.Configs.Config.Personalities;
        check(p.Cautious.SquadLootWait.CoverChance==.23f && p.Cautious.SquadLootWait.StayBehindChance==.81f && p.VeryAggressive.SquadLootWait.CoverChance==0,"custom probabilities survive restart including zero");
        var imported=open("squad-loot-import");imported.Configs.ImportJson(json);
        check(imported.Configs.Config.Personalities.Cautious.SquadLootWait.StayBehindChance==.81f,"export import retains conditional chance");
        foreach(var bad in new[]{float.NaN,float.PositiveInfinity,-.1f,1.1f})
        {
            reject(()=>new SquadLootWaitStyle{CoverChance=bad}.Validate(),"invalid cover chance accepted");
            reject(()=>new SquadLootWaitStyle{StayBehindChance=bad}.Validate(),"invalid hold chance accepted");
        }
        var empty=JsonNode.Parse(json)!;empty["personalities"]!["cautious"]!["squad_loot_wait"]=null;
        reject(()=>imported.Configs.ImportJson(empty.ToJsonString()),"null waiting style accepted");
    }
}
