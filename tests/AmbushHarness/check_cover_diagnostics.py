import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
messages = Path(sys.argv[1]).read_text(encoding='utf-8-sig').splitlines()
checks = 0
for message in messages:
    actual = {v['name']: v for v in parser.process_raid([('Info', 0, message)])['validations.json']}
    for label, expected in (
        ('Ambush: physical cover fallback', message.startswith('AMBUSH COVER:')),
        ('Ambush: cover search diagnostics', message.startswith('CAMP COVER SEARCH:')),
        ('Ambush: holding position', False),
        ('Ambush: main completed', False),
    ):
        assert actual[label]['count'] == int(expected), (message, label, actual[label])
        checks += 1
assert any('state=cancelled' in message for message in messages)
assert any('kind=Hotspot' in message and 'source=geometry' in message for message in messages)
print(f'PASS {checks + 2} cover diagnostic dashboard checks across {len(messages)} production harness messages')
