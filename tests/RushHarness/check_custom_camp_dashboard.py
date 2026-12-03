import importlib.util
import sys
from collections import Counter
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
messages = Path(sys.argv[1]).read_text(encoding='utf-8-sig').splitlines()
labels = {
    'cover': 'Custom camp: cover selected',
    'random': 'Custom camp: random fallback',
    'failed': 'Custom camp: no accessible position',
}


def kind(line):
    if line.startswith('RUSH CAMP: '):
        return 'random' if 'source=random' in line else 'cover'
    if 'kind=Custom' in line and ('no reachable camp position' in line or 'camp position unreachable' in line):
        return 'failed'
    return None


expected = Counter(kind(line) for line in messages)
assert all(expected[key] > 0 for key in labels), 'Harness must exercise each diagnostic'
assert any('source=native' in line for line in messages)
assert any('source=geometry' in line for line in messages)
checks = 0
for lines in ([messages] + [[line] for line in messages]):
    actual = {v['name']: v for v in parser.process_raid(
        [('Info', i, line) for i, line in enumerate(lines)])['validations.json']}
    for key, label in labels.items():
        count = sum(kind(line) == key for line in lines)
        assert actual[label]['count'] == count, (label, actual[label], count)
        checks += 1
print(f'PASS {checks} custom camp dashboard checks across {len(messages)} runtime messages')
