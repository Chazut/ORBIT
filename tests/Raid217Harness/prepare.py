from pathlib import Path
import subprocess
import sys

out = Path(__file__).resolve().parent
root = out.parents[1]
baseline = '--baseline' in sys.argv
def source(name):
    if baseline:
        return subprocess.check_output(['git', 'show', 'c28184f^:' + name], cwd=root).decode('utf-8-sig')
    return (root / name).read_text(encoding='utf-8-sig')
def method(text, signature):
    start = text.index(signature)
    end = text.index('{', start) + 1
    depth = 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}')
        end += 1
    return text[start:end]

s = source('Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs')
start = s.index('            case MainObjectiveType.LootValue:', s.index('    private void CheckMainCompletion('))
end = s.index('            case MainObjectiveType.Quest:', start)
clean = method(s, '    private bool IsLootCellCleaned(')
clean_argument = 'new MainObjective { CellCoords=cell }' if 'MainObjective main)' in clean.split('{',1)[0] else 'cell'
repick = ''
if not baseline:
    start_repick = s.index('            if (squadObjective.RepickRequested)')
    end_repick = s.index('            if (waypointSystem.DispatchPending(squad))', start_repick)
    repick = s[start_repick:end_repick]
code = '''using EFT;using EFT.Interactive;using Orbit.Entities;using Orbit.Navigation;using Orbit.Systems;using Orbit.Tasks;using UnityEngine;
namespace Orbit.Tasks.Strategies {
internal sealed class LootProbe(WaypointSystem waypointSystem) {
public void Tick(Squad squad, MainObjective main) { var now=Time.time;switch(main.Type) {
''' + s[start:end] + '''} }
public bool Clean(Squad squad,Vector2Int cell)=>IsLootCellCleaned(squad,''' + clean_argument + ''');
''' + clean + '''
public bool? LastCompleted;
private void AssignNewObjective(Squad squad,bool completedCurrent){LastCompleted=completedCurrent;}
public void Repick(Squad squad){for(var i=0;i<1;i++){var squadObjective=squad.Objective;
''' + repick + '\n}}\n} }\n'
# Exercise the real cache invalidation and cancellation, with an observable queue double.
d = source('Orbit/Systems/WaypointDispatch.cs')
w = source('Orbit/Systems/WaypointSystem.cs')
refresh = method(d, '    internal void RefreshLootEntry(') if 'internal void RefreshLootEntry(' in d else 'internal void RefreshLootEntry(Squad s,Vector2Int c) {}'
code += 'namespace Orbit.Systems { public partial class WaypointSystem {\n' + refresh + '\n' + method(d, '    private void CancelDispatch(') + '\n' + method(w, '    public void ClearSquadUnreachabilityForCell(') + '\n} }\n'
m = source('Orbit/Systems/MovementSystem.cs')
if not baseline:
    code += 'namespace Orbit.Systems { internal partial class DoorProbe {\n' + method(m, '    internal bool OpenObjectiveDoor(') + '\n' + method(m, '    private bool OpenDoor(') + '\n} }\n'
else:
    code += 'namespace Orbit.Systems { internal partial class DoorProbe { internal bool OpenObjectiveDoor(Agent a,EFT.Interactive.Door d)=>false; } }\n'
(out/'Production.Generated.cs').write_text(code,encoding='utf8')
print('Prepared real LootValue entry/completion, cache refresh and door methods:', 'pre-c28184f baseline' if baseline else 'working tree')
