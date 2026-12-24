from pathlib import Path
root = Path(__file__).resolve().parents[2]
source = (root/'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
methods=[]
for name in ['ClearFightLos', 'RayClear']:
    start=source.index('    private static bool '+name+'(')
    body=source.index('{',start); end=body+1; depth=1
    while depth:
        depth+=(source[end]=='{')-(source[end]=='}');end+=1
    methods.append(source[start:end])
(Path(__file__).parent/'Los.Generated.cs').write_text('using UnityEngine; namespace Orbit.Systems; public partial class DormancySystem {\n'+'\n'.join(methods)+'\n}',encoding='utf-8')

native=(root/'work/sniper-contact-followup-20261019/native/EnemyPartVision.decompiled.cs').read_text(encoding='utf-8-sig')
start=native.index('\tpublic void CheckLineOfSight(')
body=native.index('{',start);end=body+1;depth=1
while depth:
    depth+=(native[end]=='{')-(native[end]=='}');end+=1
header='''using UnityEngine; using EFT;
public class EnemyPartVision {
 public RaycastHit BotToTargetHit; public bool HasLineOfSight;
 public bool Wall, Foliage; public int Casts, ObstacleChecks;
 public void DoCastAndCacheObstacles(BotOwner b,LayerMask m,Vector3 o,Vector3 p){Casts++;HasLineOfSight=!Wall;}
 public void ProcessVisionObstacles(BotOwner b,IPlayer p,Vector3 o,Vector3 t,Vector3 d,float l,ref float gain){ObstacleChecks++;if(Foliage){gain=0;HasLineOfSight=false;}}
'''
(Path(__file__).parent/'NativeVision.Generated.cs').write_text(header+native[start:end]+'\n}',encoding='utf-8')

shoot=(root/'work/ghost-weather/sain/SAIN.SAINComponent.Classes/SAINShootData.cs').read_text(encoding='utf-8-sig')
start=shoot.index('\tprivate static Vector3? GetAimTarget(')
body=shoot.index('{',start);end=body+1;depth=1
while depth:
    depth+=(shoot[end]=='{')-(shoot[end]=='}');end+=1
(Path(__file__).parent/'SainShoot.Generated.cs').write_text('using UnityEngine; using SAIN.Components; public static class InstalledSainShoot {\n'
    +shoot[start:end].replace('private static','public static')
    +'\nprivate static Vector3? GetEnemyPartToShoot(EnemyInfo e)=>new Vector3(200,32,0);\n}',encoding='utf-8')
