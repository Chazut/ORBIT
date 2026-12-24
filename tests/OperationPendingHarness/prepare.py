from pathlib import Path
root = Path(__file__).resolve().parents[2]
def method(path, signature):
    text = (root / path).read_text(encoding='utf-8-sig')
    start = text.index(signature); brace = text.index('{', start); depth = 1; end = brace + 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}'); end += 1
    return text[start:end]
refresh = method('Orbit/Systems/OperationPlan.cs', 'internal void RefreshPending(')
satisfied = method('Orbit/Systems/OperationPlan.cs', 'private static bool Satisfied(')
tick = method('Orbit/Systems/WaypointMultiStep.cs', 'internal bool TickOperation(')
interaction = (root/'Orbit/Systems/OperationInteraction.cs').read_text(encoding='utf-8-sig')
start = interaction.index('    internal static bool OpenPoseSettled(')
settled = interaction[start:interaction.index(';', start)+1]
(Path(__file__).parent/'Production.Generated.cs').write_text(
    'using System.Collections.Generic;\nnamespace PendingTests;\npartial class OperationPlan {\n'+refresh+'\n'+satisfied+
    '\n}\npartial class WaypointSystem {\n'+tick+'\n}\nstatic class OperationInteraction {\n'+settled+'\n}\n', encoding='utf-8')
