import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
messages = {
 'reconciliation queued': 'reconciliation queued',
 'redraw requested': 'redraw requested slot=FirstPrimaryWeapon accepted=True attempt=1',
 'owned firearm confirmed': 'owned firearm confirmed attempts=1',
 'recovery exhausted': 'recovery exhausted attempts=3',
 'recovery exception': 'recovery deferred: fixture',
 'no owned firearm': 'no owned firearm to restore'
}
lines = [('Debug', i, 'LOOT HANDS: fixture ' + text) for i, text in enumerate(messages.values())]
rows = {r['name']: r for r in parser.process_raid(lines)['validations.json']}
for name in messages:
    assert rows['Loot hands: ' + name]['count'] == 1, name
for name in ('recovery exhausted', 'recovery exception'):
    assert rows['Loot hands: ' + name]['status'] == 'amber', name
# The recovery service must also run without Ghost Mode, and pending hands must block sleep.
source = (root/'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
tick = source.index('LootHandsRecovery.Tick(liveAgents[i])')
assert source.index('if (!_enabled) return', tick) > tick
assert 'agent.GhostHandsResync || agent.LootHandsPending' in source
print('PASS 8 dashboard cases and 2 recovery scheduling contracts')
