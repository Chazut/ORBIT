import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py');p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(lines):return {v['name']:v for v in p.process_raid([('Info',i,x) for i,x in enumerate(lines)])['validations.json']}
labels=['Native Ghost: native corpse interaction','Native Ghost: native corpse storage','Native Ghost: native corpse body fallback']
for label in labels:assert evaluate([])[label]['status']=='grey'
line='NATIVE GHOST CORPSE: Sanitar retained native interaction; target=corpse mode=SimpleLook'
assert evaluate([line])[labels[0]]['count']==1
assert evaluate([line])[labels[1]]['count']==0
assert evaluate(['NATIVE GHOST CORPSE: Sanitar storage transfer started; item=item'])[labels[1]]['count']==1
for reason in ['surgery','equipment','drop','unowned-transaction','transaction-failed','transaction-timeout','transaction-state','target-lost','contract','mode','state','inventory-missing','decision-change']:
    line='NATIVE GHOST: Sanitar fallback to awake: native interaction requires its body: native-corpse-'+reason
    assert evaluate([line])[labels[2]]['count']==1
    assert evaluate([line])['Native Ghost: exact body fallback reason']['count']==1
print('Native corpse dashboard: 32 checks passed.')
