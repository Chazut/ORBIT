import os
from pathlib import Path

root = Path(__file__).parent
repo = root.parents[1]
source = (repo / 'Orbit/Systems/DormancySystem.Hearing.cs').read_text(encoding='utf-8-sig')
api = (repo / 'Orbit/Api/OrbitTelemetry.cs').read_text(encoding='utf-8-sig')
rr = (Path(os.environ['RAID_REVIEW_SOURCE']) / 'Client')
integration = (rr / 'integrations/Orbit.cs').read_text(encoding='utf-8-sig')
tracking = (rr / 'models/Tracking.cs').read_text(encoding='utf-8-sig')

def block(text, marker):
    start = text.index(marker)
    end = text.index('{', start) + 1
    depth = 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}')
        end += 1
    return text[start:end]

constants = source[source.index('    private const float NoiseMinDistance'):source.index('    private readonly struct NoiseSource')]
markers = ['private readonly struct NoiseSource', 'private sealed class NoiseEvent', 'private void RegisterNoise(',
    'private void RegisterFightNoise(', 'private void AddFightNoiseSources(', 'private void AddFightNoiseSource(',
    'private (float Loud, float Suppressed) HearingRanges(', 'private static float ClampHearingRange(',
    'private static float ClampHearingSetting(',
    'internal Api.OrbitGhostHearingState GetGhostHearingState(',
    'private static bool TryGetNoiseSource(', 'private float NoiseCuriosity(', 'private void PollGhostHearing(',
    'private static void RecordGhostHearing(', 'private GhostHearingCategory HearingCategory(',
    'private float CategoryCuriosity(', 'private static bool SquadMadeNoise(',
    'private bool NativeHearingGroup(', 'private void PruneNativeNoiseReactions(',
    'private void PollNativeGhostHearing(', 'private static void RecordNativeHearing(',
    'internal Api.OrbitGhostHearingState GetNativeGhostHearingState(']
body = '\n'.join(block(source, marker) for marker in markers)
helpers = '''
    private readonly List<NoiseEvent> _noises = new();
    private int _nextNoiseId, _windowNoiseReactions;
    private float _nextNoisePollAt;
    public bool _hearingEnabled = true;
    public bool GhostMovementEnabled = true;
    public Orbit.Server.Config.GhostModeConfig _cfg = new();
    private readonly Dictionary<object, float> _nativeNoiseReactionAt = new();
    private readonly List<object> _expiredNoiseGroups = new();
    public readonly Dictionary<object, List<EFT.BotOwner>> _vanillaGroups = new();
    public readonly HashSet<EFT.BotOwner> _vanillaDormant = new();
    public NativeGhostSystem _nativeGhosts = new();
    private string HearingLabel(Squad s) => HearingCategory(s).ToString();
    private readonly float _hearingVeryAggressive=.85f, _hearingAggressive=.6f, _hearingAverage=.3f;
    private readonly float _hearingCautious=.08f, _hearingTimmy=.03f, _hearingPlayerScav=.2f;
    private readonly Dictionary<string, WeaponSoundPlayer> _weapons = new();
    private int _weaponLookups;
    void HookGunfire() { }
    static bool IsSquadDormant(Squad s) => s.Dormant;
    WeaponSoundPlayer WeaponSoundFromProfile(string id) { _weaponLookups++; return _weapons.TryGetValue(id, out var s) ? s : null; }
    public void Weapon(Player p, bool suppressed) => _weapons[p.ProfileId] = new() { IsSilenced=suppressed };
    public void Noise(Vector3 p,float range,bool simulated,int shots=1,int source=-1,string profile=null) {
        for(int i=0;i<shots;i++) RegisterNoise(p,range==120,Time.time,simulated,source,-1,profile);
    }
    public void Fight(GhostUnit a, GhostUnit b, float duration=10) => RegisterFightNoise(a,b,duration);
    public void Tick(params Squad[] squads) => PollGhostHearing(new List<Squad>(squads));
    public int Count => _noises.Count;
    public int Lookups => _weaponLookups;
    public (bool Found, Vector3 Position, float Range, float Distance) Select(Vector3 p) {
        var found=TryGetNoiseSource(_noises[0], p, HearingRanges(GhostHearingCategory.Pmc), out var source, out var range, out var distance);
        return (found,source,range,distance);
    }
'''
(root / 'Hearing.Generated.cs').write_text('using System.Collections.Generic; using EFT; using UnityEngine; using Random=UnityEngine.Random;\nnamespace Orbit.Systems {public class Hearing {\n' + constants + body + helpers + '\n}}', encoding='utf-8')
# Isolate the production gating expression along with the hearing loop.
policy = (repo/'Orbit/Systems/GhostNoiseInvestigation.cs').read_text(encoding='utf-8-sig')
start = policy.index('    internal static bool Committed(')
with (root/'Hearing.Generated.cs').open('a', encoding='utf-8') as out:
    out.write('namespace Orbit.Systems { internal static class GhostNoiseInvestigation {\n'+policy[start:policy.index(';',start)+1]+'\n}}')
queues = api[api.index('    private static readonly List<OrbitGhostFight>'):api.index('    /// <summary>\n    /// Resolve a bot')]
(root / 'Api.Generated.cs').write_text('using System.Collections.Generic;\nnamespace Orbit.Api { public static class OrbitTelemetry {\n' + queues + '\n}\n' + block(api,'public class OrbitGhostFight') + '\n' + block(api,'public class OrbitGhostHearing') + '\n' + block(api,'public class OrbitGhostHearingState') + '\n}', encoding='utf-8')
client = 'private static bool _hearingApiMissing;\n' + block(integration, '        public static System.Collections.Generic.List<TrackingOrbitGhostHearing> GetGhostHearing(') + '\n' + block(integration, '        private static System.Collections.Generic.List<TrackingOrbitGhostHearing> GetGhostHearingInner(')
(root / 'Client.Generated.cs').write_text('using Orbit.Api; namespace RAID_REVIEW {public class Orbit_Integration {\n' + client + '\n}\n' + block(tracking,'    public class TrackingOrbitGhostHearing') + '\n}', encoding='utf-8')
print('Extracted current production hearing, telemetry queue and RR conversion.')
