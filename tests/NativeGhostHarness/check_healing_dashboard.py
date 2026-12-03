import importlib.util
from pathlib import Path
root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('parser', root/'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
def evaluate(lines):
    return {v['name']:v for v in parser.process_raid([('Info', i, x) for i,x in enumerate(lines)])['validations.json']}
name='Native Ghost: simulated wound care retained'
assert evaluate([])[name]['status']=='grey'
line='NATIVE GHOST HEAL: Jr Sgt Groza simulated wound care retained hp=416.0 expected=416.0'
assert evaluate([line])[name]['count']==1 and evaluate([line])[name]['status']=='green'
assert evaluate(['NATIVE GHOST: Jr Sgt Groza fallback to awake: action requires its body: heal'])[name]['count']==0
assert evaluate([line.replace('.',',')])[name]['count']==1
print('Healing dashboard: 4 checks passed.')
