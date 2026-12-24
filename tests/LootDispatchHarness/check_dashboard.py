import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root/'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root/'dashboard/parse_log.py')
p = importlib.util.module_from_spec(spec)
spec.loader.exec_module(p)

def evaluate(bodies):
    records = [('Info', i, body) for i, body in enumerate(bodies)]
    return {v['name']: v for v in p.process_raid(records)['validations.json']}

label = 'LootValue local exhaustion recheck'
sample = 'Squad(id: 3) local loot exhausted: 2 without a target, 1 finished; re-evaluating Waypoint(335, LooseLoot, ammo)'
assert evaluate([])[label]['status'] == 'grey'
result = evaluate([sample])[label]
assert result['status'] == 'green' and result['count'] == 1
assert evaluate([sample, sample])[label]['count'] == 2
assert evaluate(['Squad(id: 3) wait timer ran out, requesting new assignment'])[label]['status'] == 'grey'
strategy = (root/'Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs').read_text(encoding='utf-8-sig')
assert strategy.index('LooseLootRecovery.PrepareSquad(squad, waypointSystem)') < strategy.index('var finishedCount = UpdateAgents(squad,')
assert strategy.index('TryAdvanceExhaustedLoot(squad,') < strategy.index('if (finishedCount == squad.Size)')
print('Loot exhaustion dashboard and integration: 6 checks passed.')

label = 'Stalled objective released for re-dispatch'
sample = 'Agent(Id: 7, BsgId: 14, Name: Valera Nasvay) stuck en-route to Waypoint(787, ContainerLoot, PC_block_01_lootable) for 30s without advancing: blacklisted for Squad(id: 7); cleared agent + matching squad target to force re-dispatch'
assert evaluate([])[label]['status'] == 'grey'
assert evaluate([sample])[label]['status'] == 'green'
assert evaluate([sample, sample])[label]['count'] == 2
assert evaluate(['stuck en-route to PC, blacklisted for squad, rerouting'])[label]['status'] == 'grey'
assert evaluate(['stalled en-route to exfil, registering arrival strike'])[label]['status'] == 'grey'
print('Stalled objective dashboard: 5 checks passed.')

for label, sample in [
    ('Shared objective suspended for solo extraction', 'Squad(id: 3) shared objective suspended: all members extracting solo'),
    ('Shared objective resumed after solo extraction', 'Squad(id: 3) shared objective resumed: member returned'),
]:
    assert evaluate([])[label]['status'] == 'grey'
    result = evaluate([sample])[label]
    assert result['status'] == 'green' and result['count'] == 1
    assert evaluate([sample, sample])[label]['count'] == 2
    assert evaluate(['Squad(id: 3) corpse-stuck watchdog: blacklisting old target'])[label]['status'] == 'grey'
print('Solo extraction suspension dashboard: 8 checks passed.')
