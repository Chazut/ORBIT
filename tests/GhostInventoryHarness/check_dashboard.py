import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
lines = [
    'GHOST HANDS WAIT: id reason=inventory-operation waited=144.00s hands=FirearmController changing=False weaponReady=False bodyBusy=False inventoryBlocked=True',
    'GHOST HANDS READY: id settled before sleep',
    'GHOST HANDS RECOVERY: id cleared stale selector after stable idle weapon confirmation',
    'Agent native danger hold: btr=True layer=False quietWindow=3s; ORBIT movement remains released',
    'Agent member access cooldown: Waypoint(14) reason=unreachable retry=15s minimumRetry=3s approachReset=5m origin=(1,2,3)',
    'Agent member access cooldown: Waypoint(15) reason=door-access retry=15s approachReset=5m',
    'LOOT RETRY: Onely location=corpse attempt=1/3 reason=inventory-pending',
    'LOOT RESULT: Onely location=corpse itemsTaken=False failed=True retryable=True retries=3 cancelled=False success=False',
    'LOOT RESULT: Onely location=corpse itemsTaken=True failed=False retryable=False retries=1 cancelled=False success=True',
]
rows = {v['name']:v for v in parser.process_raid([('Info', i, s) for i, s in enumerate(lines)])['validations.json']}
for name in ['Ghost inventory: sleep delayed for hands', 'Ghost inventory: hands settled before sleep', 'Loot inventory: bounded retry', 'Loot inventory: failed inspection', 'Loot inventory: recovered after retry']:
    assert rows[name]['count'] == 1, name
assert rows['Loot inventory: failed inspection']['status'] == 'amber'
assert rows['Ghost inventory: stale selector recovered']['count'] == 1
assert rows['Native danger: ORBIT movement released']['count'] == 1
assert rows['Loot: member access retry delayed']['count'] == 2
print('PASS 9 inventory/danger/access dashboard checks, including legacy format')
