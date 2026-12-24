import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
cases=[('Objectives: spread quest generation','MAIN GENERATION: Squad(id: 1) quests=102 positions=51 reachable=0','green'),
       ('Sniper: bounded approach expired','RUSH: Squad(id: 1) kind=Sniper step=1/1 site=West state=failed: approach timeout','amber'),
       ('Sniper: bounded approach expired','RUSH: Squad(id: 1) kind=Sniper step=1/1 site=West state=failed: return timeout','amber')]
cases.append(('Native Ghost: hunt stalled physical fallback',
              'NATIVE GHOST: Pskov fallback to awake: hunt movement stalled for 90s despite local recovery: order=(200, 0, 10)', 'amber'))
cases.append(('Native Ghost: reached corner continuation',
              'NATIVE GHOST: Pskov continued past reached corner: from=(-645.109,-59.642,496.077) corner=(-645.120,-59.644,496.075) next=(0,0,10); native goal retained', 'green'))
for name,line,status in cases:
    rows={r['name']:r for r in p.process_raid([('Info',1,line)])['validations.json']}
    assert rows[name]['count']==1 and rows[name]['status']==status,(name,rows[name])
    empty={r['name']:r for r in p.process_raid([])['validations.json']}
    assert empty[name]['status']=='grey'
print(f'PASS {len(cases)*2} raid267 dashboard checks')
