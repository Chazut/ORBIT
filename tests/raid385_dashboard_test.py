import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'dashboard'))
from parse_log import parse_orbit_line, process_raid

lines = [
    '[Info   :     ORBIT] F50: Agent(gospod) member access cooldown: Waypoint(1300) reason=unreachable retry=15s approachReset=5m',
    '[Info   :     ORBIT] F51: Directional mine safety: 12 trigger footprints registered; route checks enabled',
    '[Info   :     ORBIT] F52: Directional mine route rejected: mine=LexOs from=(100, 3, 310) segment=(100, 3, 310)->(110, 3, 315)',
]
found = {v['name']: v for v in process_raid([parse_orbit_line(x) for x in lines])['validations.json']}
names = ['Loot: member access retry delayed', 'Navigation: directional mine triggers registered', 'Navigation: route through directional mine rejected']
for name in names:
    assert found[name]['count'] == 1 and found[name]['evidence']['frame'] is not None, found[name]
empty = {v['name']: v for v in process_raid([])['validations.json']}
for name in names:
    assert empty[name]['count'] == 0 and empty[name]['status'] == 'grey', empty[name]
print('Raid385 dashboard: 6 recognition/absence checks passed.')
