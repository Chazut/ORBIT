from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[2]
out = Path(__file__).resolve().parent
baseline = subprocess.check_output(['git','show','29db64f:Orbit/Navigation/WaypointGatherer.cs'], cwd=root, text=True, encoding='utf-8')
current = (root/'Orbit/Navigation/WaypointGatherer.cs').read_text(encoding='utf-8-sig')

def block(code, signature):
    start=code.index(signature); pos=code.index('{',start); end=pos+1; depth=1
    while depth:
        depth += (code[end]=='{') - (code[end]=='}'); end+=1
    return code[start:end]

for name,code in [('LegacyGatherer',baseline),('CurrentGatherer',current)]:
    fields='private static int _idCounter;'
    optimized = 'private void CollectSyntheticCoverData' in code
    if optimized:
        fields+='private readonly LoadingPathProbe _coverPaths=new(); private readonly LoadingCoverQuery _coverVoxels=new(); private readonly HashSet<Door> _coverDoors=new(); private readonly HashSet<CoverPoint> _coverPoints=new();'
    methods=[block(code,s) for s in ['public Waypoint CreateSyntheticWaypoint','private Waypoint CreateBuiltinWaypoint','private CoverData CollectBuiltinCoverData','private static void CollectSyntheticCoverData' if not optimized else 'private void CollectSyntheticCoverData','private readonly struct CoverData']]
    if not optimized: methods.append(block(code,'private static bool IsReachable'))
    (out/(name+'.Generated.cs')).write_text('using System; using System.Linq; using System.Collections.Generic; using EFT; using EFT.Interactive; using UnityEngine; using UnityEngine.AI; using Orbit.Helpers; namespace Orbit.Navigation;\n'
        +f'internal class {name}(float cellSize, BotsController botsController) {{'+fields
        +'public Waypoint Create(WaypointCategory category, Vector3 p) => CreateBuiltinWaypoint(category,"fixture",p,null);'
        +'\n'.join(methods)+'}',encoding='utf-8')
print('Generated baseline 29db64f and current gatherer methods without rewriting their bodies.')
