import importlib.util
from pathlib import Path
import sys
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('loading_parser',root/'dashboard/parse_log.py')
parser=importlib.util.module_from_spec(spec);spec.loader.exec_module(parser)
def evaluate(messages):
    rows=parser.process_raid([('Info',i,m) for i,m in enumerate(messages)])['validations.json']
    return {r['name']:r for r in rows}
ready='Performance: loading preparation'
failed='Performance: loading preparation failed'
rows=evaluate(['LOAD PROFILE: status=ready totalMs=1234.56 gc0=1 points=2616 coverCandidates=5 paths=4 pathCacheHits=1 cornerFallbacks=0 coverSamples=2 sceneScans=1 voxelVisits=200 phasesInclusive=Manager:1200.00/1;Covers:500.00/2616;'])
assert rows[ready]['count']==1 and rows[ready]['status']=='green'
assert rows[failed]['count']==0
rows=evaluate(['LOAD PROFILE: status=failed totalMs=22.00 gc0=0 phasesInclusive=Config:20.00/1;'])
assert rows[ready]['count']==0 and rows[failed]['count']==1 and rows[failed]['status']=='amber'
rows=evaluate([])
assert rows[ready]['count']==rows[failed]['count']==0
print('PASS loading dashboard ready/failed/absent cases')
