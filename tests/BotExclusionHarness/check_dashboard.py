import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
lines = [
    ('Info', 100, 'BOT EXCLUSION: requested bot=alpha source=PBT'),
    ('Warning', 101, 'BOT EXCLUSION: wake pending bot=alpha reason=safe-activation'),
    ('Warning', 102, 'BOT EXCLUSION: release retry bot=alpha error=Exception: example'),
    ('Info', 103, 'BOT EXCLUSION: released bot=alpha awake=True control=False'),
    ('Info', 104, 'BOT EXCLUSION: enable requested bot=alpha source=PBT'),
    ('Warning', 105, 'BOT EXCLUSION: enable retry bot=alpha error=Exception: example'),
    ('Info', 106, 'BOT EXCLUSION: enabled bot=alpha policy=normal'),
]
rows = {r['name']: r for r in parser.process_raid(lines)['validations.json']}
for suffix in ('requested', 'released', 'wake pending', 'release retry', 'enable requested', 'enable retry', 'enabled'):
    assert rows['Bot exclusions: ' + suffix]['count'] == 1, suffix
assert rows['Bot exclusions: wake pending']['status'] == 'amber'
assert rows['Bot exclusions: release retry']['status'] == 'amber'
assert rows['Bot exclusions: enable retry']['status'] == 'amber'
empty = {r['name']: r for r in parser.process_raid([])['validations.json']}
assert empty['Bot exclusions: released']['count'] == 0
print('Exclusion dashboard: 11 checks passed.')

sleep = [('Info', 200, 'BOT SLEEP: blocked bot=alpha source=Deep control=unchanged'),
         ('Info', 201, 'BOT SLEEP: awake bot=alpha control=unchanged'),
         ('Info', 202, 'BOT SLEEP: allowed bot=alpha source=Deep policy=normal'),
         ('Warning', 203, 'BOT SLEEP: wake pending bot=alpha reason=safe-activation'),
         ('Warning', 204, 'BOT SLEEP: wake retry bot=alpha error=Exception: example')]
rows = {r['name']: r for r in parser.process_raid(sleep)['validations.json']}
for suffix in ('blocked', 'awake', 'allowed', 'wake pending', 'wake retry'):
    assert rows['Bot sleep API: ' + suffix]['count'] == 1
    assert empty['Bot sleep API: ' + suffix]['count'] == 0
for suffix in ('wake pending', 'wake retry'):
    assert rows['Bot sleep API: ' + suffix]['status'] == 'amber'
print('Sleep-only dashboard: 12 checks passed.')

attached = [('Debug', 300, 'BRAIN ATTACHMENT: bot=alpha layer=none nativeAgentReady=False control=False'),
            ('Debug', 301, 'BRAIN ATTACHMENT: bot=beta layer=SAIN : Combat Layer nativeAgentReady=True control=False'),
            ('Debug', 302, 'BRAIN ATTACHMENT: bot=gamma layer=OrbitBrainLayer nativeAgentReady=True control=True')]
rows = {r['name']: r for r in parser.process_raid(attached)['validations.json']}
assert rows['Brain attachment: completed']['count'] == 3
assert rows['Brain attachment: initial native agent pending']['count'] == 1
assert empty['Brain attachment: completed']['count'] == 0
assert empty['Brain attachment: initial native agent pending']['count'] == 0
assert rows['Brain attachment: initial native agent pending']['status'] == 'green'
print('Brain attachment dashboard: 5 checks passed.')
