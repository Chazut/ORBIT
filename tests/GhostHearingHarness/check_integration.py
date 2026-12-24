import importlib.util
import os
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
dashboard = Path(os.environ.get('ORBIT_DASHBOARD_SOURCE', root / 'dashboard'))
sys.path.insert(0, str(dashboard))
spec = importlib.util.spec_from_file_location('orbit_parser', dashboard / 'parse_log.py')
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
# Verify the diagnostic block itself. Movement and combat evolve independently.
block = re.search(r'if \(_hearingEnabled\)\s*\{([^{}]*(?:(?:\{[^{}]*\})[^{}]*)*)\n        \}', current)
assert block, 'missing hearing diagnostic block'
statements = [line.strip() for line in block[1].splitlines() if line.strip()]
assert [line.split('(')[0] for line in statements] == [
    'Log.Always', 'var players = HearingRanges', 'var vanilla = HearingRanges',
    'var factions = HearingRanges', 'Log.Always', 'Log.Always',
], 'hearing diagnostics should only read ranges and write logs'
for label, line in [
    ('Ghost hearing: configured ranges', 'Ghost hearing ranges: players=350/120m vanilla=200/80m factions=350/120m (unsuppressed/suppressed)'),
    ('Ghost hearing: configured investigation rules', 'Ghost hearing rules: minShots=4 cooldown=150s memory=45s cluster=60m'),
]:
    assert checks_for(line)[label]['status'] == 'green'
    assert checks_for(None)[label]['status'] == 'grey'
client=(root/'Orbit/Helpers/ServerConfig.cs').read_text(encoding='utf-8-sig')
server=(root/'Orbit.Server/Config/OrbitServerConfig.cs').read_text(encoding='utf-8-sig')
ui=(root/'Orbit.Server/Web/Pages/GhostMode.razor').read_text(encoding='utf-8-sig')
controls = re.findall(r'\[JsonInclude, JsonPropertyName\("(ghost_hearing_\w+)"\)\] public (float|int) (\w+) = (\d+)(f?);', client)
assert len(controls) == 29 and sum(k.endswith('_pct') for k,*_ in controls) == 19
legacy = {
    'GhostHearingFactionsRange': '350f',
    'GhostHearingFactionsSuppressedRange': '120f',
    'GhostHearingUntarRuafHuntersPct': '50',
    'GhostHearingRoguesVsRaidersPct': '50',
    'GhostHearingArmyOfTwoPct': '75',
    'GhostHearingIsbPct': '75',
}
assert legacy.keys() <= {p for _,_,p,_,_ in controls}
shared = set()
for key, type_, prop, default, suffix in controls:
    assert re.sub(r'(?<!^)([A-Z])',r'_\1',prop).lower() == key
    if prop in legacy:
        assert default + suffix == legacy[prop] and prop not in server + ui, prop
        continue
    shared.add(prop)
    assert re.search(r'public '+type_+' '+prop+r' \{ get; set; \} = '+default+suffix+r';',server),prop
    assert '@bind-Value="Cfg.GhostMode.'+prop+'"' in ui,prop
    assert 'Cfg.GhostMode.'+prop+' = d.'+prop+';' in ui,prop
assert shared == set(re.findall(r'public (?:int|float) (GhostHearing\w+) \{ get; set; \}', server))
assert {'GhostHearingBlackDivisionPct', 'GhostHearingRuafPct'} <= shared
assert 'GhostHearingOtherVanillaPct' not in client+server+ui
assert 'GhostHearingUntarHuntersPct' not in client+server+ui
assert 'GhostHearingRuafHuntersPct' not in client+server+ui
print('PASS: hearing dashboard (including no false success when absent), side-effect-free hearing diagnostics, 23 client/server/UI controls and 6 client-only legacy fields.')
