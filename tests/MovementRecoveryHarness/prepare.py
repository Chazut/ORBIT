from pathlib import Path
root=Path(__file__).resolve().parents[2]
source=(root/'Orbit/Systems/MovementSystem.cs').read_text(encoding='utf-8-sig')
import sys
if '--source' in sys.argv: source=Path(sys.argv[sys.argv.index('--source')+1]).read_text(encoding='utf-8-sig')
start=source.index('    private void TryReturnToValidatedAnchor(')
end=source.index('{',start)+1
depth=1
while depth:
    depth+=(source[end]=='{')-(source[end]=='}');end+=1
end=source.index('    private bool RescueTeleportToConnectedPoint(',end)
(Path(__file__).parent/'Return.Generated.cs').write_text('using Orbit.Entities; using UnityEngine;\nnamespace Orbit.Systems; public partial class MovementSystem {\n'+source[start:end]+'\n}',encoding='utf-8')

import subprocess,sys
baseline='--baseline-idle' in sys.argv
head=subprocess.check_output(['git','show','HEAD:Orbit/Systems/MovementSystem.cs'],cwd=root).decode('utf-8-sig') if baseline else source
def extract(text,signature):
    start=text.index(signature)
    # AssignPath has a different signature for each target, with one shared body.
    if signature == '    private static void AssignPath(' and text[:start].endswith('#if SPT5\n'):
        start -= len('#if SPT5\n')
    arrow=text.find('=>',start)
    if signature in ['    private bool IsPathComplete(', '    private bool IsPathCompleteForAgent('] and arrow!=-1 and arrow<text.index('{',start):return text[start:text.index(';',start)+1]
    end=text.index('{',start)+1;depth=1
    while depth:
        depth+=(text[end]=='{')-(text[end]=='}');end+=1
    return text[start:end]
parts=[extract(head,'    private void TryIdleIslandRescue(')]
(Path(__file__).parent/'Soft.Generated.cs').write_text('using Orbit.Entities;using UnityEngine;namespace Orbit.Systems;public partial class MovementSystem {\n'+extract(source,'    private class SoftStuckRemediation(')+'\ninternal static void SoftTick(Agent agent)=>new SoftStuckRemediation(new MovementSystem(),.2f).Update(agent);\n}',encoding='utf-8')
for signature in ['    private bool TryLocalRescuePoint(', '    private bool IsRescueDestinationHidden(', '    internal void ResumeGroundPlacement(', '    private void ResetAfterRescue(', '    private void ResumeAfterRescue(', '    private bool CompleteLocalRescue(', '    private bool RescueTeleportToConnectedPoint(', '    private bool RescueTeleportNearSquadmate(']:
    parts.append(extract(source,signature))
(Path(__file__).parent/'Idle.Generated.cs').write_text('using Orbit.Entities;using Orbit.Helpers;using Orbit.Navigation;using UnityEngine;using UnityEngine.AI;namespace Orbit.Systems;public partial class MovementSystem {\n'+'\n'.join(parts)+'\n}',encoding='utf-8')

(Path(__file__).parent/'Hard.Generated.cs').write_text('using Orbit.Entities;using Orbit.Helpers;using Orbit.Navigation;using UnityEngine;namespace Orbit.Systems;public partial class MovementSystem { internal class HardStuckRemediation(MovementSystem movementSystem,List<EFT.Player> humanPlayers) {\n'+extract(source,'        private void AttemptTeleport(')+'\nprivate static void ReportRescueLoop(Agent a,int count){} internal void Attempt(Agent a)=>AttemptTeleport(a); }}',encoding='utf-8')

signatures=['    private void ProcessMoveJobs(', '    public void MoveToByPath(', '    public static void ResetGait(', '    private void ScheduleMoveJob(', '    private static void ResetPath(', '    private static void AssignPath(', '    private static void StartMovement(', '    private bool TryFindReachableWaypoint(', '    private bool IsClearOfPlayersAndBots(', '    private void TrySpawnIslandRescue(', '    private void RefreshSquadAfterIslandRescue(', '    private bool IsPathComplete(']
signatures.extend(['    private bool IsPathCompleteForAgent(', '    private void TrackGhostPathInvalid('])
carve=(root/'Orbit/Systems/MovementSystem.GhostDoorCarve.cs').read_text(encoding='utf-8-sig')
source += '\n'+carve
signatures.extend(['    private bool OriginReachesFarWaypoint(', '    private void NearestWaypointPositions('])
if '    private bool ContinueSpawnEscape(' in source: signatures.append('    private bool ContinueSpawnEscape(')
(Path(__file__).parent/'Navigation.Generated.cs').write_text('using Orbit.Entities;using Orbit.Helpers;using Orbit.Navigation;using UnityEngine;using UnityEngine.AI;namespace Orbit.Systems;public partial class MovementSystem {\n'+'\n'.join(extract(source,s) for s in signatures)+'\n}',encoding='utf-8')

(Path(__file__).parent/'Awake.Generated.cs').write_text('using Orbit.Navigation;using Orbit.Entities;using Orbit.Helpers;using UnityEngine;using UnityEngine.AI;namespace Orbit.Systems;public partial class MovementSystem {\n'+'\n'.join(extract(source,s) for s in ['    private void UpdateMovement(', '    private static void HoldForDoorInteraction(', '    private static Vector2 CalcMoveDirection(', '    private void MoveRetry(', '    private void RetryShortPath(', '    private static void FailStalledRoute('])+'\n}',encoding='utf-8')

def historical(revision, file):
    return subprocess.check_output(['git', 'show', revision+':Orbit/Systems/'+file], cwd=root).decode('utf-8-sig')

old_sprint = historical('53af373^', 'SprintControl.cs')
out_dir = Path(__file__).parent
(out_dir/'BaselineSprint.Generated.cs').write_text(
    old_sprint.replace('SprintReason', 'BaselineSprintReason').replace('class SprintControl', 'class BaselineSprintControl'), encoding='utf-8')

old_move = historical('4ff3abf^', 'MovementSystem.cs')
legacy = extract(old_move, '    private bool TryFindReachableWaypoint(').replace('TryFindReachableWaypoint(', 'LegacyFindFrom(')
with (out_dir/'Navigation.Generated.cs').open('a', encoding='utf-8') as file:
    file.write('\npublic partial class MovementSystem {\n'+legacy+
               '\ninternal bool LegacyFind(Agent agent,List<Agent> agents,Vector3 anchor,out Vector3 dest) => LegacyFindFrom(agent,agents,agent.Position,anchor,80f,out dest);\n}\n')
