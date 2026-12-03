import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
label = 'Ghost wakes: unsafe landing deferred'

def evaluate(lines):
    values = parser.process_raid([('Warning', 100 + i, body) for i, body in enumerate(lines)])
    return next(v for v in values['validations.json'] if v['name'] == label)

old = 'GHOST WAKE GROUND: Priest activation deferred at=(-318.93, -5.18, -165.92) reason=controller-unavailable nextProbe=8'
new = 'GHOST WAKE GROUND: Priest activation deferred at=(-318.93, -5.18, -165.92) reason=controller-dimensions-invalid nextProbe=8 controller=Impostor prone=True height=0.000 radius=0.300 center=(0, 0.43, 0) scale=(1, 1, 1) up=(0, 1, 0) mask=1'
assert evaluate([])['status'] == 'grey'
assert evaluate([old])['count'] == 1
result = evaluate([new])
assert result['count'] == 1 and result['status'] == 'amber'
assert 'controller-dimensions-invalid' in result['evidence']['body']
assert evaluate([old, new])['count'] == 2
assert 'Body geometry' in result['note']
delayed = 'GHOST WAKE GROUND: Delta activation deferred at=(0, 0, 0) reason=no-local-mesh initialReason=another-body nextProbe=0 attempts=9 probes=64 elapsedMs=2400.0 controller=Impostor'
assert evaluate([delayed])['count'] == 1
assert 'elapsedMs=2400.0' in evaluate([delayed])['evidence']['body']
assert 'elapsedMs' in evaluate([delayed])['note']
success = 'GHOST WAKE GROUND: Delta supported before activation from=(0, 0, 0) to=(2, 0, 0) sameFloor=True attempts=9 probes=65 elapsedMs=2400.0 source=lateral'
values = parser.process_raid([('Debug', 105, success)])['validations.json']
resolved = next(v for v in values if v['name'] == 'Ghost wakes: ground certified before activation')
assert resolved['count'] == 1
assert 'elapsedMs=2400.0' in resolved['evidence']['body']
assert 'not an immediate wake' in resolved['note']
print('Wake dashboard: 12 checks passed.')
