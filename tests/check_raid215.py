from pathlib import Path
import importlib.util
import sys

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
samples = {
    'Rush: route estimate': 'RUSH ROUTE: Squad(id: 1) kind=Boss site=Sanatorium cost=558.1m source=partial path estimate origin=(0,0,0)',
    'Rush: sector selected': 'RUSH SELECT: Squad(id: 1) kind=Boss site=Sanatorium cost=558.1m source=partial path estimate origin=(0,0,0)',
    'Loot: Pack n Strap belt searched': 'BELT LOOT: bot corpse=dead entries=4',
    'Ambush: airdrop decision': 'AIRDROP DECISION: Squad(id: 2) source=release reason=roll rejected leader=Skulltag members=4 style=Aggressive chance=0.250 roll=0.803 distance=161.0m radius=500m target=(0,0,0)',
}
for label, message in samples.items():
    result = {v['name']: v for v in parser.process_raid([('Info', 1, message)])['validations.json']}
    assert result[label]['status'] == 'green', label
empty = {v['name']: v for v in parser.process_raid([])['validations.json']}
assert all(empty[label]['status'] == 'grey' for label in samples)
print('PASS 8 raid215 dashboard checks')
