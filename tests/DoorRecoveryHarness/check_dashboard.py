import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'dashboard'))
from parse_log import parse_orbit_line, process_raid
samples={
 'Doors: collision ownership restored':'DOOR COLLISION: door=a action=reconciled source=native-cleanup state=Open ignored=True',
 'Doors: recovery paused for interaction':'DOOR RECOVERY: Agent(a) action=hold reason=body-animation state=DoorInteraction limit=6.0s',
 'Doors: recovery resumed after interaction':'DOOR RECOVERY: Agent(a) action=resume reason=interaction-ended state=None',
 'Doors: interaction recovery timeout':'DOOR RECOVERY: Agent(a) action=timeout reason=body-animation state=DoorInteraction limit=6.0s recovery=resumed',
 'Doors: occupied closing deferred':'DOOR CLOSE: Agent(a) door=b action=deferred reason=occupied occupant=self includeNear=True',
}
rows={r['name']:r for r in process_raid([parse_orbit_line('[Info   :     ORBIT] F123: '+s) for s in samples.values()])['validations.json']}
empty={r['name']:r for r in process_raid([])['validations.json']}
for name in samples:
 assert rows[name]['count']==1 and rows[name]['evidence']['frame']==123, rows[name]
 assert empty[name]['count']==0 and empty[name]['status']=='grey',empty[name]
assert rows['Doors: interaction recovery timeout']['status']=='amber'
print('PASS 11 issue22 dashboard evidence/absence/timeout checks')
