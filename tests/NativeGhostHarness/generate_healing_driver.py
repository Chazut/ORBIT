from pathlib import Path

here = Path(__file__).resolve().parent
source = (here.parents[1] / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf8')

def method(signature):
    start = source.index(signature)
    brace = source.index('{', start)
    depth = 1
    end = brace + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]

header = '''// Generated verbatim production methods with engine-boundary state doubles.
using EFT;
using UnityEngine;
using Random = GhostHealingRandom;

internal sealed class GhostHealingDriver
{
    private sealed class Agent
    {
        public BotOwner Bot = new();
        public Player Player => Bot.GetPlayer;
        public bool IsDormant = true;
        public float DormantHpBaseline, LastPollHp, LastHpDropTime;
    }
    private sealed class GhostUnit
    {
        public List<Agent> Agents = new();
        public List<BotOwner> VanillaBots = new();
    }
    private readonly NativeGhostSystem _nativeGhosts;
    private readonly HashSet<BotOwner> _vanillaDormant = new();
    private readonly Dictionary<BotOwner,float> _vanillaHpBaseline = new(), _vanillaLastHp = new(), _vanillaHpDropAt = new();
    private readonly List<Agent> _dormantAgents = new();
    internal GhostHealingDriver(NativeGhostSystem system, params BotOwner[] bots)
    { _nativeGhosts = system; foreach(var bot in bots) _vanillaDormant.Add(bot); }
    // This fixture isolates attrition and recovery after an eligible attacker has been selected.
    private static bool HasEligibleAttacker(GhostUnit opposing, GhostUnit targets, BotOwner target) => opposing.VanillaBots.Count > 0;
    internal void Wound(float damage) => ApplyFightAttrition(new GhostUnit { VanillaBots=_vanillaDormant.ToList() },
        new GhostUnit { VanillaBots={ new BotOwner() } }, 1, damage);
    internal void Poll() => HealDormantWounded();
    internal float Baseline(BotOwner bot) => _vanillaHpBaseline[bot];
'''
chunks = [header]
for name in ['PollIntervalSeconds', 'GhostHealDelaySeconds', 'GhostHealPerSecond']:
    start = source.index('private const float ' + name)
    chunks.append(source[start:source.index(';', start)+1])
for name in ['AttritionParts', 'HealableParts']:
    start = source.index('private static readonly EBodyPart[] '+name)
    chunks.append(source[start:source.index(';', start)+1])
for signature in ['private void ApplyFightAttrition(', 'private static bool WoundSurvivor(',
                  'private void HealDormantWounded(', 'private static bool HealWeakestPart(',
                  'private static float VanillaHp(', 'private static float TotalHp(']:
    chunks.append(method(signature))
chunks.append('}')
(here/'GhostHealingDriver.Generated.cs').write_text('\n'.join(chunks), encoding='utf8')
print('Generated driver from six production wound/healing methods and their constants.')
