from pathlib import Path
root = Path(__file__).resolve().parents[2]
source = (root / 'Orbit/Brain/OrbitBrainLayer.cs').read_text(encoding='utf-8-sig')

def method(marker):
    a = source.index(marker)
    b = source.index('{', a) + 1
    depth = 1
    while depth:
        depth += (source[b] == '{') - (source[b] == '}')
        b += 1
    return source[a:b]

# Execute production lifecycle + gates with engine doubles, without the unrelated role catalogue/debug UI.
fields = source[source.index('    private const string LayerName'):source.index('    // Substrings')]
code = '''using System; using Comfort.Common; using EFT; using UnityEngine; using Orbit.Core;
using Orbit.Entities; using DrakiaXYZ.BigBrain.Brains;
namespace Orbit.Brain;
public class IdleAction { }
public class OrbitBrainLayer : CustomLayer {
'''+fields+'''
private const bool _vanillaScavs = false;
private static bool IsExcludedRole(BotOwner bot) => bot.ExcludedRole;
'''
if '    private static bool IsCombatLayer(' in source:
    code += method('    public static bool InCombatLayer(') + '\n'
    code += method('    private static bool IsCombatLayer(') + '\n'
for marker in ('    public OrbitBrainLayer(', '    private void AttachAgent(', '    private void OnDead(',
               '    private void OnLayerChanged(', '    public override bool IsActive()'):
    code += method(marker) + '\n'
code += '}\n'
# Keep the production medical gate, including both branches in standalone builds.
care = (root / 'Orbit/Brain/PatrolMedicalCare.cs').read_text(encoding='utf-8-sig')
start = care.index('    internal static bool HasMedicalHands(')
end = care.index('\n\n', start)
code += 'internal static class PatrolMedicalCare {\n' + care[start:end] + '\n}\n'
(Path(__file__).parent / 'Brain.Generated.cs').write_text(code, encoding='utf-8')
print('Prepared current production brain lifecycle and control gates.')

# Execute the production group admission guards, stopping before geometry/engine queries.
source = (root / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
guards = "using Orbit.Entities; using Orbit.Systems; namespace Orbit.Tests; internal static class SleepGuards {\n"
guards += "private static bool IsWaking(Squad squad) => false; internal static int Sleeps;\n"
guards += """
    internal static readonly Dictionary<object, bool> _sleepChecks = new();
    internal static readonly SleepConfig _cfg = new();
    internal sealed class SleepConfig { public int MaxAwakeBots; }
    private static bool AllowsGhost(EFT.BotOwner bot) => true;
    private static void UpdateHpTracking(Squad squad) { }
"""
for marker in ('    private static bool IsSquadDormant(', '    private static int SquadDormantCount('):
    guards += method(marker).replace('private static', 'internal static') + '\n'
prefix = method('    private bool CanSleep(').split('        // Distance gate first:')[0]
guards += prefix.replace('private bool', 'internal static bool') + 'return true; }\n'
prefix = method('    private void SleepSquad(').split('        using var timing')[0]
guards += prefix.replace('private void', 'internal static void') + 'Sleeps++; }\n'
prefix = method('    private GhostWakeReason? WakeReason(').split('        GhostWakeReason? reason = null;')[0]
guards += prefix.replace('private GhostWakeReason?', 'internal static GhostWakeReason?') + 'return null; }\n}'
(Path(__file__).parent / 'SleepGuards.Generated.cs').write_text(guards, encoding='utf-8')
print('Prepared production squad sleep and wake policy guards.')
