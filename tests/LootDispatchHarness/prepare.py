from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = Path(__file__).resolve().parent
baseline = '--baseline' in sys.argv
source = (subprocess.check_output(['git', 'show', 'HEAD:Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs'], cwd=root).decode('utf-8-sig')
          if baseline or '--blast-baseline' in sys.argv else (root/'Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs').read_text(encoding='utf-8-sig'))
if '--source' in sys.argv: source=Path(sys.argv[sys.argv.index('--source')+1]).read_text(encoding='utf-8-sig')

def method(signature):
    start = source.index(signature)
    opening = source.index('{', start)
    depth = 1
    end = opening + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]

# Exercise the real assignment loop and its caller's completion/timer logic, not a copied policy.
tick_start = source.index('            var finishedCount = UpdateAgents(')
tick_end = source.index('            AssignNewObjective(squad, completedCurrent: true);', tick_start)
tick_end += len('            AssignNewObjective(squad, completedCurrent: true);')
tick = source[tick_start:tick_end]
parts = [method(s) for s in [
    '    private int UpdateAgents(',
    '    private static bool SquadAnyMemberInCombat(',
    '    private HashSet<int> UnionWithAgentSkips(',
    '    private static bool CorpseValueSkippedByAnyMember(',
    ('    private static bool AnyMemberDesignatedForCorpse(' if baseline or '--blast-baseline' in sys.argv else '    private bool AnyMemberDesignatedForCorpse('),
    '    private MainObjective ActiveIndependentMain(',
    '    private static Vector3? GetInProgressMainAnchor(',
    '    private void AssignNewObjective(',
    '    private static bool IsLootPoi(',
    '    private static void ShufflePickCoverPoints(',
    '    private static void ResetDuration(',
    '    private static void AdjustDuration(SquadObjective objective, float duration)',
    '    private static void AdjustDuration(SquadObjective objective, float duration, float startTime)',
]]
if 'private bool ShouldUseIndependentDispatch(' in source:
    parts.append(method('    private bool ShouldUseIndependentDispatch('))
if not baseline:
    if 'private bool HasReadyUnlockedRoom(' in source:
        parts.append(method('    private bool HasReadyUnlockedRoom('))
    parts.append(method('    private static bool SuspendSoloObjective('))
    parts.append('public static bool CheckSoloSuspension(Squad s) => SuspendSoloObjective(s);')
    parts.append(method('    private bool TryAdvanceExhaustedLoot('))
    parts.append(method('    private bool TryContinueLootExtractSweep('))
    parts.append(method('    private void TickMainObjectives('))
    parts.append('public void CheckMains(Squad s) => TickMainObjectives(s); private void CheckMainCompletion(Squad s,MainObjective m,float now) { }')
header = '''using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Actions;
using Orbit.Helpers;
using UnityEngine;
using Random = UnityEngine.Random;
using Range = Orbit.Config.Range;
namespace Orbit.Tasks.Strategies;
public class GotoObjectiveStrategy(WaypointSystem waypointSystem)
{
    private readonly AmbushPort _ambush = new();
    private readonly HashSet<int> _splinterScratch = new();
    private readonly HashSet<int> _agentSkipScratch = new();
    private static Range _moveTimeout = new(500,500);
    private Range _guardDuration = new(137.4223f,137.4223f);
    private Range _guardDurationCut = new(.5f,.5f);
    private Range _adjustedGuardDuration = new(5,5);
    private Range _scavSyntheticIdleDuration = new(65,65);
    private const int UnreachableBlacklistThreshold = 5;
    private void UpdateEmergencyExtract(Agent a) { }
    public void Tick(Squad squad)
    {
        for (var pass = 0; pass < 1; pass++)
        {
            var squadObjective = squad.Objective;
'''
if not baseline:
    header += '            var escortingCorpse = squad.CorpseEscort.Maintain(squad, waypointSystem, SquadAnyMemberInCombat(squad));\n            if (TryContinueLootExtractSweep(squad)) return;\n'
    extract_start=source.index('            if (squad.ExtractRequested\n')
    extract_end=source.index('            // Opportunistic corpse interrupt:',extract_start)
    header += source[extract_start:extract_end]
(out/'StrategyMethods.cs').write_text(header + tick + '\n        }\n    }\n' + '\n'.join(parts) + '\n}\n', encoding='utf-8')
print('Prepared actual strategy methods and post-dispatch update block:', 'HEAD baseline' if baseline else 'working tree')

source = (root/'Orbit/Systems/WaypointSystem.cs').read_text(encoding='utf-8-sig')
parts = [method(s) for s in ['    internal Waypoint TryGetOwnKillCorpseForAgent(', '    internal Waypoint TryGetNextOwnKillCorpseForAgent(']]
(out/'OwnKill.Generated.cs').write_text('using Orbit.Entities;using Orbit.Navigation;using UnityEngine;namespace Orbit.Systems;public partial class WaypointSystem {\n'+ '\n'.join(parts)+'\n}', encoding='utf-8')

source=(root/'Orbit/Navigation/ExfilArrival.cs').read_text(encoding='utf-8-sig')
(out/'Abandon.Generated.cs').write_text('using Orbit.Entities;using UnityEngine;namespace Orbit.Navigation;public static partial class ExfilArrival {\n'+method('    internal static void Abandon(')+'\n}',encoding='utf-8')

source = (subprocess.check_output(['git', 'show', 'HEAD:Orbit/Tasks/Actions/GotoObjectiveAction.cs'], cwd=root).decode('utf-8-sig')
          if '--stalled-baseline' in sys.argv else (root/'Orbit/Tasks/Actions/GotoObjectiveAction.cs').read_text(encoding='utf-8-sig'))
start = source.index('                    // Stuck-en-route watchdog.')
end = source.index('                    // Stop sprinting once inside', start)
watchdog = source[start:end].replace('break;', 'return;')
helpers = '' if '--stalled-baseline' in sys.argv else method('    private static void AbandonStalledObjective(') + '\n' + method('    private static void ClearLoSBlockedTracking(')
(out/'StalledWatchdog.Generated.cs').write_text('''using System.Collections.Generic;
using Orbit;using Orbit.Entities;using Orbit.Navigation;using Orbit.Tasks;using UnityEngine;
internal class StalledWatchdogPort
{
    private const float StuckEnRouteThresholdSeconds=30f, StuckEnRouteMoveDistSqr=4f;
    private readonly Dictionary<int,(Objective objective,int locId,Vector3 lastPos,float lastMoveTime)> _stuckEnRouteTracker=new();
    internal static bool Paused,RetainBackpack;
    private static bool TryStartVoronLoot(Agent agent) => false; // Generic POI fixtures; Voron is exercised by the extraction harness.
    internal int ExfilStrikes;
    private static class MovementSystem { internal static bool IsTravelPaused(Agent a)=>Paused; }
    private static class NoBackpackExfil { internal static bool RetainAfterDrop(Agent a,Waypoint w)=>RetainBackpack; }
    private void TrackArrivalFailure(Agent a,Waypoint w){ExfilStrikes++;}
    internal void Tick(Agent agent)
    {
        var objective=agent.Objective;
        var body=objective.Location.Category==WaypointCategory.Corpse ? objective.Location.Target : null;
        var distanceSqr=(objective.Location.Position-agent.Position).sqrMagnitude;
''' + watchdog + '\n    }\n' + helpers + '\n}\n',encoding='utf-8')
