from pathlib import Path
root = Path(__file__).resolve().parents[2]
out = Path(__file__).parent
def method(path, signature):
    source = (root / path).read_text(encoding='utf-8-sig')
    start = source.index(signature)
    end = source.index('{', start) + 1
    depth = 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]
activation = method('Orbit/Tasks/Actions/GotoObjectiveAction.cs', '    private static void ActivateExfilForBot(').replace('private static', 'internal static', 1)
activation += '\n' + method('Orbit/Tasks/Actions/ExtractAction.cs', '    private static void DepartCar(').replace('private static', 'internal static', 1)
(out/'Activation.Generated.cs').write_text('using EFT.Interactive;using Orbit.Entities;using Orbit.Navigation;namespace Orbit;internal static class Activation {\n'+activation+'\n}', encoding='utf-8')
# Exercise the production dispatcher, including cancellation and the shared scheduler.
request = (root/'Orbit/Systems/WaypointSystem.cs').read_text(encoding='utf-8-sig')
start = request.index('    public Waypoint RequestForInvestigation(')
end = request.index(';', start)+1
(out/'Investigation.Generated.cs').write_text('using Orbit.Entities;using Orbit.Navigation;using UnityEngine;namespace Orbit.Systems;public partial class WaypointSystem {\n'+request[start:end]+'\n}', encoding='utf-8')
