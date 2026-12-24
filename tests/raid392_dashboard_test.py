import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'dashboard'))
from parse_log import parse_orbit_line, process_raid
examples = {
    'Sniper: squad spacing': 'SNIPER SPACING: Agent(LLlap_TV) phase=approaching site anchor=(1,2,3) target=(4,2,6) separation=4.2m',
    'Weapons: redundant redraw skipped': 'WeaponSwap.Finalize(ggb654): main weapon already ready; redraw skipped',
    'Weapons: redraw confirmed': 'WeaponSwap.Finalize(ggb654): main weapon ready confirmed',
    'Weapons: redraw unconfirmed': 'WeaponSwap.Finalize(ggb654): main weapon return unconfirmed accepted=True callback=False succeeded=False',
    'Weapons: operation deferred': 'WeaponSwap.WaitForIsChangingWeapon(ggb654): hit 5000ms cap; next weapon operation deferred',
}
result = {x['name']: x for x in process_raid([parse_orbit_line('[Info   :     ORBIT] F100: ' + s) for s in examples.values()])['validations.json']}
empty = {x['name']: x for x in process_raid([])['validations.json']}
for name in examples:
    assert result[name]['count'] == 1 and result[name]['evidence']['frame'] == 100, result[name]
    assert empty[name]['count'] == 0 and empty[name]['status'] == 'grey', empty[name]
print('PASS 10 raid392 dashboard recognition/absence checks')
