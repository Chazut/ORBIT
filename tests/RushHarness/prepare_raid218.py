from pathlib import Path
root=Path(__file__).resolve().parents[2]
s=(root/'Orbit/Systems/WaypointMultiStep.cs').read_text(encoding='utf-8-sig')
start=s.index('    internal Waypoint OperationLoot(')
code=s[start:s.rfind('}')].replace('Waypoint OperationLoot(', 'Waypoint ActualOperationLoot(').replace('int RemainingMarkedLoot(', 'int ActualRemainingMarkedLoot(')
(Path(__file__).parent/'RoomSelection.Generated.cs').write_text('using Orbit.Navigation;using Orbit.Entities;using EFT.Interactive;using UnityEngine;using UnityEngine.AI;\nnamespace Orbit.Systems { public partial class WaypointSystem {\n'+code+'\n}}',encoding='utf8')
print('Extracted production loot selector and remaining-room check')
