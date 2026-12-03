import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
def results(line):
    return {v['name']: v for v in parser.process_raid([('Info', 1, line)])['validations.json']}
normal = 'PERF CODE PREPARE: methods=170 unavailable=0 elapsedMs=4.25 cached=3 roots=71 callees=99 capped=0 unreadable=0'
for line in [normal, 'PERF CODE PREPARE: methods=73 unavailable=0 elapsedMs=2.79']:
    rows = results(line)
    assert rows['Performance: managed code preparation']['count'] == 1
    assert rows['Performance: code preparation limited']['status'] == 'grey'
for field in ['unavailable', 'capped', 'unreadable']:
    row = results(normal.replace(field + '=0', field + '=1'))['Performance: code preparation limited']
    assert row['count'] == 1 and row['status'] == 'amber'
row = results('Death code preparation bindings unavailable: players: TypeLoadException: sample')['Performance: code preparation limited']
assert row['count'] == 1 and row['status'] == 'amber'
print('PASS 8 loading preparation dashboard checks')
