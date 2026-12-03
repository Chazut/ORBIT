import importlib.util
import subprocess
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('orbit_parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = parser
spec.loader.exec_module(parser)

def checks_for(body):
    records = [] if body is None else [('Info', 1234, body)]
    return {v['name']: v for v in parser.process_raid(records)['validations.json']}

base = 'GHOST HEARING: Squad(12) (Aggressive) heard a ghost fight 100m away (audible to 120m) and goes to look (chance 35%)'
name = 'Ghost hearing: individual simulated source'
assert checks_for(base + ' source=(0.0, 0.0, 0.0)')[name]['status'] == 'green'
assert checks_for(base + ' source=(0.0, 0.0, 0.0)')['Ghost hearing: investigates gunfire']['status'] == 'green'
assert checks_for(base)[name]['status'] == 'grey'
assert checks_for(base.replace('a ghost fight', 'real gunfire (4 shots)') + ' source=(0, 0, 0)')[name]['status'] == 'grey'
assert checks_for(None)[name]['status'] == 'grey'

native = base.replace('Squad(12) (Aggressive)', 'native group (Knight +2) (Goons)')
assert checks_for(native)['Ghost hearing: investigates gunfire']['status'] == 'green'
for category in ('Raiders', 'Rogues'):
    assert checks_for(native.replace('(Goons)', '('+category+')'))['Ghost hearing: investigates gunfire']['status'] == 'green'
for label, line, status in [
    ('Ghost hearing: native detour ended', 'GHOST HEARING: Knight native investigation ended: search complete; original behaviour resumes', 'green'),
    ('Ghost hearing: native source unreachable', 'GHOST HEARING: native group (Knight) (Goons) could not investigate source=(0,0,0); native route retained', 'green'),
    ('Ghost hearing: native bridge unavailable', 'GHOST HEARING: category unavailable: test failure', 'amber'),
    ('Ghost hearing: native bridge unavailable', 'GHOST HEARING: native investigation unavailable: test failure', 'amber'),
    ('Ghost hearing: native bridge unavailable', 'NATIVE GHOST: Test fallback to awake: hearing route restore failed: test', 'amber'),
]:
    assert checks_for(line)[label]['status'] == status
    assert checks_for(None)[label]['status'] == 'grey'

current = (root / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
before = subprocess.check_output(['git', 'show', '1126368:Orbit/Systems/DormancySystem.cs'], cwd=root).decode('utf-8-sig')
def without_hearing_logs(text):
    start = text.index('        if (_hearingEnabled)')
    end = text.index('        _scopedWakeMax =', start)
    return text[:start] + text[end:]
assert without_hearing_logs(current) == without_hearing_logs(before), 'Wake, fights and audio outside hearing logs must remain identical'
for label, line in [
    ('Ghost hearing: configured ranges', 'Ghost hearing ranges: players=350/120m vanilla=200/80m factions=350/120m (unsuppressed/suppressed)'),
    ('Ghost hearing: configured investigation rules', 'Ghost hearing rules: minShots=4 cooldown=150s memory=45s cluster=60m'),
]:
    assert checks_for(line)[label]['status'] == 'green'
    assert checks_for(None)[label]['status'] == 'grey'
client=(root/'Orbit/Helpers/ServerConfig.cs').read_text(encoding='utf-8-sig')
server=(root/'Orbit.Server/Config/OrbitServerConfig.cs').read_text(encoding='utf-8-sig')
ui=(root/'Orbit.Server/Web/Pages/GhostMode.razor').read_text(encoding='utf-8-sig')
settings=re.findall(r'\[JsonProperty\("(ghost_hearing_\w+_pct)"\)\] public int (\w+) = (\d+);',client)
assert len(settings)==18
for key, prop, default in settings:
    snake=re.sub(r'(?<!^)([A-Z])',r'_\1',prop).lower()
    assert snake==key, (prop,key)
    assert re.search(r'public int '+prop+r' \{ get; set; \} = '+default+r';',server),prop
    assert '@bind-Value="Cfg.GhostMode.'+prop+'"' in ui,prop
    assert 'Cfg.GhostMode.'+prop+' = d.'+prop+';' in ui,prop
controls = re.findall(r'\[JsonProperty\("(ghost_hearing_\w+)"\)\] public (float|int) (\w+) = (\d+)(f?);', client)
assert len(controls)==28
for key, type_, prop, default, suffix in controls:
    assert re.sub(r'(?<!^)([A-Z])',r'_\1',prop).lower()==key
    assert re.search(r'public '+type_+' '+prop+r' \{ get; set; \} = '+default+suffix+r';',server),prop
    assert '@bind-Value="Cfg.GhostMode.'+prop+'"' in ui,prop
    assert 'Cfg.GhostMode.'+prop+' = d.'+prop+';' in ui,prop
assert 'GhostHearingOtherVanillaPct' not in client+server+ui
assert 'GhostHearingUntarHuntersPct' not in client+server+ui
assert 'GhostHearingRuafHuntersPct' not in client+server+ui
print('PASS: hearing dashboard (including no false success when absent), unchanged wake/combat/audio, and 28 client/server/UI configuration contracts.')
