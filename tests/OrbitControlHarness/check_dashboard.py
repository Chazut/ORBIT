import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def checks(line):
    return {v['name']: v for v in parser.process_raid([('Debug', 471937, line)])['validations.json']}

recover = 'Control: medical need does not block recovery'
treat = 'Control: active treatment protected'
bad = 'Control: takeover during treatment'
for active in (True, False):
    for using in (True, False):
        for hands in (True, False):
            for need in (True, False):
                line = f'Agent(Id: 1, tyvas) IsActive={active}: sainCombatActive=False, timeSinceSainEnd=20.4s, IsUnderFire=False, medicalUsing={using}, medicalHands={hands}, surgeryNeeded=False, firstAidNeeded={need}'
                result = checks(line)
                assert result[recover]['count'] == int(active and not using and not hands and need)
                assert result[treat]['count'] == int(not active and (using or hands))
                assert result[bad]['count'] == int(active and (using or hands))
legacy = checks('Agent(Id: 1, tyvas) IsActive=false: medsWorking=True (Using=False, Surgical=False, FirstAid=True)')
assert all(legacy[name]['count'] == 0 for name in (recover,treat,bad))
print('PASS: 51 medical control dashboard checks; legacy evidence remains unclassified.')
