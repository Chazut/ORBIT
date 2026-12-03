import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('orbit_parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = parser
spec.loader.exec_module(parser)
def rows(message):
    return {v['name']: v for v in parser.process_raid([('Info', 12, message)] if message else [])['validations.json']}
cases = {
    'PiP scoped wake: adapter ready': ('PiP Disabler scoped wake compatibility ready', 'green'),
    'PiP scoped wake: adapter unavailable': ('PiP Disabler scoped wake compatibility unavailable: MissingMethodException', 'amber'),
    'Fika scope sync: update skipped': ('SCOPE SYNC: update skipped: InvalidOperationException', 'amber'),
}
for name, (message, status) in cases.items():
    assert rows(message)[name]['status'] == status, (name, rows(message)[name])
    assert rows(None)[name]['status'] == 'grey'
print('PASS: 6 PiP dashboard checks')
