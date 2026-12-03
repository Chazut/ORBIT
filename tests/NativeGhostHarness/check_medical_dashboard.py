import importlib.util
from pathlib import Path

root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def evaluate(bodies):
    return {v['name']: v for v in parser.process_raid([('Info', i, b) for i, b in enumerate(bodies)])['validations.json']}

label = 'Native Ghost: Sanitar medical observations'
errors = 'Native Ghost: medical diagnostic unavailable'
assert evaluate([])[label]['status'] == 'grey'
assert evaluate([])[errors]['status'] == 'grey'
lines = [f'NATIVE MEDICAL: Test [id] role={role} ghost=False using=True usingObservedFor=30.0s'
         for role in ('bossSanitar', 'followerSanitar')]
results = evaluate(lines)
assert results[label]['status'] == 'green' and results[label]['count'] == 2
assert results[errors]['count'] == 0
results = evaluate(['NATIVE MEDICAL: [id] snapshot-error=InvalidOperationException'])
assert results[label]['count'] == 0
assert results[errors]['status'] == 'amber' and results[errors]['count'] == 1
skipped = 'Sanitar: ambient medicine skipped'
failed = 'Sanitar: ambient medicine guard unavailable'
assert evaluate([])[skipped]['status'] == 'grey'
assert evaluate([])[failed]['status'] == 'grey'
results = evaluate(['SANITAR PATROL: Sanitar (id) skipped scripted medicine; normal medical treatment preserved'])
assert results[skipped]['status'] == 'green' and results[skipped]['count'] == 1
assert results[failed]['count'] == 0
results = evaluate(['SANITAR PATROL: scripted medicine guard unavailable: changed call shape'])
assert results[failed]['status'] == 'amber' and results[failed]['count'] == 1
assert results[skipped]['count'] == 0
print('Medical and Sanitar patrol dashboard: 12 checks passed.')
