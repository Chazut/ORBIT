import importlib.util
import sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(lines):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(lines)])['validations.json']}
cases={
 'Awake vision: close invisible enemy snapshot':'AWAKE VISION: Dakota [owner] target=SamSWAT distance=0.70m invisibleFor=5s canShoot=False checkAgo=0.20 filter=pass sain=ready',
 'Marked rush: stalled room entrance abandoned':'RUSH: Squad(id: 4) kind=Marked state=skipped: room entrance stalled',
 'Exfil navigation uses approach fallback':'EXFIL NAV: coast no interior NavMesh point; approach=(12,0,0)',
 'Exfil navigation has no usable approach':'EXFIL NAV: coast no interior NavMesh point; approach=unavailable',
}
for name,line in cases.items():
    assert evaluate([])[name]['status']=='grey',name
    result=evaluate([line])[name]
    assert result['status']=='amber' and result['count']==1,(name,result)
print('PASS 8 raid231 dashboard checks')
