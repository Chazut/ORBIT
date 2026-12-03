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
    'started': 'Ambush: initial Kill cover search',
    'retry': 'Ambush: initial Kill alternate anchor',
    'paused': 'Ambush: initial Kill search paused',
    'ready': 'Ambush: initial Kill cover ready',
    'failed': 'Ambush: initial Kill search failed',
}
expected = Counter(next(state for state in labels if f' state={state} ' in line)
                   for line in messages)
assert all(expected[state] > 0 for state in labels), 'Harness must exercise all search states'
checks = 0
for bodies in ([message] for message in messages):
    actual = {v['name']: v for v in parser.process_raid(
        [('Info', i, line) for i, line in enumerate(bodies)])['validations.json']}
    for state, label in labels.items():
        assert actual[label]['count'] == sum(f' state={state} ' in line for line in bodies)
        checks += 1
    for label in ('Ambush: holding position', 'Ambush: main completed'):
        assert actual[label]['status'] == 'grey' and actual[label]['count'] == 0
        checks += 1
actual = {v['name']: v for v in parser.process_raid(
    [('Info', i, line) for i, line in enumerate(messages)])['validations.json']}
for state, label in labels.items():
    assert actual[label]['count'] == expected[state]
    checks += 1
print(f'PASS {checks} initial Kill search dashboard checks across {len(messages)} real harness messages: {dict(expected)}')
