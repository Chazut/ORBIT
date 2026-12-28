using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Quests;
using Orbit.Sain;
using Orbit.Server;
using Orbit.Systems;
#if SPT5
using SPTushonka.Common.Http;
#else
using SPT.Common.Http;
#endif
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
    Id = Id(id), Name = Id(id) + " name", Description = "", Location = "any", Side = "Pmc",
    Type = default, TraderId = Id(1), Image = "", CanShowNotificationsInGame = true, Restartable = false,
#if SPT5
    Localization = new() { ["en"] = new() { [Id(id) + " name"] = name } },
    ChangeQuestMessageText = "", CompletePlayerMessage = "", DeclinePlayerMessage = "",
    FailMessageText = "", StartedMessageText = "", SuccessMessageText = "", Note = "",
    ArenaLocations = [], GameModes = [], RankingModes = [], Status = default, ProgressSource = default,
    InstantComplete = false, IsKey = false, SecretQuest = false,
    Conditions = new() { AvailableForStart = start, AvailableForFinish = finish, Fail = [] }
#else
    QuestName = name,
    Conditions = new() { AvailableForStart = start, AvailableForFinish = finish }
#endif
};
var threshold = Condition(10, "Level") with { CompareMethod = ">=", Value = 35 };
var prerequisite = Condition(11, "Quest") with { Target = new(null, Id(1)), Status = [QuestStatusEnum.Success] };
var plant = Condition(12, "PlaceBeacon") with { ZoneId = "custom_zone", Target = new(null, "beacon") };
var visit = Condition(13, "CounterCreator") with { Counter = new() { Id = Id(100), Conditions = [
    new() { ConditionType = "VisitPlace", Target = new(null, "office") },
    new() { ConditionType = "Location", Target = new(["bigmap"], null) }
] } };
var rows = QuestDestinations.Build([
    Task(1, "Prerequisite", [threshold], []),
    Task(2, "Modded", [prerequisite], [plant, visit]),
    Task(3, "Low level", [threshold with { Value = 5 }], [plant with { ZoneId = "warehouse" }]),
    Task(4, "Turn in", [], [Condition(18,"HandoverItem") with { Target = new(null, "ordinary") }]),
    Task(5, "Special pickup", [], [Condition(19, "FindItem") with { Target = new(["ordinary", Id(90)], null) }])
], [Id(90)], new Dictionary<string,string> { [Id(2) + " name"] = "Localized mod quest" }, q => q.Id == Id(3), []);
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
var state = new QuestStatusData { Id = Id(2), Status = EFT.Quests.EQuestStatus.Started };
player.Profile.QuestsData.Add(state);
var system = new WaypointSystem();
system.Load();
var t1 = new ModTrigger("custom_zone");
var t2 = new TriggerWithId("office","office");
var t3 = new TriggerWithId("warehouse","warehouse");
var inactive = new TriggerWithId("inactive", "inactive") { activeInHierarchy = false };
system.TrackQuestTrigger(t2);
system.TrackQuestTrigger(inactive);
#if !SPT5
// The Mono build sees SetId even when an injected component overrides Awake.
system.TrackQuestTrigger(t1);
#endif
system.TrackQuestTrigger(t3);
system.TrackQuestTrigger(t2);
system.WorldStartedQuestTriggers();
// A later OnGameStarted postfix adds a subclass that never called the native Awake.
UnityEngine.Object.Scene = [t3, t2, inactive, t1];
Check(UnityEngine.Object.TriggerScans == 0, "discovery waits until all start callbacks have run");
system.Tick();
Check(system.Points.Count == 2, "post-start work budget");
system.Tick();
Check(system.Points.Count == 3, "mod-created point is discovered after start");
Check(system.Points.Count(p => ReferenceEquals(p.Target, t1)) == 1, "injected component with a custom Awake is indexed once");
UnityEngine.Object.Scene = [new ModTrigger("after snapshot")];
system.WorldStartedQuestTriggers(); system.Tick();
Check(system.Points.Count == 3, "no duplicates on repeated start");
#if SPT5
Check(UnityEngine.Object.TriggerScans == 1, "single post-start scan");
#else
Check(UnityEngine.Object.TriggerScans == 0, "the native SetId hook needs no additional scan");
#endif
UnityEngine.Object.Scene = [];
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
var settings = ServerConfig.MainObjectives;
var wireOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
var old = JsonSerializer.Deserialize<QuestSelectionSettings>("{}", wireOptions);
Check(old is { IncludeModdedQuests: true, BoostActivePlayerQuests: true, ActivePlayerQuestMultiplier: 4f },
    "an older preset inherits the new defaults");
var wire = JsonSerializer.Serialize(new QuestSelectionSettings
    { IncludeModdedQuests=false, BoostActivePlayerQuests=false, ActivePlayerQuestMultiplier=6.5f }, wireOptions);
#if SPT5
var roundTrip = OrbitJson.Deserialize<QuestSelectionSettings>(wire, OrbitJson.With(JsonNamingPolicy.SnakeCaseLower));
#else
var roundTrip = Newtonsoft.Json.JsonConvert.DeserializeObject<QuestSelectionSettings>(wire, new Newtonsoft.Json.JsonSerializerSettings
{
    ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver
        { NamingStrategy = new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy() }
});
#endif
Check(roundTrip is { IncludeModdedQuests: false, BoostActivePlayerQuests: false, ActivePlayerQuestMultiplier: 6.5f },
    "saved server values survive the client wire format");
var weighted = Pool();
Check(settings.IncludeModdedQuests && settings.BoostActivePlayerQuests
    && weighted.Weight(35,35,true) == 4 * weighted.Weight(35,35,false), "default inclusion and exact active multiplier");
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
teammate.Profile.QuestsData.Add(new QuestStatusData { Id = Id(2), Status = EFT.Quests.EQuestStatus.Started });
world.AllAlivePlayersList.Add(teammate);
Pool().Pick(35, p => ReferenceEquals(p.Target,t1), Draw, out var shared);
Check(shared.Active, "a second human still needs the reachable step");
teammate.IsAI = true;
Pool().Pick(35, p => ReferenceEquals(p.Target,t1), Draw, out var ai);
Check(!ai.Active, "AI profiles cannot activate the player multiplier");
reachable.Clear();
Check(Pool().Pick(35, _ => true, Draw, out _) == null, "disconnected spawn");
var many = new QuestMainPool(4);
for (int i=0;i<25;i++) many.Add(new(i,"point"+i,null,new()), modPlant, false);
many.Add(new(80,"single",null,new()), new QuestDestination { QuestId=Id(99), Title="single", Level=35 }, false);
Check(Math.Abs(Frequency(many,35)-10000) < 400, "25 colliders still get one quest ticket");
var neutral = new QuestMainPool(4);
neutral.Add(points[0],null,false);
Check(neutral.Pick(1,_=>true,Draw,out var unmatched)==points[0] && !unmatched.Active, "unmatched scene fallback");
world.LootList.Add(new LootItem(new EFT.Interactive.Item(Id(90),true)));
system.WorldStartedQuestTriggers(); system.Tick();
var itemPoint = system.Points.Single(p => p.Target is LootItem);
var lootDraw = system.BuildQuestDraw(squad,[itemPoint],null);
lootDraw.Pick(1,_=>true,Draw,out var itemGoal);
Check(itemGoal.Title == "Special pickup", "post-start quest item matched by actual template ID");
// Chemical and Cargo X both use Secure Folder 0013. An active task on the
// other map must not supply either the displayed quest or its weight.
const string folder = "5939e5a786f77461f11c0098";
const string customsId = "56f40101d2720b2a4d8b45d6", shoreId = "5704e554d2720bac5b8b456e";
var pickup = Condition(41, "FindItem") with { Target = new(null, folder) };
var chemical = Task(42, "Chemical", [], [pickup]) with { Location = customsId };
var cargo = Task(43, "Cargo X", [], [pickup with { Id = Id(44) }]) with { Location = shoreId };
var folderRows = QuestDestinations.Build([chemical, cargo], [folder], new Dictionary<string, string>(), _ => true,
    [(customsId, "bigmap"), (shoreId, "Shoreline")]);
void CheckFolder(List<QuestDestination> destinations, string map, string expected, string otherQuestId)
{
    RequestHandler.Json = JsonSerializer.Serialize(destinations);
    var instance = new WaypointSystem(map);
    instance.Load();
    var activeElsewhere = new QuestStatusData { Id = otherQuestId, Status = EFT.Quests.EQuestStatus.Started };
    player.Profile.QuestsData.Add(activeElsewhere);
    var point = new Waypoint(201, "folder", new LootItem(new EFT.Interactive.Item(folder, true)), new(2));
    var plan = instance.BuildQuestDraw(squad, [point], null);
    foreach (float roll in new[] { 0f, .9999f })
    {
        var target = plan.Pick(1, _ => true, () => roll, out var selected);
        Check(target == point && selected.Title == expected && !selected.Active,
            $"Folder 0013 on {map}: expected {expected}, got {selected.Title}, active={selected.Active}");
    }
    player.Profile.QuestsData.Remove(activeElsewhere);
}
CheckFolder(folderRows, "bigmap", "Chemical", Id(43));
CheckFolder(folderRows, "shoreline", "Cargo X", Id(42));
var alternative = Id(45);
var secondAlternative = Id(49);
var mixed = QuestDestinations.Build([
    Task(42, "Chemical", [], [pickup with { Target = new([folder, alternative, secondAlternative], null) }, plant]) with { Location = customsId },
    cargo with { Location = "SHORELINE" },
    Task(46, "Any map", [], [pickup]),
    Task(47, "Custom map", [], [pickup]) with { Location = "unmapped" },
    Task(48, "Explicit step", [], [pickup with { Counter = visit.Counter }]) with { Location = shoreId }
], [folder, alternative, secondAlternative], new Dictionary<string, string>(), _ => true, [(customsId, "bigmap"), (shoreId, "Shoreline")]);
Check(mixed.Single(r => r.QuestId == Id(42) && r.Targets.Contains(QuestDestination.ItemKey(folder))).Maps.SequenceEqual(["bigmap"])
    && mixed.Single(r => r.QuestId == Id(43)).Maps.SequenceEqual(["Shoreline"]), "resolve both map IDs and map names");
var alternatives = mixed.Single(r => r.Targets.Contains(QuestDestination.ItemKey(alternative)));
Check(alternatives.Targets.Length == 2 && alternatives.Targets.Contains(QuestDestination.ItemKey(secondAlternative)),
    "unrelated item alternatives stay grouped");
Check(alternatives.Maps.Length == 0
    && mixed.Single(r => r.Targets.Contains("custom_zone")).Maps.Length == 0, "unrelated pickups and triggers stay unrestricted");
Check(mixed.Single(r => r.QuestId == Id(46)).Maps.Length == 0 && mixed.Single(r => r.QuestId == Id(47)).Maps.Length == 0,
    "any and unknown locations keep their original eligibility");
Check(mixed.Single(r => r.QuestId == Id(48) && r.Targets.Contains(QuestDestination.ItemKey(folder))).Maps.SequenceEqual(["bigmap"]),
    "explicit step location takes precedence");

var shoreline = new WaypointSystem();
world.LootList.Clear();
var expectedItems = File.ReadAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "Shoreline-start.txt"))
    .Select(id => new LootItem(new EFT.Interactive.Item(id,true))).ToArray();
foreach (var entry in expectedItems) world.LootList.Add(entry);
shoreline.WorldStartedQuestTriggers();
for (int frame = 0; frame < 60; frame++)
{
    int before = shoreline.Points.Count;
    shoreline.Tick();
    Check(shoreline.Points.Count - before <= 2, "two registrations at most per frame");
}
Check(shoreline.Points.Select(p => p.Target).OfType<LootItem>().SequenceEqual(expectedItems)
    && expectedItems.Length == 38, "all 38 Shoreline quest items preserved in original order");

settings.ActivePlayerQuestMultiplier = 6.5f;
var custom = system.BuildQuestDraw(squad, points, null);
Check(custom.Weight(20,35,true) == 6.5f * custom.Weight(20,35,false), "custom multiplier reaches the actual draw");
settings.BoostActivePlayerQuests = false;
var noBonus = system.BuildQuestDraw(squad,points,null);
noBonus.Pick(35, p => ReferenceEquals(p.Target,t2), Draw, out var unboosted);
Check(!unboosted.Active && noBonus.Weight(35,35,true) == noBonus.Weight(35,35,false)
    && settings.ActivePlayerQuestMultiplier == 6.5f, "disabling keeps the saved multiplier and gives no bonus");
bool seesCompleted = false, seesOpen = false;
for (int i=0;i<60;i++)
{
    var pick = noBonus.Pick(35, p => ReferenceEquals(p.Target,t1) || ReferenceEquals(p.Target,t2), Draw, out _);
    seesCompleted |= ReferenceEquals(pick.Target,t1);
    seesOpen |= ReferenceEquals(pick.Target,t2);
}
Check(seesCompleted && seesOpen, "bonus off also cancels step preference inside a quest");
settings.BoostActivePlayerQuests = true;
settings.ActivePlayerQuestMultiplier = 1;
system.BuildQuestDraw(squad,points,null).Pick(35,p => ReferenceEquals(p.Target,t2),Draw,out var atOne);
Check(!atOne.Active, "multiplier of one is neutral");
settings.ActivePlayerQuestMultiplier = 4;
settings.IncludeModdedQuests = false;
player.Profile.QuestsData.Add(new() { Id = Id(3), Status = EFT.Quests.EQuestStatus.Started });
var unknown = new Waypoint(400, "unregistered", null, new(1));
var vanilla = system.BuildQuestDraw(squad,[..points,unknown],null);
Check(vanilla.Pick(5, p => !ReferenceEquals(p.Target,t3), Draw,out _) == null, "exclude mod triggers, items and unidentified scene markers");
Check(vanilla.Pick(5,_=>true,Draw,out var stock) != null && stock.Title == "Low level" && stock.Active,
    "vanilla-only selection can still favor active vanilla quests");
var sharedZone = new QuestDestination { QuestId=Id(88), Targets=["custom_zone"], Title="Stock shared zone", IsVanilla=true };
RequestHandler.Json = JsonSerializer.Serialize(rows.Append(sharedZone));
var second = new WaypointSystem();
second.Load();
second.BuildQuestDraw(squad,[points[0]],null).Pick(35,_=>true,Draw,out var stockShared);
Check(stockShared.Title == sharedZone.Title, "shared zones keep only their eligible quest entry");
settings.IncludeModdedQuests = true;
Check(second.BuildQuestDraw(squad,[unknown],null).Pick(35,_=>true,Draw,out _) == unknown, "allow scene-only mod locations again");

// A selected quest retains its single ticket while we try its other points.
// In particular, a blocked active step cannot boost the quest's remaining neutral step.
var paths = new QuestMainPool(4, p => p.x >= 0);
var blocked = new Waypoint(500, "blocked", null, new(-1));
var accessible = new Waypoint(501, "accessible", null, new(1));
var otherQuest = new QuestDestination { QuestId=Id(600), Title="Alternative", Level=35 };
paths.Add(blocked, modPlant, true);
paths.Add(accessible, modPlant, false);
paths.Add(new(502, "shared", null, new(-1)), otherQuest, false);
var steps = paths.PickSteps(35, _ => true, () => .9f).GetEnumerator();
Check(steps.MoveNext() && steps.Current.Point == null && paths.Probes == 1, "failed probe suspends before the next path");
Check(steps.MoveNext() && steps.Current.Point == accessible && !steps.Current.Active && !steps.MoveNext()
    && paths.Probes == 2 && paths.Reachable == 1, "blocked active step can fall back to a reachable neutral objective");
paths.Pick(35, _ => true, Draw, out _);
Check(paths.Probes == 2, "both successful and failed routes are cached by position across rolls");

int neutralWins = 0, activeWins = 0;
var draws = new System.Random(20261220);
for (int i = 0; i < 12000; i++)
{
    // Use a fresh cache on each first draw. Both groups have one reachable point.
    foreach (bool activePoint in new[] { false, true })
    {
        var pool = new QuestMainPool(4, p => p.x >= 0);
        pool.Add(blocked,modPlant,true);
        pool.Add(accessible,modPlant,activePoint);
        pool.Add(new(503, "alternative", null, new(2)),otherQuest,false);
        var chosen = pool.Pick(35,_ => true,draws.NextSingle,out var result);
        if (chosen == blocked || chosen == null || result.Active != (activePoint && chosen == accessible))
            throw new Exception("Invalid quest selection or boost");
        if (chosen == accessible)
        {
            if (activePoint) activeWins++;
            else neutralWins++;
        }
    }
}
Check(Math.Abs(neutralWins - 6000) < 225, "a blocked active target leaves equal neutral weights");
Check(Math.Abs(activeWins - 9600) < 225, "a reachable active alternative retains the full 4x weight");
Console.WriteLine($"First-draw checks, neutral {neutralWins}/12000, active {activeWins}/12000.");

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
    var data = System.IO.Directory.GetParent(System.IO.Path.GetDirectoryName(args[0])!)!.Parent!.FullName;
    var catalogue = new VanillaQuestCatalogue(data, message => throw new Exception(message));
    var actual = QuestDestinations.Build(templates, [], new Dictionary<string,string>(), catalogue.Contains, []);
    Check(actual.Any(r => !r.IsVanilla && r.Targets.Contains("lotus_interchange_powerstation_office")), "installed Lotus visit classified as modded");
    Check(actual.Any(r => !r.IsVanilla && r.Targets.Contains("ARTT_LIGHTHOUSE_MEDBED")), "installed Artem medbed classified as modded");
    Check(actual.Any(r => r.IsVanilla && r.Targets.Contains("locked_office")), "installed vanilla visit classified by ID");
    var repeatable = JsonSerializer.Deserialize<RepeatableQuest>("{}", options)!;
    repeatable.Id = Id(900);
    repeatable.TemplateId = "616041eb031af660100c9967";
    Check(catalogue.Contains(repeatable), "generated SPT exploration quest recognized by its base template");
    repeatable.TemplateId = Id(901);
    Check(!catalogue.Contains(repeatable), "custom repeatable template excluded in vanilla-only mode");
    Console.WriteLine($"{templates.Count} installed templates, {actual.Count} spatial finish conditions (excluding item lookups)");
}
Console.WriteLine($"{checks} quest selection checks passed.");
