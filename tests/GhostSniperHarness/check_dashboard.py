import importlib.util,sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
parser=importlib.util.module_from_spec(spec);spec.loader.exec_module(parser)
logs=(Path(__file__).parent/'bin/Release/net10.0/sniper-logs.txt').read_text().splitlines()
rows={r['name']:r for r in parser.process_raid([('Info',i,line) for i,line in enumerate(logs)])['validations.json']}
checks=0
for label in ['awake enemy detected','target assigned','contact cancelled','scan diagnostics','handoff failure']:
    row=rows['Ghost sniper: '+label]
    assert row['count']>0,row
    assert row['status']==('amber' if label=='handoff failure' else 'green'),row
    checks+=2
empty={r['name']:r for r in parser.process_raid([])['validations.json']}
assert empty['Ghost sniper: target assigned']['status']=='grey';checks+=1
for label in ['started','perception','shot recorded','ended']:
    row=rows['Sniper tracking: '+label]
    assert row['count']>0 and row['status']=='green',row
    assert empty['Sniper tracking: '+label]['status']=='grey'
    checks+=2
assert empty['Sniper tracking: failure']['status']=='grey';checks+=1
print(f'PASS {checks} dashboard checks using actual scanner logs')
