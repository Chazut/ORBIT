from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
path = Path(sys.argv[1]) if len(sys.argv) > 1 else root / 'Orbit/Brain/OrbitBrainLayer.cs'
source = path.read_text(encoding='utf-8-sig')
start = source.index('    private void OnLayerChanged(')
end = source.index('{', start) + 1
depth = 1
while depth:
    depth += (source[end] == '{') - (source[end] == '}')
    end += 1
combat = priority = ''
if '    private static bool IsCombatLayer(' in source:
    combat = source[source.index('    private static bool IsCombatLayer('):]
    combat = combat[:combat.index('\n    }')+6]
    priority = next(line for line in source.splitlines() if 'const int NativeCombatPriority' in line)
header = '''using UnityEngine;using Orbit.Systems;using EFT;
public enum BotLogicDecision { Idle }
public class AICoreLayer<T>(string name) { public int Priority=20; public string Name()=>name; }
namespace Orbit.Brain {
internal static class Plugin { internal static bool SainLoaded=true; }
internal class HandoffAgent {
 public float PostCombatHoldUntil;
 public HandoffPatrol BirdEyePatrol => null;
 public bool IsActive=true,IsDormant=false;public EFT.BotOwner Bot=new();public UnityEngine.Vector3 Position=>Bot.GetPlayer.Position;
 public HandoffStuck Stuck=new(); public HandoffCare PatrolCare=new();
}
internal class HandoffPatrol { public void SetOrbitActive(bool active) {} }
internal class HandoffCare { public int Releases; public void Release() => Releases++; }
internal class HandoffStuck { public OrbitMovementRecovery Recovery=new(); }
internal class OrbitBrainLayer(HandoffAgent agent) {
 private EFT.BotOwner BotOwner => agent.Bot;
 private readonly HandoffOwnership _orbit = new();
 private readonly object _restoreControl = new();
 private readonly HandoffBrain _brain = agent.Bot.Brain.BaseBrain;
 private readonly NativeDangerGrace _nativeDangerGrace = new();
 private bool _nativeDangerLayer;
 private HandoffAgent _agent=agent;private bool _sainCombatActive;private float _sainCombatEndedAt,_nextHandoffWarningAt;
 internal const string LayerName="OrbitBrainLayer",SainCombatLayerName="SAIN : Combat Layer";
 internal void Handoff(string name=SainCombatLayerName)=>OnLayerChanged(new(name));
'''
(Path(__file__).parent/'Handoff.Generated.cs').write_text(header+priority+'\n'+combat+'\n'+source[start:end]+'\n}}\n',encoding='utf-8')
print('Prepared real OnLayerChanged from', path)
