import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
cases = {
    'Main approach: circulation interrupted': 'MAIN APPROACH: Squad(id: 5) type=Kills target=(1,2,3) state=started reason=no progress toward main for 60s',
    'Main approach: directed route leg': 'MAIN APPROACH: Squad(id: 5) type=Kills target=(1,2,3) state=leg reason=point=(0,1,2) remaining=20m',
    'Main approach: objective temporarily deferred': 'MAIN APPROACH: Squad(id: 5) type=Kills target=(1,2,3) state=deferred reason=no advancing native route',
    'Quest target: contained walkable position': 'QUEST POINT: id=test state=placed point=(0,1,2) bounds=test',
    'Quest target: non-visit or unreachable zone excluded': 'QUEST POINT: id=place_merch_022_2 state=excluded reason=elimination zone',

    'Multi-step: recorded fallback requested': 'MULTISTEP FALLBACK: Squad(id: 5) operation=d2 step=D-2 gate button reason=autonomous search exhausted',
    'Multi-step: recorded fallback leg': 'MULTISTEP FALLBACK: Squad(id: 5) operation=d2 step=D-2 gate button leg=(-75, -17, 69)',
    'Multi-step: card scan without inventory card': 'MULTISTEP CARD: Squad(id: 5) operation=saferoom-extract reader=Shopping_Mall_DesignStuff_00051 scan requested without inventory card',
    'Multi-step: optional closure skipped': 'MULTISTEP OPTIONAL: Squad(id: 5) operation=saferoom-extract step=Close Saferoom skipped after local attempt budget',
    'Sniper: recorded rescue route': 'SNIPER FALLBACK: Squad(id: 5) site=west route=west:up reason=travel timeout',
    'Rush: recorded rescue route': 'RUSH FALLBACK: Squad(id: 5) site=RB-BK reason=unreachable',
    'Sniper: recorded local gap recovery': 'SNIPER RELOCATION: bot stage=recorded-transit from=(1,2,3) to=(2,2,3) distance=1m heightGap=0',
    'Ambush: physical cover fallback': 'AMBUSH COVER: Squad(id: 5) source=geometry category=Soft position=(400, 18, -390)',
}
empty = {v['name']: v for v in parser.process_raid([])['validations.json']}
for label, message in cases.items():
    rows = {v['name']: v for v in parser.process_raid([('Info', 1, message)])['validations.json']}
    assert rows[label]['count'] == 1 and rows[label]['status'] == 'green', label
    assert empty[label]['status'] == 'grey', label
print(f'PASS: {len(cases)*2} recorded fallback, interaction and cover dashboard checks')
