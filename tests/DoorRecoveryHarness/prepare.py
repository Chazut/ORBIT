from pathlib import Path
root=Path(__file__).resolve().parents[2]
s=(root/'Orbit/Systems/MovementSystem.cs').read_text(encoding='utf-8-sig')
def method(signature):
    start=s.index(signature); end=s.index('{', start)+1; depth=1
    while depth:
        depth+=(s[end]=='{')-(s[end]=='}'); end+=1
    return s[start:end]
parts=[method(x) for x in ['    private bool OpenDoor(', '    public void CloseRecentDoorsBehindAgent(', '    private static float XzDistance(']]
(Path(__file__).parent/'Movement.Generated.cs').write_text('using System; using EFT; using EFT.Interactive; using Orbit.Entities; using UnityEngine; namespace Orbit.Systems; public partial class MovementSystem {\n'+'\n'.join(parts)+'\n}',encoding='utf-8')
# Verify the real per-frame pipeline gates island recovery as well as soft/hard recovery.
update=method('    public void Update(')
assert update.index('if (HoldForDoorRecovery(agent)) continue;') < update.index('ObserveAwakeRecovery(agent);')
assert update.index('if (HoldForDoorRecovery(agent)) continue;') < update.index('TryIdleIslandRescue(agent);')
awake=method('    private void UpdateMovement(')
assert awake.index('HandleDoors(agent)') < awake.index('HoldForDoorRecovery(agent)') < awake.index('_stuckRemediation.Update(agent)')
assert 'IgnoreInteractionCollision(' not in method('    private bool OpenDoor(')
assert 'doorLink.Open1, doorLink.Open2' in s, 'use the shut doorway threshold'
print('PASS 5 production pipeline/order/scope checks')
