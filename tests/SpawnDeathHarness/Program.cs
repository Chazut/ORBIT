using Orbit.Helpers;using EFT;using UnityEngine;using UnityEngine.AI;
int checks=0;void Check(bool condition,string reason){if(!condition)throw new Exception(reason);checks++;}
void Reset(){SpawnDeathDiagnostics.Clear();Log.Lines.Clear();PerformanceJournal.Entries.Clear();Time.realtimeSinceStartup=0;NavMesh.Calls=0;NavMesh.Fail=false;}
foreach(var type in new[]{EDamageType.Undefined,EDamageType.Landmine,EDamageType.Fall}) {
 Reset();var bot=new BotOwner();SpawnDeathDiagnostics.Register(bot);Time.realtimeSinceStartup=2.5f;SpawnDeathDiagnostics.Register(bot,true);Time.realtimeSinceStartup=2.8f;
 SpawnDeathDiagnostics.OnDeath(bot.GetPlayer,type);
 Check(Log.Lines.Count==1&&Log.Lines[0].Contains("damageType="+type),"early native death cause");
 Check(Log.Lines[0].Contains("activeAge=0.300s")&&Log.Lines[0].Contains("aggressor=none")&&Log.Lines[0].Contains("callers="),"timing, missing attacker and call chain");
 Check(PerformanceJournal.Entries.Count==1&&NavMesh.Calls==1,"only early death samples geometry and journal");
 SpawnDeathDiagnostics.OnDeath(bot.GetPlayer,type);Check(Log.Lines.Count==1,"duplicate death coalesced");
}
Reset();var p=new BotOwner();SpawnDeathDiagnostics.Register(p);Time.realtimeSinceStartup=100;SpawnDeathDiagnostics.OnDeath(p.GetPlayer,EDamageType.Undefined);
Check(Log.Lines.Single().Contains("activeAge=-1.000s"),"death before first activation captured");
Reset();p=new();SpawnDeathDiagnostics.Register(p,true);Time.realtimeSinceStartup=20;SpawnDeathDiagnostics.Register(p,true);SpawnDeathDiagnostics.OnDeath(p.GetPlayer,EDamageType.Fall);
Check(Log.Lines.Count==0&&NavMesh.Calls==0,"later Ghost wake never restarts spawn age");
Reset();p=new();SpawnDeathDiagnostics.Register(p,true);SpawnDeathDiagnostics.Clear();SpawnDeathDiagnostics.OnDeath(p.GetPlayer,EDamageType.Fall);
Check(Log.Lines.Count==0,"raid clear removes references");
Reset();p=new();SpawnDeathDiagnostics.Register(p,true);NavMesh.Fail=true;SpawnDeathDiagnostics.OnDeath(p.GetPlayer,EDamageType.Fall);
Check(Log.Lines.Single().Contains("diagnostic unavailable"),"diagnostic failure cannot interrupt death");
SpawnDeathDiagnostics.Register(null);SpawnDeathDiagnostics.OnDeath(null,EDamageType.Undefined);Check(Log.Lines.Count==1,"untracked and null ignored");
Reset();p=new();p.GetPlayer.LastAggressor=new Player{ProfileId="attacker"};p.GetPlayer.KillerId="killer";SpawnDeathDiagnostics.Register(p,true);SpawnDeathDiagnostics.OnDeath(p.GetPlayer,EDamageType.Landmine);
Check(Log.Lines.Single().Contains("aggressor=attacker killer=killer"),"available attacker preserved");
Console.WriteLine($"PASS {checks} early death diagnostic checks");
