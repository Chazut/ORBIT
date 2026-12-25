from pathlib import Path
import re
root = Path(__file__).resolve().parents[2]
harness = Path(__file__).resolve().parent
source = (root / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
def method(name):
    match = re.search(r'^    (?:private|public) (?:static )?[^\n=]+?\b' + name + r'\([^\n]*\)\s*\n    \{', source, re.M)
    assert match, name
    start = source.index('{', match.start())
    depth, end = 1, start + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[match.start():end]
header = 'using EFT; using Orbit.Brain; using Orbit.Entities; using Orbit.Helpers; using UnityEngine;\nnamespace Orbit.Systems; public partial class DormancySystem {\n'
for filename, names in {
    'CanSleep.Generated.cs': ['CanSleep', 'IsSquadDormant', 'SquadDormantCount', 'SquadAwakeStandardCount', 'SleepSquad'],
    'AnyAwake.Generated.cs': ['AnyAwakeBotNear', 'FindAwakeBotNear'],
    'Lifecycle.Generated.cs': ['ScanWorld', 'IsDefaultDormant', 'CollectVanillaGroups', 'CanVanillaSleep',
        'WakeReason', 'VanillaWakeReason', 'WakeSquad', 'WakeVanillaGroup', 'WakeVanillaBot', 'WakeVanillaBotWithReason',
        'SleepVanillaGroup', 'UpdateVanilla', 'UpdateWakePreferred', 'IsMemberBot', 'IsCandidateBot',
        'AnyRemainingAwakeBotNear', 'RecordWake', 'OnAgentRemoved', 'OnVanillaRemoved'],
}.items():
    (harness / filename).write_text(header + '\n'.join(method(name) for name in names) + '\n}\n', encoding='utf-8')
helpers = (root / 'tests/NativeGhostHarness/SniperTypePolicy.Generated.cs').read_text(encoding='utf-8-sig')
(harness / 'TypeHelpers.Generated.cs').write_text('using EFT;\nnamespace Orbit.Helpers;\n' + helpers[helpers.index('internal static class BotTypeUtils'):], encoding='utf-8')
types = (root / 'Orbit/Helpers/BotTypeUtils.cs').read_text(encoding='utf-8-sig')
if 'IsBlackDivision(' in types:
    groups = [re.search(r'public static bool ' + key + r'\(this WildSpawnType [^;]*;', types).group() for key in ('IsBlackDivision', 'IsRuaf')]
    target = harness / 'TypeHelpers.Generated.cs'
    target.write_text(target.read_text(encoding='utf-8').replace('class BotTypeUtils {', 'class BotTypeUtils {\n    ' + '\n    '.join(groups)), encoding='utf-8')
