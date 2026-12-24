import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root/'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root/'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
def evaluate(lines):
    return {v['name']:v for v in parser.process_raid([('Info', i, x) for i,x in enumerate(lines)])['validations.json']}
names=['Ghost spawn: initial contact deferred','Ghost spawn: contact retained','Ghost spawn: first sleep blocked by combat']
lines=[
    'GHOST SPAWN: Appleseed24 deferred initial AI contact with sniper for first sleep poll source=sain-goal',
    'GHOST SPAWN CONTACT: Appleseed24 [pmc] retained source=vision reason=existing-contact participant=contact target=sniper seen=True visible=True canShoot=True shots=0',
    'GHOST INITIAL SLEEP BLOCKED: Appleseed24 [pmc] reason=goal-enemy target=sniper targetName=sniper targeting=none human=725.0m firstActive=True age=0.2s seen=True visible=True canShoot=False underFire=False',
]
for name in names: assert evaluate([])[name]['status']=='grey'
values=evaluate(lines)
for name,status in zip(names, ['green','amber','amber']):
    assert values[name]['status']==status and values[name]['count']==1
print('Spawn dashboard: 6 checks passed.')
name='Spawn: early death diagnostics'
assert evaluate([])[name]['status']=='grey'
assert evaluate(['SPAWN DEATH: Kita [test] damageType=Landmine activeAge=0.260s'])[name]['status']=='amber'
assert evaluate(['SPAWN DEATH: Kita [test] damageType=Landmine activeAge=0.260s'])[name]['count']==1
print('Early spawn death dashboard: 3 checks passed.')
