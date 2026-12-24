using Comfort.Common;
using EFT;
using Orbit;
using Orbit.Core;
using Orbit.Looting;
using Orbit.Patches;
using UnityEngine.AI;
int checks=0;
void Check(bool ok,string reason){checks++;if(!ok)throw new Exception(reason);}
{
    using var assembly=Mono.Cecil.AssemblyDefinition.ReadAssembly(args.Length > 0 ? args[0] : OrbitTestPaths.Spt("BepInEx/interop/Assembly-CSharp.dll"));
    var patrol = assembly.MainModule.Types.Single(t => t.Name == "PatrollingData");
    Check(patrol.Properties.Any(p => p.Name == "Status" && p.SetMethod?.IsPublic == true)
        && patrol.Properties.Any(p => p.Name == "_prevStatus" && p.GetMethod?.IsPublic == true), "installed patrol status restoration API");
    var calls = assembly.MainModule.GetType("EFT.BotOwner").Methods
        .Where(m => m.Name == "GoToPoint" && m.Parameters.Count == 8).ToArray();
    Check(calls.Length == 1 && calls[0].ReturnType.Name == "NavMeshPathStatus", "installed guarded GoToPoint overload");
    Check(string.Join(",",calls[0].Parameters.Select(p=>p.ParameterType.Name))=="Vector3,Boolean,Single,Boolean,Boolean,Boolean,Boolean,Boolean","installed native call argument types");
    if (args.Length > 0) { Console.WriteLine($"Patrol interop: {checks} checks passed."); return; }
}
Singleton<AbstractGame>.Instance = new();
var baseline=new BotOwner();baseline.PatrollingData.Unpause();
Check(baseline.Teleports==1 && baseline.PatrollingData.Status==PatrolStatus.go,"native Unpause issues mustHaveWay movement on baseline");
LootPatrolResumePatch.Enable();Check(LootPatrolResumePatch.Ready,string.Join("\n",Log.Lines));
LootPatrolResumePatch.Enable();Check(Log.Lines.Count(l=>l.EndsWith("guard ready"))==1,"idempotent patch");
foreach(var state in new[]{"orbit","combat","under-fire","ghost","inactive","dead","missing","dormant-session","stopping","stopped","no-game"})
{
    var bot=new BotOwner();var roster=new BotRoster();Singleton<BotRoster>.Instance=roster;
    var handler=new OrbitLootHandler(bot);
    Singleton<AbstractGame>.Instance = state == "no-game" ? null : new() {
        Status = state == "stopping" ? GameStatus.Stopping : state == "stopped" ? GameStatus.Stopped : GameStatus.Started };
    if(state=="combat")bot.Memory.HaveEnemy=true;
    if(state=="under-fire")bot.Memory.IsUnderFire=true;
    if(state=="ghost")roster.Agent.IsDormant=true;
    if(state=="inactive")roster.Agent.IsActive=false;
    if(state=="dead")bot.IsDead=true;
    if(state=="missing")roster.Agent=null;
    if(state=="dormant-session")handler.DormantMode=true;
    handler.Finish();
    Check(bot.Teleports==0 && bot.Moves==0,"loot cleanup cannot issue native movement: "+state);
    Check((bot.PatrollingData.Status==PatrolStatus.go)==(state=="orbit"),"patrol state ownership: "+state);
    Check(bot.Mover.Pause==(state!="orbit"),"mover ownership: "+state);
    Check(bot.Pose==(state=="orbit"?1:0),"posture ownership: "+state);
}
var a=new BotOwner();var b=new BotOwner();
a.PatrollingData.OnStatus=()=>{a.GoToPoint(default);b.PatrollingData.Unpause();};
LootPatrolResumePatch.Resume(a);
Check(a.Moves==0 && b.Moves==1,"guard only suppresses the scoped bot's route, not nested native owners");
a.PatrollingData.OnStatus=()=>throw new InvalidOperationException();a.PatrollingData.Pause();
try{LootPatrolResumePatch.Resume(a);}catch(InvalidOperationException){}
a.PatrollingData.OnStatus=null;a.PatrollingData.Pause();a.PatrollingData.Unpause();
Check(a.Moves==1,"exception clears scope and preserves future native control");
a.PatrollingData.Pause(PatrolStatus.stay);LootPatrolResumePatch.Resume(a);
Check(a.PatrollingData.Status==PatrolStatus.stay && a.Moves==1,"nonmoving native state restored");
var c=new BotOwner();c.PatrollingData.OnStatus=()=>{LootPatrolResumePatch.Resume(new BotOwner());c.GoToPoint(default);};LootPatrolResumePatch.Resume(c);
Check(c.Moves==0,"nested guarded resumes restore outer owner");
var noPoint = new BotOwner();
noPoint.PatrollingData.PointControl = null;
LootPatrolResumePatch.Resume(noPoint);
Check(noPoint.PatrollingData.Status == PatrolStatus.go && noPoint.Moves == 0, "missing native patrol point is safe");
LootPatrolResumePatch.Resume(noPoint);
Check(noPoint.PatrollingData.Restores == 1, "an active patrol is not restarted");
Console.WriteLine($"Loot patrol: {checks} checks passed, SPT 5 interop signatures and production Harmony guard on engine doubles.");
