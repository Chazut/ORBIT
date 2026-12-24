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

def method(source, signature):
    start = source.index(signature)
    end = source.index('{', start) + 1
    depth = 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]

methods = [method(source, signature) for signature in signatures]
bot_types = (root / 'Orbit/Helpers/BotTypeUtils.cs').read_text(encoding='utf-8-sig')
keyed = (root / 'Orbit/Navigation/KeyedExfilAccess.cs').read_text(encoding='utf-8-sig')
keyed_methods = keyed[keyed.index('    internal const float FactoryChance'):keyed.index('    internal static bool Applies(')]
keyed_methods += keyed[keyed.index('    internal static bool Available('):keyed.index('    // A closed gate')]

Path(__file__).with_name('Eligibility.Generated.cs').write_text(
    'using System;using System.Collections.Generic;using EFT;using EFT.Interactive;using Orbit.Entities;using Orbit.Navigation;\n'
    'namespace Orbit.Systems;public partial class WaypointSystem {\n'
    + '\n'.join(methods) + '\n}\n'
    + 'internal static class BotTypeUtils {\n' + method(bot_types, '    public static bool IsScavSide(') + '\n}\n'
    + 'internal static class KeyedExfilAccess {\n' + keyed_methods + '\n}\n', encoding='utf-8')
