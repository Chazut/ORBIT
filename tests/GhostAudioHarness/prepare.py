from pathlib import Path
root=Path(__file__).resolve().parents[2]
s=(root/'Orbit/Systems/DormancySystem.cs').read_text()
def extract(marker):
    a=s.index(marker); b=s.index('{',a); depth=1; e=b+1
    while depth:
        depth+=(s[e]=='{')-(s[e]=='}');e+=1
    return s[a:e]
parts=[extract(x) for x in ['private struct PendingShot','private void QueueShooterShots(', 'private void PumpGhostFightShots()']]
(Path(__file__).parent/'Host.Generated.cs').write_text('using Random=UnityEngine.Random; using System.Collections.Generic; using UnityEngine; using Orbit.Helpers; using Comfort.Common;\nnamespace Orbit.Systems { public partial class DormancySystem {\n'+'\n'.join(parts)+'\n}}\n')
