import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def rows(messages):
    return {v['name']: v for v in parser.process_raid([
        ('Debug', i, message) for i, message in enumerate(messages)
    ])['validations.json']}

empty = rows([])
assert empty['Airdrop: arrival sight accepted']['status'] == 'grey'
assert empty['Airdrop: arrival sight blocked']['status'] == 'grey'
observed = rows([
    'AIRDROP ARRIVAL: Agent(Id: 5, BsgId: 8, Name: Example) point=1000034 clear=False collider=wall hitDistance=0.5 bot=(1,0,0) target=(0,1,0) targetMissing=False',
    'AIRDROP ARRIVAL: Agent(Id: 5, BsgId: 8, Name: Example) point=1000034 clear=True collider=crate hitDistance=0.5 bot=(1,0,0) target=(0,1,0) targetMissing=False'
])
assert observed['Airdrop: arrival sight accepted']['count'] == 1
assert observed['Airdrop: arrival sight blocked']['count'] == 1
assert observed['Airdrop: arrival sight accepted']['status'] == 'green'
assert observed['Airdrop: arrival sight blocked']['status'] == 'amber'
print('PASS 6 airdrop arrival dashboard checks')
