import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(bodies):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(bodies)])['validations.json']}
cases={
    'Exfil: available exit retained during recovery':('Agent(Id: 11) exfil recovery: keeping Waypoint(809) despite blocked approach (226m remaining), awaiting local unsticking','green'),
    'Movement: bounded local rescue':('Agent(Id: 15) idle-island rescue: teleported 16m to a navmesh point connected to its objective (stranded 25s), bounded local rescue from=(1,0,1) to=(17,0,1)','green'),
    'Movement: validated corner fallback':('Agent(Id: 15) teleporting to (17,0,1) (validated local path-corner fallback)','green'),
    'Loot: native patrol route suppressed':('LOOT PATROL: 6ab77bf0df492d334ca8223f resumed patrol state without submitting a native route','green'),
    'Loot: patrol resume guard unavailable':('LOOT PATROL: resume guard unavailable; loot cleanup will keep native patrol paused: shape changed','amber'),
    'Exfil: failed target and cache released':('Agent(Id: 11) exfil recovery: cleared failed exit Waypoint(809) and selection cache, extraction intent preserved','green'),
}
checks=0
for label,(line,color) in cases.items():
    assert evaluate([])[label]['status']=='grey';checks+=1
    result=evaluate([line])[label];assert result['status']==color and result['count']==1;checks+=1
print(f'Raid140 movement dashboard: {checks} checks passed.')
