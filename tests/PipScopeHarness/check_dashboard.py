import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
try:
    import parse_log as parser
except ModuleNotFoundError as e:
    if e.name != 'parse_log':
        raise
    print('UNSUPPORTED: set PYTHONPATH to the ORBIT developer dashboard directory.', file=sys.stderr)
    sys.exit(2)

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
