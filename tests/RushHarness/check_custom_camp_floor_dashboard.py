import importlib.util
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
messages = (root / 'work/custom-camp-floor/harness.log').read_text(encoding='utf-8-sig').splitlines()
patterns = {
    'Custom rush: floor-aware approach': r'RUSH CUSTOM APPROACH: .+ state=(?:final|leg) ',
    'Custom rush: wrong arrival guarded': r'RUSH CUSTOM APPROACH: .+ state=rejected ',
    'Custom camp: search diagnostics': r'RUSH CAMP SEARCH: .+ state=selected ',
    'Custom camp: search exhausted': r'RUSH CAMP SEARCH: .+ state=failed ',
}
checks = 0
actual = {v['name']: v for v in parser.process_raid([('Info', i, line) for i, line in enumerate(messages)])['validations.json']}
for label, pattern in patterns.items():
    expected = [line for line in messages if re.search(pattern, line)]
    assert expected, label
    assert actual[label]['count'] == len(expected), (label, actual[label], len(expected))
    # Exercise each outcome independently, including amber rejection diagnostics.
    single = {v['name']: v for v in parser.process_raid([('Info', 0, expected[0])])['validations.json']}
    assert single[label]['count'] == 1, label
    checks += 3
print(f'PASS {checks} floor-aware camp dashboard checks ({len(messages)} runtime log messages)')
