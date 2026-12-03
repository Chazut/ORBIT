import importlib.util
from pathlib import Path
root=Path(__file__).resolve().parents[2]
source=(root/'Orbit/Plugin.cs').read_text(encoding='utf-8-sig')
assert 'OrbitBrainLayer.SetVanillaRaiderExclusion(ServerConfig.Factions.VanillaRaiders);' in source
assert 'OrbitBrainLayer.SetVanillaRogueExclusion(ServerConfig.Factions.VanillaRogues);' in source
assert 'brains.Add(nameof(BsgBrain.ExUsec));' in source
assert source.index('BrainManager.RemoveLayer("LootPatrol"') < source.index('brains.Add(nameof(BsgBrain.ExUsec));')
checks=4
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
label='Faction control: separate raider and rogue settings'
def result(lines):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(lines)])['validations.json']}[label]
assert result([])['status']=='grey';checks+=1
for raiders in ['native','ORBIT']:
    for rogues in ['native','ORBIT']:
        v=result([f'FACTION CONTROL: raiders={raiders} rogues={rogues}'])
        assert v['status']=='green' and v['count']==1;checks+=1
print(f'Faction startup wiring and dashboard: {checks} checks passed.')
