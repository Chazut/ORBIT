from pathlib import Path
root = Path(__file__).resolve().parents[2]
def method(path, signature):
    text=(root/path).read_text(encoding='utf-8-sig')
    start=text.index(signature); end=text.index('{',start)+1; depth=1
    while depth:
        depth+=(text[end]=='{')-(text[end]=='}'); end+=1
    return text[start:end]
waypoint_methods=['private OperationDefinition PickOperation(', 'private bool OperationExitEligible(',
                  'internal bool TickOperation(', 'private bool TryPreparedExtractionChance(']
plan_methods=['internal static float RemainingDistance(', 'private static bool Satisfied(']
text='using System.Collections.Generic; using EFT; using EFT.Interactive; using Orbit.Entities; using Orbit.Helpers; using Orbit.Navigation; using UnityEngine;\nnamespace Orbit.Systems;\npublic partial class WaypointSystem {\n'
text+='\n'.join(method('Orbit/Systems/WaypointMultiStep.cs',m) for m in waypoint_methods)
text+='\n}\ninternal partial class OperationPlan {\n'
text+='\n'.join(method('Orbit/Systems/OperationPlan.cs',m) for m in plan_methods)+'\n}\n'
interaction=(root/'Orbit/Systems/OperationInteraction.cs').read_text(encoding='utf-8-sig')
line=next(line for line in interaction.splitlines() if 'internal static bool OpenPoseSettled(' in line)
text='using Orbit.Api;\n'+text+'\ninternal static class OperationInteraction {\n'+line+'\n}\n'
(Path(__file__).parent/'Production.Generated.cs').write_text(text,encoding='utf-8')
