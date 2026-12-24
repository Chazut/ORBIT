import importlib.util
from pathlib import Path

root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def evaluate(bodies):
    return {v['name']: v for v in parser.process_raid([('Info', i, b) for i, b in enumerate(bodies)])['validations.json']}

label = 'Native Ghost: Black Division native patrol'
assert evaluate([])[label]['status'] == 'grey'
rows = evaluate([
    'NATIVE GHOST: Oblivion Black Division native patrol admitted; role=blackDivAssault layer=PatrolAssaultLayer decision=simplePatrol',
    'NATIVE GHOST: Wedge Black Division native patrol admitted; role=bossWedge layer=FullMapPatrolLayer decision=holdPosition',
    'NATIVE GHOST: Unknown kept awake: unsupported simplePatrol (role=848425, hunt=False)',
])
assert rows[label]['status'] == 'green' and rows[label]['count'] == 2
assert rows['Native Ghost: unsupported behaviour stays awake']['count'] == 1
assert evaluate(['NATIVE GHOST: Oblivion sleeping with original behaviour (simplePatrol, hunt=False)'])[label]['count'] == 0
print('Black Division dashboard: 4 checks passed.')
