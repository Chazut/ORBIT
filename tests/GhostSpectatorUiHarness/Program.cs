using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Orbit.Server.Config;
using Orbit.Server.Web.Pages;
using Orbit.Server.Web.Shared;
using SPTarkov.Common.Models.Logging;
using MudBlazor;

var checks=0;
void Check(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
var config=new ConfigService(DispatchProxy.Create<ISptLogger<ConfigService>, QuietLogger>());
using var page=new TestPage(config);
var settings=page.Switch();
Check((bool)settings["Value"]!,"Actual compiled page defaults to enabled");
Check((string)settings["Label"]! == "Wake bots for spectating","User-visible label");
Check(((string)settings["Tooltip"]!).Contains("last human player"),"Tooltip explains coop threshold");
var changed=(EventCallback<bool>)settings["ValueChanged"]!;
await changed.InvokeAsync(false);
Check(!config.Config.GhostMode.WakeForSpectators,"Actual binding writes to config");
Check(!(bool)page.Switch()["Value"]!,"Rerender reflects disabled setting");
foreach(var reset in new[]{"ResetLimiter","ResetPage"})
{
    config.Config.GhostMode.WakeForSpectators=false;
    typeof(GhostMode).GetMethod(reset,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(page,null);
    Check(config.Config.GhostMode.WakeForSpectators, reset+" restores spectator default");
}
Check(System.Text.Json.JsonDocument.Parse(config.ToJson()).RootElement.GetProperty("ai_limiter").GetProperty("wake_for_spectators").GetBoolean(),"UI field uses published config key");

const string permissionsTitle = "Allow Ghost Mode by bot type";
const string sleepTitle = "Sleep by default";
Dictionary<string, object?> Card(string title) =>
    page.Controls(typeof(SettingsCard)).Single(card => (string)card["Title"]! == title);
Dictionary<string, Dictionary<string, object?>> Switches(string title) =>
    page.Controls(typeof(OrbitSwitch), (RenderFragment)Card(title)["ChildContent"]!).ToDictionary(s => (string)s["Label"]!);

var permissions = Switches(permissionsTitle);
var ghost = config.Config.GhostMode;
var categories = new (string Key, string Label, string? SleepGroup)[]
{
    ("PMC", "PMCs", null), ("PlayerScav", "AI player Scavs", null),
    ("Scav", "Scavs", "Scavs and sniper Scavs"), ("SniperScav", "Sniper Scavs", "Scavs and sniper Scavs"),
    ("Goons", "Goons", "Goons"), ("Boss", "Bosses", "Bosses and followers"),
    ("Follower", "Boss followers", "Bosses and followers"), ("Cultist", "Cultists", "Cultists"),
    ("Raider", "Raiders", "Raiders and Rogues"), ("Rogue", "Rogues", "Raiders and Rogues"),
    ("Bloodhound", "Bloodhounds", "Bloodhounds"), ("UNTAR", "UNTAR", "Modded factions and other bots"),
#if SPT5
    ("RUAF", "RUAF", "RUAF"), ("BlackDivision", "Black Division", "Black Division"),
#else
    ("RUAF", "RUAF", "Modded factions and other bots"), ("BlackDivision", "Black Division", "Modded factions and other bots"),
#endif
    ("ISB", "ISB", "Modded factions and other bots"), ("Combine", "Combine Soldiers", "Modded factions and other bots"),
    ("ArmyOfTwo", "Rook and Tombstone", "Modded factions and other bots"), ("Other", "Other bots", "Modded factions and other bots"),
};
var groupCount = categories.Select(c => c.SleepGroup).Where(group => group != null).Distinct().Count();
Check(permissions.Count == categories.Length && ghost.AllowGhostByType.Count == categories.Length, "One permission per bot type");
await ((EventCallback<bool>)Switches(sleepTitle)["Raiders and Rogues"]["ValueChanged"]!).InvokeAsync(false);
Check(!ghost.DormantRaiders && ghost.AllowGhostByType.Values.All(v => v), "Default sleep policy leaves permissions alone");
foreach (var (key, label, _) in categories)
{
    var control = permissions[label];
    Check((bool)control["Value"]! && !(bool)control["Disabled"]!, label + " starts allowed and editable");
    await ((EventCallback<bool>)control["ValueChanged"]!).InvokeAsync(false);
    Check(!ghost.AllowGhostByType[key] && !(bool)Switches(permissionsTitle)[label]["Value"]!, label + " writes and displays its permission");
}
Check(Switches(sleepTitle).Values.All(s => (bool)s["Disabled"]!), "All restricted groups disable the sleep policy controls");
Check(!ghost.DormantRaiders && ghost.DormantBosses, "Disabled groups retain their saved policies");
using (var saved = System.Text.Json.JsonDocument.Parse(config.ToJson()))
{
    var types = saved.RootElement.GetProperty("ai_limiter").GetProperty("allow_ghost_by_type");
    Check(categories.All(c => !types.GetProperty(c.Key).GetBoolean()), "The wire format preserves each disabled permission");
}
foreach (var (key, label, group) in categories)
{
    var change = (EventCallback<bool>)permissions[label]["ValueChanged"]!;
    await change.InvokeAsync(true);
    Check(ghost.AllowGhostByType.Single(pair => pair.Value).Key == key, label + " can be allowed independently");
    var policies = Switches(sleepTitle);
    Check(policies.Count == groupCount && policies.All(pair => (bool)pair.Value["Disabled"]! == (pair.Key != group)),
        label + " enables only its own sleep group");
    await change.InvokeAsync(false);
}
await ((EventCallback)Card(permissionsTitle)["OnReset"]!).InvokeAsync();
Check(ghost.AllowGhostByType.Values.All(v => v) && !ghost.DormantRaiders, "Permission reset preserves sleep policy");
await ((EventCallback<bool>)permissions["Bosses"]["ValueChanged"]!).InvokeAsync(false);
await ((EventCallback)Card(sleepTitle)["OnReset"]!).InvokeAsync();
Check(!ghost.AllowGhostByType["Boss"] && ghost.DormantRaiders, "Sleep policy reset preserves permissions");
ghost.Enabled = false;
foreach (var title in new[] { permissionsTitle, sleepTitle })
    Check((bool)Card(title)["ResetDisabled"]! && Switches(title).Values.All(s => (bool)s["Disabled"]!), title + " respects the master switch");
ghost.Enabled = true;
ghost.DormantGoons = false;
typeof(GhostMode).GetMethod("ResetPage", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null);
Check(ghost.AllowGhostByType.Values.All(v => v) && ghost.DormantGoons, "Page reset restores permissions and default sleep policy");

foreach (bool fullSleep in new[] { true, false })
{
    config.Config.GhostMode.FullSleep = fullSleep;
    var limit = page.Controls(typeof(OrbitSlider<int>)).Single(control => (string)control["Label"]! == "Maximum awake bots");
    Check((int)limit["Value"]! == 0 && (int)limit["Min"]! == 0, "Maximum defaults to unlimited with either minimum policy");
    await ((EventCallback<int>)limit["ValueChanged"]!).InvokeAsync(12);
    Check(config.Config.GhostMode.MaxAwakeBots == 12, "Maximum sets a shared bot count");
    Check(System.Text.Json.JsonDocument.Parse(config.ToJson()).RootElement.GetProperty("ai_limiter").GetProperty("max_awake_bots").GetInt32() == 12,
        "Server serializes the maximum using the client key");
    var reset = fullSleep ? "ResetLimiter" : "ResetPage";
    typeof(GhostMode).GetMethod(reset, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null);
    Check(config.Config.GhostMode.MaxAwakeBots == 0, reset + " restores unlimited population");
}
foreach (var value in new[] { -1, 0, 1, 100, 101 })
{
    config.Config.GhostMode.MaxAwakeBots = value;
    var accepted = true;
    try { BehaviorValidation.Validate(config.Config); }
    catch (ArgumentException e) when (e.Message.Contains("Maximum awake bots")) { accepted = false; }
    Check(accepted == (value >= 0 && value <= 100), $"Validating maximum {value}");
}
config.Config.GhostMode.MaxAwakeBots = 0;
var ranges = page.Controls(typeof(MudNumericField<float>));
#if SPT5
var rangeProps = new[] { "PlayersRange", "PlayersSuppressedRange", "VanillaRange", "VanillaSuppressedRange" };
Check(ranges.Count == 4, "Player and game factions each expose two hearing distances");
#else
var rangeProps = new[] { "PlayersRange", "PlayersSuppressedRange", "VanillaRange", "VanillaSuppressedRange", "FactionsRange", "FactionsSuppressedRange" };
Check(ranges.Count == 6, "Compact hearing editor exposes six numeric distances");
#endif
for (var i = 0; i < ranges.Count; i++)
{
    var prop = typeof(GhostModeConfig).GetProperty("GhostHearing" + rangeProps[i])!;
    Check((float)ranges[i]["Value"]! == (float)prop.GetValue(new GhostModeConfig())!, "Range default matches config");
    await ((EventCallback<float>)ranges[i]["ValueChanged"]!).InvokeAsync(500 + i * 10);
    Check((float)prop.GetValue(config.Config.GhostMode)! == 500 + i * 10, "Actual distance binding updates the right category");
}
var minShots = page.Controls(typeof(OrbitSlider<int>)).Single(c => (string?)c["Label"] == "Minimum shots");
await ((EventCallback<int>)minShots["ValueChanged"]!).InvokeAsync(7);
Check(config.Config.GhostMode.GhostHearingMinShots == 7, "Real-shot threshold binding");
foreach (var item in new[] { ("Investigation cooldown", "CooldownSeconds"), ("Gunfire memory", "MemorySeconds"), ("Gunfire grouping radius", "ClusterRadius") })
{
    var slider = page.Controls(typeof(OrbitSlider<float>)).Single(c => (string?)c["Label"] == item.Item1);
    await ((EventCallback<float>)slider["ValueChanged"]!).InvokeAsync(25);
    Check((float)typeof(GhostModeConfig).GetProperty("GhostHearing" + item.Item2)!.GetValue(config.Config.GhostMode)! == 25, "Investigation rule binding: " + item.Item1);
}
Check(config.Config.GhostMode.GhostHearingBossesPct == 30 && config.Config.GhostMode.GhostHearingAggressivePct == 60, "Changing ranges and rules preserves probabilities");
foreach (var reset in new[] { "ResetHearing", "ResetPage" })
{
    var names = rangeProps.Concat(new[] { "MinShots", "CooldownSeconds", "MemorySeconds", "ClusterRadius" });
    foreach (var name in names)
    {
        var prop = typeof(GhostModeConfig).GetProperty("GhostHearing" + name)!;
        prop.SetValue(config.Config.GhostMode, Convert.ChangeType(21, prop.PropertyType));
    }
    typeof(GhostMode).GetMethod(reset, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null);
    foreach (var name in names)
    {
        var prop = typeof(GhostModeConfig).GetProperty("GhostHearing" + name)!;
        Check(Equals(prop.GetValue(config.Config.GhostMode), prop.GetValue(new GhostModeConfig())), reset + " resets " + name);
    }
}
config.Config.GhostMode.GhostHearing = false;
Check(page.Controls(typeof(MudNumericField<float>)).Count == 0, "Disabled hearing hides its range controls");
config.Config.GhostMode.GhostHearing = true;
#if SPT5
foreach (var (label, expected) in new[] { ("Black Division", 75), ("RUAF", 50) })
{
    var chance = page.Controls(typeof(OrbitSlider<int>)).Single(c => (string?)c["Label"] == label);
    Check((int)chance["Value"]! == expected, label + " has an independent hearing probability");
    await ((EventCallback<int>)chance["ValueChanged"]!).InvokeAsync(12);
    Check((label == "RUAF" ? ghost.GhostHearingRuafPct : ghost.GhostHearingBlackDivisionPct) == 12, label + " callback");
    typeof(GhostMode).GetMethod("ResetHearing", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null);
    Check(ghost.GhostHearingRuafPct == 50 && ghost.GhostHearingBlackDivisionPct == 75, "Native faction reset");
}
#endif
var raiderChance = page.Controls(typeof(OrbitSlider<int>)).Single(c => (string?)c["Label"] == "Vanilla raiders");
var rogueChance = page.Controls(typeof(OrbitSlider<int>)).Single(c => (string?)c["Label"] == "Vanilla rogues");
Check((int)raiderChance["Value"]! == 50 && (int)rogueChance["Value"]! == 50, "Separate hearing probability defaults");
await ((EventCallback<int>)raiderChance["ValueChanged"]!).InvokeAsync(0);
Check(config.Config.GhostMode.GhostHearingRaidersPct == 0 && config.Config.GhostMode.GhostHearingRoguesPct == 50, "Raider probability callback leaves Rogues unchanged");
await ((EventCallback<int>)rogueChance["ValueChanged"]!).InvokeAsync(80);
Check(config.Config.GhostMode.GhostHearingRaidersPct == 0 && config.Config.GhostMode.GhostHearingRoguesPct == 80, "Rogue probability callback leaves Raiders unchanged");
foreach (var reset in new[] { "ResetHearing", "ResetPage" })
{
    config.Config.GhostMode.GhostHearingRaidersPct = 0; config.Config.GhostMode.GhostHearingRoguesPct = 80;
    typeof(GhostMode).GetMethod(reset, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null);
    Check(config.Config.GhostMode.GhostHearingRaidersPct == 50 && config.Config.GhostMode.GhostHearingRoguesPct == 50, reset + " restores both hearing probabilities");
}
var dialogs = DispatchProxy.Create<IDialogService, TestDialogs>();
using var factions = new FactionTestPage(config, dialogs);
Check((bool)factions.Switch("Vanilla raiders")["Value"]! && (bool)factions.Switch("Vanilla rogues")["Value"]!, "Two independent switches default to native");
await ((EventCallback<bool>)factions.Switch("Vanilla raiders")["ValueChanged"]!).InvokeAsync(false);
Check(!config.Config.Factions.VanillaRaiders && config.Config.Factions.VanillaRogues, "Raider callback leaves Rogues unchanged");
await ((EventCallback<bool>)factions.Switch("Vanilla rogues")["ValueChanged"]!).InvokeAsync(false);
Check(!config.Config.Factions.VanillaRaiders && !config.Config.Factions.VanillaRogues, "Rogue callback leaves Raiders unchanged");
((TestDialogs)(object)dialogs).Accept = true;
await ((EventCallback<bool>)factions.Switch("Vanilla raiders")["ValueChanged"]!).InvokeAsync(true);
Check(config.Config.Factions.VanillaRaiders && !config.Config.Factions.VanillaRogues, "Requested native Raiders with ORBIT Rogues works through actual UI callbacks");
((TestDialogs)(object)dialogs).Accept = null;
await ((EventCallback<bool>)factions.Switch("Vanilla rogues")["ValueChanged"]!).InvokeAsync(true);
Check(config.Config.Factions.VanillaRaiders && !config.Config.Factions.VanillaRogues, "Cancel retains Rogue setting and independent Raider setting");
((TestDialogs)(object)dialogs).Accept = true;
await ((EventCallback<bool>)factions.Switch("Vanilla rogues")["ValueChanged"]!).InvokeAsync(true);
Check(config.Config.Factions.VanillaRaiders && config.Config.Factions.VanillaRogues, "Accepted Rogue dialog updates only its setting");
foreach (var reset in new[] { "ResetVanilla", "ResetPage" })
{
    config.Config.Factions.VanillaRaiders = config.Config.Factions.VanillaRogues = false;
    typeof(Factions).GetMethod(reset, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(factions, null);
    Check(config.Config.Factions.VanillaRaiders && config.Config.Factions.VanillaRogues, reset + " restores both defaults");
}
Console.WriteLine($"PASS: {checks} compiled Ghost/Factions page checks (render tree, real callbacks and reset handlers, dialog double, no browser or SPT host).");

public sealed class TestPage : GhostMode, IHandleEvent
{
    public TestPage(ConfigService config) { Configs=config; }
    Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item,object? arg) => item.InvokeAsync(arg);
    public Dictionary<string,object?> Switch()
    {
        using var builder=new RenderTreeBuilder(); BuildRenderTree(builder);
        return Find(builder) ?? throw new Exception("Missing spectator switch");
    }
    public List<Dictionary<string, object?>> Controls(Type type, RenderFragment? content = null)
    {
        using var builder = new RenderTreeBuilder();
        if (content == null) BuildRenderTree(builder);
        else content(builder);
        var matches = new List<Dictionary<string, object?>>();
        void Walk(RenderTreeBuilder tree)
        {
            var frames = tree.GetFrames();
            for (var i = 0; i < frames.Count; i++)
            {
                var f = frames.Array[i];
                if (f.FrameType == RenderTreeFrameType.Component && f.ComponentType == type)
                {
                    var attrs = new Dictionary<string, object?>();
                    for (var j = i + 1; j < frames.Count && frames.Array[j].FrameType == RenderTreeFrameType.Attribute; j++)
                        attrs[frames.Array[j].AttributeName] = frames.Array[j].AttributeValue;
                    matches.Add(attrs);
                }
                if (f.FrameType == RenderTreeFrameType.Attribute && f.AttributeValue is RenderFragment fragment)
                {
                    using var nested = new RenderTreeBuilder(); fragment(nested); Walk(nested);
                }
            }
        }
        Walk(builder); return matches;
    }
    internal static Dictionary<string,object?>? Find(RenderTreeBuilder builder, string targetLabel = "Wake bots for spectating")
    {
        var frames=builder.GetFrames();
        for(var i=0;i<frames.Count;i++)
        {
            var f=frames.Array[i];
            if(f.FrameType==RenderTreeFrameType.Component && f.ComponentType==typeof(OrbitSwitch))
            {
                var attrs=new Dictionary<string,object?>();
                for(var j=i+1;j<frames.Count && frames.Array[j].FrameType==RenderTreeFrameType.Attribute;j++)
                    attrs[frames.Array[j].AttributeName]=frames.Array[j].AttributeValue;
                if(attrs.TryGetValue("Label",out var label) && (string?)label==targetLabel) return attrs;
            }
            if(f.FrameType==RenderTreeFrameType.Attribute && f.AttributeValue is RenderFragment fragment)
            {
                using var nested=new RenderTreeBuilder(); fragment(nested);
                var match=Find(nested,targetLabel); if(match!=null) return match;
            }
        }
        return null;
    }
}
public sealed class FactionTestPage : Factions, IHandleEvent
{
    public FactionTestPage(ConfigService config, IDialogService dialogs)
    {
        Configs = config;
        typeof(Factions).GetProperty("DialogService", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(this, dialogs);
    }
    Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item, object? arg) => item.InvokeAsync(arg);
    public Dictionary<string, object?> Switch(string label)
    {
        using var builder = new RenderTreeBuilder(); BuildRenderTree(builder);
        return TestPage.Find(builder, label) ?? throw new Exception("Missing switch: " + label);
    }
}
public class TestDialogs : DispatchProxy
{
    public bool? Accept;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
        => method?.Name == "ShowMessageBoxAsync" ? Task.FromResult(Accept) : throw new NotSupportedException(method?.Name);
}
public class QuietLogger : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args)
        => method?.ReturnType==typeof(void) ? null : method?.ReturnType.IsValueType==true ? Activator.CreateInstance(method.ReturnType) : null;
}
