import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(bodies):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(bodies)])['validations.json']}
cases={
    'Ghost spectators: bots awake for spectating':('GHOST SPECTATOR: no active human players, Ghost Mode suspended; waking 18 ORBIT and 12 native bots','green'),
    'Ghost spectators: player returned':('GHOST SPECTATOR: human player active again, Ghost Mode resumed','green'),
    'Ghost spectators: player state unavailable':('GHOST SPECTATOR: player state unavailable; keeping current Ghost state: sample error','amber'),
    'Ghost spectators: wake error':('GHOST SPECTATOR: wake failed (#1): sample error','amber'),
}
checks=0
for label,(line,color) in cases.items():
    assert evaluate([])[label]['status']=='grey';checks+=1
    result=evaluate([line])[label];assert result['status']==color and result['count']==1;checks+=1
print(f'Ghost spectators dashboard: {checks} checks passed.')
