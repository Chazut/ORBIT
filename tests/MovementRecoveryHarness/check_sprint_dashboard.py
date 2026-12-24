import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
p = importlib.util.module_from_spec(spec)
spec.loader.exec_module(p)

def evaluate(lines):
    rows = p.process_raid([('Info', i, line) for i, line in enumerate(lines)])['validations.json']
    return {r['name']: r for r in rows}

loop = 'Movement: repeated sprint transitions'
decision = 'Movement: sprint decisions'
empty = evaluate([])
assert empty[loop]['status'] == 'grey'
assert empty[decision]['status'] == 'grey'
for reason in ['Turning', 'Approach', 'Restricted', 'Settling']:
    rows = evaluate([f'SPRINT LOOP: Agent(Id: 5) reason={reason} requested=True physical=False headingDot=0.90 distanceSqr=18.5 indoors=False look=False nativeAllowed=True objective=Waypoint(15)'])
    assert rows[loop]['status'] == 'amber' and rows[loop]['count'] == 1
rows = evaluate(['Agent(Id: 5) sprint transition: True->False reason=Approach headingDot=1.00 distanceSqr=24.5'])
assert rows[decision]['status'] == 'green' and rows[decision]['count'] == 1
assert rows[loop]['status'] == 'grey'
print('Sprint dashboard: 8 checks passed.')

ground = 'Movement: ground contact episodes'
drop = 'Movement: sprint dropped during ground episode'
stop = 'Movement: explicit sprint stops'
for name in (ground, drop, stop):
    assert empty[name]['status'] == 'grey'
for state in ('Sprint', 'Run', 'Jump', 'ClimbOver', 'VaultingLanding'):
    rows = evaluate([f'SPRINT GROUND: Agent(Id: 5) phase=begin state={state} grounded=False physical=True requested=True traversal=False objective=Waypoint(15)'])
    assert rows[ground]['count'] == 1 and rows[drop]['count'] == 0
for dropped in (True, False):
    rows = evaluate([f'SPRINT GROUND: Agent(Id: 5) phase=end reason=grounded state=Run seconds=0.050 frames=3 continuedFrames=3 nativeDrop={dropped} traversal=False physical=True episodes=1 nativeDrops=0'])
    assert rows[drop]['count'] == int(dropped)
    assert rows[drop]['status'] == ('amber' if dropped else 'grey')
for reason in ('no-route', 'travel-observation', 'recovery-route-changed', 'Approach', 'Turning', 'Restricted', 'ResetPath'):
    rows = evaluate([f'SPRINT STOP: Agent(Id: 5) reason={reason} state=Sprint grounded=True requested=True episodes=1 nativeDrops=0 objective=Waypoint(15)'])
    assert rows[stop]['count'] == 1 and rows[stop]['status'] == 'green'

# The actual orchestration must gate rescue/observation and recheck after a native jump starts.
source = (root / 'Orbit/Systems/MovementSystem.cs').read_text(encoding='utf-8-sig')
update = source[source.index('    public void Update('):source.index('    private static PerformanceJournal.WorkScope')]
assert update.index('HoldForAirborneMotion(agent)') < update.index('HoldForTravelObservation(agent)')
assert update.index('HoldForAirborneMotion(agent)') < update.index('TryIdleIslandRescue(agent)')
assert 'ObserveAwakeRecovery(agent, CanRecoverAirborneFall(agent.Player))' in update
awake = source[source.index('    private void UpdateMovement('):source.index('    private static Vector2 CalcMoveDirection(')]
assert awake.index('HoldForAirborneMotion(agent)') < awake.index('bot.SetPose(')
assert awake.index('HoldForAirborneMotion(agent)', awake.index('_stuckRemediation.Update(agent)')) < awake.index('SprintControl.Evaluate(')
print('Ground episode dashboard + production integration: 24 checks passed.')

recovery = 'Movement: sprint stutter recovery'
assert empty[recovery]['status'] == 'grey'
for decimal in ('.', ','):
    line = f'SPRINT RECOVERY: Agent(Id: 5) action=walk bursts=3 windowSeconds=6{decimal}0 lastSprintSeconds=0{decimal}350 walkSeconds=2{decimal}0 activation=2 state=Run grounded=True headingDot=1{decimal}00 distanceSqr=1000{decimal}0 objective=Waypoint(15)'
    rows = evaluate([line])
    assert rows[recovery]['count'] == 1 and rows[recovery]['status'] == 'amber'
assert evaluate(['SPRINT GROUND: Agent(Id: 5) phase=begin state=Run grounded=False physical=True'])[recovery]['count'] == 0
rows = evaluate(['SPRINT LOOP: Agent(Id: 5) reason=StutterRecovery requested=True physical=False headingDot=1.0 distanceSqr=1000'])
assert rows[loop]['count'] == 1
# The --stutter fixture writes next to its executable in Debug or Release.
sample = max(Path(__file__).parent.glob('bin/*/net*/synthetic-recovery.log'), key=lambda p: p.stat().st_mtime)
lines = sample.read_text().splitlines()
assert lines and evaluate(lines)[recovery]['count'] == len(lines)
assert 'Stutter.Reset()' in source[source.index('    private static void AssignPath('):source.index('    private static bool CanSprint(')]
assert 'SprintControl.Suspend()' in source[source.index('    private static void HoldForDoorInteraction('):source.index('    private const float DoorHoldMoveSpeed')]
travel = (root / 'Orbit/Systems/MovementSystem.Travel.cs').read_text(encoding='utf-8-sig')
assert 'StopAwakeInput(agent, "travel-observation")' in travel
print('Sprint recovery dashboard + integration: 9 checks passed.')
