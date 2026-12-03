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
    'Travel: route decisions':'TRAVEL ROUTE: Agent(id: 1) archetype=Cautious reason=planned detours=2 paths=6 probes=44 waitMs=180.0 length=120.0->135.0 exposed=100.0->55.0 cacheHits=40 cacheMisses=4 error=none',
    'Travel: observation stops':'TRAVEL OBSERVE: Agent(id: 1) archetype=Timmy seconds=2.00',
    'Travel: moving squad watch':'TRAVEL WATCH: Agent(id: 1) slot=2/4 requestedYaw=-165.0 lane=-2.50 moving=True',
}
checks=0
for label,line in cases.items():
    assert evaluate([])[label]['status']=='grey';checks+=1
    assert evaluate([line])[label]['count']==1;checks+=1
for archetype in ['Timmy','Cautious','Average','Aggressive','VeryAggressive']:
    assert evaluate([cases['Travel: route decisions'].replace('Cautious',archetype)])['Travel: route decisions']['count']==1;checks+=1
print(f'{checks} travel dashboard checks passed')
