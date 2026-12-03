from pathlib import Path

root = Path(__file__).resolve().parents[2]
source = (root / 'Orbit/Systems/WaypointSystem.cs').read_text(encoding='utf-8-sig')
source += '\n' + (root / 'Orbit/Systems/WaypointExfilSearch.cs').read_text(encoding='utf-8-sig')
signatures = [
    '    private bool SquadCanUseWaypoint(',
    '    private static bool HasBotUnreachableRequirement(',
    '    internal bool CanUseExfil(',
    '    private bool MatchesBotSpawnEntry(',
]
if '    private static bool IsPaidScavLands(' in source:
    signatures.append('    private static bool IsPaidScavLands(')

methods = []
for signature in signatures:
    start = source.index(signature)
    end = source.index('{', start) + 1
    depth = 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    methods.append(source[start:end])

Path(__file__).with_name('Eligibility.Generated.cs').write_text(
    'using System;using EFT;using EFT.Interactive;using Orbit.Entities;using Orbit.Navigation;\n'
    'namespace Orbit.Systems;public partial class WaypointSystem {\n'
    + '\n'.join(methods) + '\n}\n', encoding='utf-8')
