import importlib.util
from pathlib import Path

root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('parser', root/'dashboard/parse_log.py')
p = importlib.util.module_from_spec(spec)
spec.loader.exec_module(p)
def evaluate(bodies):
    records = [('Info', i, body) for i, body in enumerate(bodies)]
    return {v['name']: v for v in p.process_raid(records)['validations.json']}

old = 'Agent(Id: 5, BsgId: 10, Name: Blahaj Enjoyer) LootContainerAction: Waypoint(662, LooseLoot, badge) is an empty loose-item object (badge), already picked up. Dropping the waypoint'
new = 'LOOT RECOVERY: Agent(Id: 5, BsgId: 10, Name: Blahaj Enjoyer) retired missing target Waypoint(662, LooseLoot, badge), released claim and assignment'
checks=0
for sample in [old,new]:
    result=evaluate([sample]*5)['Loose loot: repeated missing target']
    assert result['status']=='red' and result['count']==5;checks+=1
    assert evaluate([sample])['Loose loot: repeated missing target']['status']=='grey';checks+=1
    distinct=[sample.replace('Id: 5,', f'Id: {i},') for i in range(8)]
    assert evaluate(distinct)['Loose loot: repeated missing target']['status']=='grey';checks+=1
    distinct=[sample.replace('Waypoint(662,', f'Waypoint({i},') for i in range(8)]
    assert evaluate(distinct)['Loose loot: repeated missing target']['status']=='grey';checks+=1
assert evaluate([new])['Loose loot: stale assignment retired']['status']=='green';checks+=1
assert evaluate(['LOOT RECOVERY: denied claim on removed waypoint 662 for agent 5'])['Loose loot: removed claim denied']['status']=='green';checks+=1
strategy=(root/'Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs').read_text(encoding='utf-8-sig')
assert strategy.index('LooseLootRecovery.PrepareSquad(squad, waypointSystem)') < strategy.index('var finishedCount = UpdateAgents(squad,');checks+=1
print(f'Dashboard and dispatch integration: {checks} checks passed.')
for name,line in [
    ('Loot exit: nearby collection started','LOOT EXIT SWEEP: Agent(Id: 3) collecting nearby valuables before loot threshold, radius=10m budget=45s'),
    ('Loot exit: valuable assigned','LOOT EXIT SWEEP: Agent(Id: 3) target=Waypoint(1915, LooseLoot, injector) attempt=1/6 left=45s'),
    ('Loot exit: collection ended','LOOT EXIT SWEEP: Agent(Id: 3) finished (no accessible valuable with inventory space); departure resumes'),
]:
    assert evaluate([line])[name]['status']=='green';checks+=1
assert strategy.index('RaidTimeExtraction.Check(squad);')<strategy.index('if (TryContinueLootExtractSweep(squad))');checks+=1
assert strategy.index('if (TryContinueLootExtractSweep(squad))')<strategy.index('// Extract interrupt:');checks+=1
print(f'Dashboard including marked-room collection: {checks} checks passed.')

assert evaluate(["LOOT TARGET LOST: Agent(Id: 1) active loot target cleared; session released"])["Loot: active target cleared"]["status"]=="green"
