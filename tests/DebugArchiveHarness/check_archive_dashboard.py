import sys
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'dashboard'))
import parse_log

def rows(text):
    return {row['name']: row for row in parse_log.process_raid([('Info', 1, text)])['validations.json']}

checks = 0
for state in ('Included', 'Cached', 'Unsupported', 'Raid-in-progress'):
    result = rows(f'RR EXPORT: archive={state} raid=example')
    assert result['Diagnostics: RR importable archive']['count'] == 1
    assert result['Diagnostics: RR importable archive missing']['count'] == 0
    assert result['Diagnostics: RR transfer failures']['count'] == 0
    checks += 3
result = rows('RR EXPORT: archive=Missing raid=example')
assert result['Diagnostics: RR importable archive missing']['count'] == 1
assert result['Diagnostics: RR importable archive']['count'] == 0
assert result['Diagnostics: RR positions missing']['count'] == 0
checks += 3
print(f'PASS {checks} portable RR archive dashboard checks')
result = rows('DEBUG ZIP notification connection unavailable; reconnecting. Connection closed.')
assert result['Debug ZIP: notification connection interrupted']['count'] == 1
assert result['Debug ZIP: notification connection interrupted']['status'] == 'amber'
result = rows('DEBUG ZIP saved: example.zip')
assert result['Debug ZIP: notification connection interrupted']['count'] == 0
assert result['Debug ZIP: saved']['count'] == 1
print('PASS 4 notification dashboard checks')

result = rows('Diagnostic storage: raids=25, kept=20, archived=5, purged=0, bytes=90000->40000, limit=5000000000.')
assert result['Diagnostics: storage cleanup']['count'] == 1
assert result['Diagnostics: storage limit exceeded']['count'] == 0
result = rows('Diagnostic storage remains above the limit: recent raids and protected/unrecognized files were kept.')
assert result['Diagnostics: storage limit exceeded']['count'] == 1
assert result['Diagnostics: storage limit exceeded']['status'] == 'amber'
print('PASS 4 diagnostic storage dashboard checks')
