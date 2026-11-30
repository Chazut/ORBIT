using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Quests;
using Orbit.Sain;
using Orbit.Server;
using Orbit.Systems;
using SPT.Common.Http;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils.Json;
using UnityEngine;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    checks++;
}
string Id(int number) => number.ToString("x24");
QuestCondition Condition(int id, string type) => new() { Id = Id(id), ConditionType = type, DynamicLocale = false };
Quest Task(int id, string name, List<QuestCondition> start, List<QuestCondition> finish) => new() {
    Id = Id(id), QuestName = name, Name = Id(id) + " name", Description = "", Location = "any", Side = "Pmc",
    Type = default, TraderId = Id(1), Image = "", CanShowNotificationsInGame = true, Restartable = false,
    Conditions = new() { AvailableForStart = start, AvailableForFinish = finish }
};
var threshold = Condition(10, "Level") with { CompareMethod = ">=", Value = 35 };
var prerequisite = Condition(11, "Quest") with { Target = new(null, Id(1)), Status = [QuestStatusEnum.Success] };
var plant = Condition(12, "PlaceBeacon") with { ZoneId = "custom_zone", Target = new(null, "beacon") };
var visit = Condition(13, "CounterCreator") with { Counter = new() { Conditions = [
    new() { ConditionType = "VisitPlace", Target = new(null, "office") },
    new() { ConditionType = "Location", Target = new(["bigmap"], null) }
] } };
var rows = QuestDestinations.Build([
    Task(1, "Prerequisite", [threshold], []),
    Task(2, "Modded", [prerequisite], [plant, visit]),
    Task(3, "Low level", [threshold with { Value = 5 }], [plant with { ZoneId = "warehouse" }]),
    Task(4, "Turn in", [], [Condition(18,"HandoverItem") with { Target = new(null, "ordinary") }]),
    Task(5, "Special pickup", [], [Condition(19, "FindItem") with { Target = new(["ordinary", Id(90)], null) }])
], [Id(90)], new Dictionary<string,string> { [Id(2) + " name"] = "Localized mod quest" });
Check(rows.Count == 4 && rows.Where(r => r.QuestId == Id(2)).All(r => r.Level == 35), "prerequisite level and no generic loot objectives");
Check(rows.Single(r => r.ConditionId == Id(19)).Targets.SequenceEqual([QuestDestination.ItemKey(Id(90))]), "only physical quest-item templates");
var modPlant = rows.Single(r => r.QuestId == Id(2) && r.ConditionId == Id(12));
Check(modPlant.Targets.SequenceEqual(["custom_zone"]) && modPlant.Title == "Localized mod quest", "real zone and localized title");
var rng = new System.Random(42);
float Draw() => rng.NextSingle();
RequestHandler.Json = JsonSerializer.Serialize(rows.Append(new QuestDestination {
    QuestId = Id(7), Title = "Different map", Level = 5, Targets = ["warehouse"], Maps = ["woods"]
}));
var world = Singleton<GameWorld>.Instance = new();
var player = new Player();
world.AllAlivePlayersList.Add(player);
var state = new QuestDataClass { Id = Id(2), Status = EFT.Quests.EQuestStatus.Started };
player.Profile.QuestsData.Add(state);
var system = new WaypointSystem();
system.Load();
var t1 = new TriggerWithId("custom_zone","Unity object with a different name");
var t2 = new TriggerWithId("office","office");
var t3 = new TriggerWithId("warehouse","warehouse");
UnityEngine.Object.Scene = [t1,t2,t3];
system.WorldStartedQuestTriggers();
system.Tick();
Check(system.Points.Count == 2, "post-start work budget");
system.Tick();
Check(system.Points.Count == 3, "mod-created point is discovered after start");
system.WorldStartedQuestTriggers(); system.Tick();
Check(system.Points.Count == 3, "no duplicate on second scan");
var squad = new Squad();
var points = system.Points;
var reachable = points.Select(p => p.Id).ToHashSet();
QuestMainPool Pool() => system.BuildQuestDraw(squad, points, reachable);
int Frequency(QuestMainPool pool, int level)
{
    int wins = 0;
    for (int i = 0; i < 20000; i++)
    {
        pool.Pick(level, _ => true, Draw, out var selected);
        if (selected.Title == "Different map") throw new Exception("Map restriction lost");
        if (selected.Title == modPlant.Title) wins++;
    }
    return wins;
}
Check(QuestMainPool.Weight(35,35,true) == 4 * QuestMainPool.Weight(35,35,false), "exact active multiplier");
var active = Frequency(Pool(),35);
state.Status = EFT.Quests.EQuestStatus.Success;
var same = Frequency(Pool(),35);
var low = Frequency(Pool(),5);
Check(active > same + 2800 && same > low + 7500 && low > 0, "level bias, active boost, alternatives still possible");
state.Status = EFT.Quests.EQuestStatus.Started;
state.CompletedConditions.Add(Id(12));
var open = Pool();
bool onlyUnfinished = true;
for (int i = 0; i < 60; i++)
{
    var chosen = open.Pick(35, _ => true, Draw, out var q);
    onlyUnfinished &= !q.Active || ReferenceEquals(chosen.Target, t2);
}
Check(onlyUnfinished, "completed step cannot inherit bonus");
var rejected = open.Pick(35, _ => false, Draw, out _);
Check(rejected == null, "exhausted pool preserves fallback");
reachable.Remove(points[1].Id);
Pool().Pick(35, p => ReferenceEquals(p.Target, t1), Draw, out var finished);
Check(!finished.Active && finished.Title == modPlant.Title, "unreachable remaining step cannot boost finished one");
var teammate = new Player();
teammate.Profile.QuestsData.Add(new QuestDataClass { Id = Id(2), Status = EFT.Quests.EQuestStatus.Started });
world.AllAlivePlayersList.Add(teammate);
Pool().Pick(35, p => ReferenceEquals(p.Target,t1), Draw, out var shared);
Check(shared.Active, "a second human still needs the reachable step");
teammate.IsAI = true;
Pool().Pick(35, p => ReferenceEquals(p.Target,t1), Draw, out var ai);
Check(!ai.Active, "AI profiles cannot activate the player multiplier");
reachable.Clear();
Check(Pool().Pick(35, _ => true, Draw, out _) == null, "disconnected spawn");
var many = new QuestMainPool();
for (int i=0;i<25;i++) many.Add(new(i,"point"+i,null,new()), modPlant, false);
many.Add(new(80,"single",null,new()), new QuestDestination { QuestId=Id(99), Title="single", Level=35 }, false);
Check(Math.Abs(Frequency(many,35)-10000) < 400, "25 colliders still get one quest ticket");
var neutral = new QuestMainPool();
neutral.Add(points[0],null,false);
Check(neutral.Pick(1,_=>true,Draw,out var unmatched)==points[0] && !unmatched.Active, "unmatched scene fallback");
world.LootList.Add(new LootItem(new EFT.Interactive.Item(Id(90),true)));
system.WorldStartedQuestTriggers(); system.Tick();
var itemPoint = system.Points.Single(p => p.Target is LootItem);
var lootDraw = system.BuildQuestDraw(squad,[itemPoint],null);
lootDraw.Pick(1,_=>true,Draw,out var itemGoal);
Check(itemGoal.Title == "Special pickup", "post-start quest item matched by actual template ID");

// Optional integration check against actual installed SPT/mod files without starting the server.
if (args.Length > 0)
{
    var resolver = new DefaultJsonTypeInfoResolver();
    resolver.Modifiers.Add(type => { foreach (var prop in type.Properties) prop.IsRequired = false; });
    var options = new JsonSerializerOptions { TypeInfoResolver = resolver, ReadCommentHandling=JsonCommentHandling.Skip,
        AllowTrailingCommas=true };
    foreach (var converter in new SptJsonConverterRegistrator().GetJsonConverters()) options.Converters.Add(converter);
    var templates = new List<Quest>();
    foreach (var path in args)
        templates.AddRange(JsonSerializer.Deserialize<Dictionary<string, Quest>>(File.ReadAllText(path), options)!.Values);
    var actual = QuestDestinations.Build(templates, [], new Dictionary<string,string>());
    Check(actual.Any(r => r.Targets.Contains("lotus_interchange_powerstation_office")), "installed Lotus visit");
    Check(actual.Any(r => r.Targets.Contains("ARTT_LIGHTHOUSE_MEDBED")), "installed Artem medbed");
    Check(actual.Any(r => r.Targets.Contains("locked_office")), "installed vanilla visit");
    Console.WriteLine($"{templates.Count} installed templates, {actual.Count} spatial finish conditions (excluding item lookups)");
}
Console.WriteLine($"{checks} quest selection checks passed.");
