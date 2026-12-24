from pathlib import Path
root=Path(__file__).resolve().parents[2]
s=(root/'Orbit/Tasks/Strategies/GotoObjectiveStrategy.cs').read_text(encoding='utf-8-sig')
start=s.index('            case MainObjectiveType.Kills:',s.index('    private void CheckMainCompletion('))
end=s.index('            case MainObjectiveType.LootValue:',start)
(Path(__file__).parent/'Kills.Generated.cs').write_text('using Orbit.Entities;using Orbit.Helpers;using UnityEngine;namespace Orbit.Systems;public class KillsCheck(WaypointSystem waypointSystem) {public void Tick(Squad squad,MainObjective main,float now){ switch(main.Type) {\n'+s[start:end]+'\n} }}',encoding='utf-8')
