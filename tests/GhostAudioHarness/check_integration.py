import importlib.util
import sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def results(lines): return {v['name']:v for v in p.process_raid([('Debug',i,b) for i,b in enumerate(lines)])['validations.json']}
cases={
 'Ghost audio: varied shot schedule':'GHOST AUDIO PLAN: shooter=abc mode=Bolt shots=8/45 duration=120.0s maxGap=25.2s',
 'Ghost audio: obsolete sounds cancelled':'GHOST AUDIO STOP: fight=abcdef shooter=all',
}
checks=0
for name,line in cases.items():
 assert results([])[name]['status']=='grey'; checks+=1
 for sample in [line,line.replace('120.0','120,0').replace('25.2','25,2')]:
  r=results([sample])[name];assert r['status']=='green' and r['count']==1,r;checks+=1
s=(root/'Orbit/Systems/DormancySystem.cs').read_text()
assert s.index('if (_activeFights.Count > 0) PumpGhostFights();') < s.index('if (_pendingShots.Count > 0) PumpGhostFightShots();');checks+=1
assert 'StopFightSounds(fight.AudioId);\n                _activeFights.RemoveAt(i);' in s;checks+=1
assert 'private void ReleaseFightPins(ActiveGhostFight fight)\n    {\n        StopFightSounds(fight.AudioId);' in s;checks+=1
for token in ['CancelGhostShooter(victim.Player.ProfileId);','CancelGhostShooter(victim.GetPlayer?.ProfileId);','CancelGhostShooter(bot.GetPlayer.ProfileId);','CancelGhostShooter(bot.ProfileId);','CancelGhostShooter(agent.Player?.ProfileId);']:
 assert token in s;checks+=1
spectator=(root/'Orbit/Systems/DormancySystem.Spectators.cs').read_text()
assert 'try { ReleaseFightPins(fight); }' in spectator;checks+=1
print(f'PASS {checks} dashboard and lifecycle wiring checks')
