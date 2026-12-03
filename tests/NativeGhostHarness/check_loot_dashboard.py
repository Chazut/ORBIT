import importlib.util
from pathlib import Path
root = Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(lines):
    return {v['name']:v for v in p.process_raid([('Info',i,x) for i,x in enumerate(lines)])['validations.json']}
checks=0
def check(value):
    global checks
    assert value
    checks+=1
names=['Native Ghost: native storage loot','Native Ghost: native loot body fallback','Native Ghost: exact body fallback reason']
for name in names: check(evaluate([])[name]['status']=='grey')
line='NATIVE GHOST LOOT: Sniper storage transfer started; item=ammo'
check(evaluate([line])[names[0]]['count']==1)
check(evaluate([line])[names[1]]['count']==0)
for reason in ['native-loot-equipment','native-loot-transaction-timeout','native-loot-unowned-transaction']:
    line='NATIVE GHOST: Sniper fallback to awake: native interaction requires its body: '+reason
    check(evaluate([line])[names[1]]['count']==1)
    check(evaluate([line])[names[2]]['count']==1)
for line in ['NATIVE GHOST: Sniper fallback to awake: action requires its body: goToLootPointNode bodyReason=native-loot-equipment',
             'NATIVE GHOST: Sniper fallback to awake: native tracking requires its body or combat: inventory-operation']:
    check(evaluate([line])[names[2]]['count']==1)
check(evaluate(['NATIVE GHOST: Sniper fallback to awake: native interaction requires its body'])[names[2]]['count']==0)
check(evaluate(['NATIVE GHOST: Sniper fallback to awake: body operation deferred: native-loot-equipment'])[names[1]]['count']==1)
print(f'Native loot dashboard: {checks} checks passed.')
