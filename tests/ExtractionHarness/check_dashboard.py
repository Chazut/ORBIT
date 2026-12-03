import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(bodies):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(bodies)])['validations.json']}
cases={
    'Exfil navigation target inside trigger':('EXFIL NAV: exit_var1_1_constant interior target=(629,-2,-127) approach=(618,4,-125)','green'),
    'Exfil navigation uses approach fallback':('EXFIL NAV: exit_var1_1_constant no interior NavMesh point; retaining approach and local extraction fallback','amber'),
}
checks=0
for label,(line,color) in cases.items():
    assert evaluate([])[label]['status']=='grey';checks+=1
    result=evaluate([line])[label];assert result['status']==color and result['count']==1;checks+=1
print(f'Raid128 dashboard: {checks} checks passed.')
