import importlib.util
import sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
cases={
 'Rush: native door opening':'RUSH: Squad(id: 0) kind=Marked step=1/1 site=Dorms 314 state=opening door',
 'Loot main: entry':'LOOT MAIN ENTRY: Squad(id: 3) cell=(8, 3) preservePoi=True localValidation=True',
 'Loot main: local path refresh':'LOOT MAIN RECHECK: Squad(id: 3) cell=(8, 3) local path cache refreshed; candidates use frame budget',
}
for name,line in cases.items():
 result={v['name']:v for v in p.process_raid([('Info',1,line)])['validations.json']}
 assert result[name]['count']==1, name
empty={v['name']:v for v in p.process_raid([])['validations.json']}
for name in cases:assert empty[name]['status']=='grey'
print('PASS 6 raid217 dashboard checks')
