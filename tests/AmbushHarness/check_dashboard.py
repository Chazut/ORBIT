import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
label = 'Ambush: direct airdrop loot'

def check(bodies):
    records = [('Info', i, body) for i, body in enumerate(bodies)]
    return {v['name']: v for v in parser.process_raid(records)['validations.json']}[label]

assert check([])['status'] == 'grey'
messages = [f'AMBUSH: Squad(id: 3) direct airdrop loot reason=no reachable cover landed={landed}'
            for landed in ('True', 'False')]
for message in messages:
    result = check([message])
    assert result['status'] == 'green' and result['count'] == 1
assert check(messages)['count'] == 2
assert check(['AMBUSH: Squad(id: 3) holding kind=Airdrop duration=60s'])['status'] == 'grey'
print('PASS: 5 direct airdrop dashboard checks')

messages = ['AMBUSH: Squad(id: 1) holding kind=Extract duration=until-time-extract',
            'AMBUSH: Squad(id: 1) extract camp completed at time-based departure hold=1800s']
result = {v['name']: v for v in parser.process_raid([('Info', i, message) for i, message in enumerate(messages)])['validations.json']}
assert result['Ambush: extract camp until departure']['count'] == 1
assert result['Ambush: extract camp departure']['count'] == 1
print('PASS: 2 extract-camp dashboard checks')

labels = {'paused': 'paused', 'resumed': 'resumed without reroll', 'completed': 'loot completed', 'abandoned': 'abandoned'}
samples = [f'AIRDROP CONTINUATION: Squad(id: 2) state={state} reason=member in combat stage=approach drop=123 target=(1,2,3) held=20.0s duration=90.0s roll=preserved' for state in labels]
result = {v['name']: v for v in parser.process_raid([('Info', i, message) for i, message in enumerate(samples)])['validations.json']}
for state, label in labels.items():
    assert result['Airdrop continuation: ' + label]['count'] == 1
result = {v['name']: v for v in parser.process_raid([('Info', i, message) for i, message in enumerate(samples[:2])])['validations.json']}
assert result['Airdrop continuation: loot completed']['count'] == 0
assert result['Airdrop continuation: abandoned']['count'] == 0
print('PASS: 6 airdrop continuation dashboard checks')
