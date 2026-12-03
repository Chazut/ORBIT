import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py');p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def get(bodies): return {x['name']:x for x in p.process_raid([('Info',i,b) for i,b in enumerate(bodies)])['validations.json']}
label='Movement: unsafe awake step blocked'
assert get([])[label]['status']=='grey'
for reason in ['unsupported-step','navmesh-edge','disconnected-step','no-local-navmesh']:
 v=get([f'MOVEMENT SAFETY: Agent(Id: 8, Name: Bobitec) blocked reason={reason} from=(259,13,-41) direction=(1,0,0) target=(190,1,-63) corner=1'])[label]
 assert v['status']=='amber' and v['count']==1
v=get(['Squad(id: 0) local loot exhausted: 1 without a target, 0 finished; re-evaluating Waypoint(914, Synthetic, Synthetic_914)'])['LootValue local exhaustion recheck']
assert v['count']==1 and v['status']=='green'
print('Raid232 dashboard: 6 checks passed.')
