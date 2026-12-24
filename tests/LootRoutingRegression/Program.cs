using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
    Console.WriteLine($"PASS {message}");
}

var squad = new Squad();
var main = new MainObjective { Type = MainObjectiveType.LootValue, FullLootSweep = true, CellCoords = new(0,0) };
squad.MainObjectives.Add(main);
var world = new WaypointSystem();
var strategy = new Strategy(world);
var leader = squad.Leader;
var near = new Waypoint(1, WaypointCategory.LooseLoot, new(1,0,0));
var far = new Waypoint(2, WaypointCategory.ContainerLoot, new(74,8,60));
var corpse = new Waypoint(3, WaypointCategory.Corpse, new(2,0,1));
var adjacent = new Waypoint(4, WaypointCategory.ContainerLoot, new(75,0,0));
var locked = new Waypoint(5, WaypointCategory.ContainerLoot, new(20,0,0))
    { LockedDoorsOnPath = [new Door { DoorState = EDoorState.Locked }] };
foreach (var point in new[] { far, corpse, adjacent, near, locked }) world.Add(point);
var escortMap = new WaypointSystem();
escortMap.Add(corpse);
escortMap.Add(new Waypoint(60, WaypointCategory.LooseLoot, new(2, 4, 1)));
escortMap.Add(locked);
leader.Squad=squad;
Check(escortMap.FindNearbySweepTarget(corpse.Position,leader,24,true)==null,
    "escort excludes corpses, other floors and locked routes");
escortMap.Add(near);
Check(escortMap.FindNearbySweepTarget(corpse.Position,leader,12,true)==near,
    "escort can use nearby unclaimed same-floor loot");
squad.Objective.Location=near;
Check(escortMap.FindNearbySweepTarget(corpse.Position,leader,12,true)==null,"escort preserves mission anchor");
squad.Objective.Location=null;
{
    var grid = new WaypointSystem(cellSize: 20f);
    var origin = new Vector3(5,0,0);
    var member = new Agent { Position = new(40,0,0), Squad = squad };
    Waypoint Pick() => grid.FindNearbySweepTarget(origin, member, 50f, escort: true);
    grid.Add(new Waypoint(61, WaypointCategory.LooseLoot, new(55.1f,0,0)));
    Check(Pick() == null, "escort rejects loot outside the corpse radius even when close to the companion");
    var edge = new Waypoint(62, WaypointCategory.ContainerLoot, new(55,0,0));
    grid.Add(edge);
    Check(Pick() == edge, "escort includes loot exactly 50 m away across multiple cells");
    grid.Add(new Waypoint(63, WaypointCategory.LooseLoot, new(6,0,0)));
    var closest = new Waypoint(64, WaypointCategory.LooseLoot, new(42,0,0));
    grid.Add(closest);
    Check(Pick() == closest, "escort favors the closest pickup to the companion across all eligible cells");
    grid._claims.Add(closest.Id,55);
    Check(Pick() == edge, "escort skips a claimed item and chooses the next closest available pickup");
}
Check(world.ReservedForFullLootSweep(squad, near) && !world.ReservedForFullLootSweep(squad, adjacent),
    "coverage misses cannot blacklist a future full-search cell");
strategy.Tick(squad,main,10);
Check(world.CoverageRolls == 0 && WaypointSystem.EngagedLootSweep(squad) == main, "full search starts once without a coverage roll");
Check(world.FindSweepPoint(squad,main.CellCoords,leader) == near, "loose loot at the bot's feet is eligible");
squad.CompletedPoiIds.Add(near.Id);
Check(world.FindSweepPoint(squad,main.CellCoords,leader) == far, "far corner and different floor stay eligible");
Check(world.FindSweepPoint(squad,main.CellCoords,leader,[far.Id]) == null, "another member's destination is reserved");
world._claims.Add(far.Id,55);
strategy.Tick(squad,main,900);
Check(!main.Completed && !main.LootTimeoutReached(60) && world.FindSweepPoint(squad,main.CellCoords)==null,
    "a temporary claim survives the ordinary timeout without leaving the cell");
squad.CombatCallerMemberIdx = 0;
strategy.Tick(squad,main,932);
Check(main.LootValueInterrupted && !main.Completed, "combat suspends the search");
squad.CombatCallerMemberIdx = -1;
world._claims.Clear();
strategy.Tick(squad,main,940);
Check(!main.LootValueInterrupted && world.FindSweepPoint(squad,main.CellCoords)==far, "available target resumes after combat");
leader.ValueSkippedPoiIds.Add(far.Id);
Check(world.SweepPointOutstanding(squad,far), "one member's value threshold does not retire the squad's target");
squad.Members[1].AccessRejectedPoiIds.Add(far.Id);
Check(!world.SweepPointOutstanding(squad,far), "no repeated sweep when the only interested member cannot reach the item");
squad.Members[1].AccessRejectedPoiIds.Clear();
Check(world.SweepPointOutstanding(squad,far), "opening access makes the item eligible again");
squad.Members[1].ValueSkippedPoiIds.Add(far.Id);
world.Pending = true;
strategy.Tick(squad,main,941);
Check(!main.Completed, "queued path validation delays completion");
world.Pending = false;
strategy.Tick(squad,main,942);
Check(main.Completed && LootContainerAction.Rechecks == 1,
    "completes after all eligible points and rechecks loot extraction; corpse and locked room do not hold it open");
Check(!world.ReservedForFullLootSweep(squad,near), "completed zone releases its reservation");

var regular = new MainObjective { Type = MainObjectiveType.LootValue, CellCoords = new(0,0) };
var ordinary = new Squad();
strategy.Tick(ordinary,regular,1000);
strategy.Tick(ordinary,regular,1061);
Check(regular.Completed && world.CoverageRolls==1 && LootContainerAction.Rechecks==1,
    "ordinary loot keeps its coverage roll and original engaged-time limit");

var bodies = new WaypointSystem();
var killer = squad.Leader;
foreach (var (id,x) in new[] { (20,60), (21,5), (22,30) })
{
    bodies.Add(new(id,WaypointCategory.Corpse,new(x,0,0)));
    bodies.SquadKills.Add(id);
    killer.OwnKillCorpseIds.Add(id);
}
Check(bodies.TryGetNextOwnKillCorpseForAgent(squad,killer).Id==21, "nearby second kill selected before distant first kill");
bodies._claims.Add(21,99);
Check(bodies.TryGetNextOwnKillCorpseForAgent(squad,killer).Id==22, "next nearest unclaimed body remains available");
bodies.Unreachable.Add(22);
Check(bodies.TryGetNextOwnKillCorpseForAgent(squad,killer).Id==20, "farther reachable body beats inaccessible closer body");
bodies._claims.Clear();
killer.Position = new(61,0,0);
Check(bodies.TryGetNextOwnKillCorpseForAgent(squad,killer).Id==20, "next selection uses the bot's current position");
RewindCottage.Run(Check);
CustomsCorpseSight.Run(Check);
Strategy.TestExtractionRally(Check);
Console.WriteLine($"{passed} loot routing checks passed.");
