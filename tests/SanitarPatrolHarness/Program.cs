using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
using Orbit;
using Orbit.Patches;
using UnityEngine;

if (args.Length > 0)
{
    using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(args[0]);
    foreach (var typeName in new[] { "DropItemAndHealReservWay", "UseSurgeKitReservWay" })
    {
        var method = assembly.MainModule.Types.Single(t => t.Name == typeName).Methods.Single(m => m.Name == "ManualUpdate");
        if (method.Body.ExceptionHandlers.Count != 0) throw new Exception("Unexpected exception blocks");
        var calls = method.Body.Instructions.Where(i => i.OpCode.Code is Mono.Cecil.Cil.Code.Call or Mono.Cecil.Cil.Code.Callvirt)
            .Select(i => i.Operand).OfType<Mono.Cecil.MethodReference>()
            .Where(m => new[] { "BotFirstAid", "BotSurgicalKit", "BotStimulators" }.Contains(m.DeclaringType.Name)).ToArray();
        string[] expected = typeName == "DropItemAndHealReservWay"
            ? new[] { "System.Void BotSurgicalKit::SetRandomPartToHeal()", "System.Void BotSurgicalKit::ApplyToCurrentPart(System.Action)" }
            : new[] { "System.Void BotSurgicalKit::SetRandomPartToHeal()", "System.Void BotSurgicalKit::ApplyToCurrentPart(System.Action)", "System.Void BotFirstAid::SetRandomPartToHeal()", "System.Void BotFirstAid::TryApplyToCurrentPart(System.Nullable`1<System.Int32>,System.Action)", "System.Void BotStimulators::TryApply(System.Boolean,System.Nullable`1<System.Int32>,System.Action`1<System.Boolean>)" };
        if (!calls.Select(c => c.FullName).SequenceEqual(expected)) throw new Exception(string.Join("\n", calls.Select(c => c.FullName)));
        Console.WriteLine($"Native IL verified: {typeName}, {calls.Length} expected medical calls, no exception blocks.");
    }
    return;
}

var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new Exception(name);
}
bool Pending(object action) => (bool)AccessTools.Field(action.GetType(), "_shallStartInteract").GetValue(action);
void Drop(DropItemAndHealReservWay action, BotOwner bot)
{
    Time.time = 0;
    action.ComeTo(bot);
    Check(Pending(action), "drop arrival remains pending");
    Time.time = .2f;
    action.ManualUpdate(bot);
    Check(bot.ItemDropper.DropCalls == 0, "native initial delay retained");
    Time.time = .31f;
    action.ManualUpdate(bot);
    Check(bot.ItemDropper.RefreshCalls == 1 && bot.ItemDropper.DropCalls == 1, "item drop preserved");
    Time.time = 3.30f;
    action.ManualUpdate(bot);
    Check(Pending(action), "native second stage delay retained");
    Time.time = 3.32f;
    Check(action.ManualUpdate(bot) == ReserveWayResult.stay, "patrol stay result preserved");
    Check(!Pending(action), "native second stage clears pending flag");
    Check(action.TimeToUse(bot) == 35, "native wait preserved");
    bot.PatrollingData.Status = PatrolStatus.go;
    Check(action.ManualUpdate(bot) == ReserveWayResult.move, "patrol move result preserved");
}
UseSurgeKitReservWay Surge(BotOwner bot, EMedsType selected)
{
    bot.Medecine.SurgicalKit.HaveSmth2Use = selected == EMedsType.surgialKit;
    bot.Medecine.FirstAid.HaveSmth2Use = selected == EMedsType.firstAidKit;
    bot.Medecine.Stimulators.HaveSmt = selected == EMedsType.stimulator;
    var action = new UseSurgeKitReservWay { ChaceToUse100 = 100, ChaceToSit100 = 100 };
    Time.time = 0;
    action.ComeTo(bot);
    Check(Pending(action), "medicine arrival pending");
    Time.time = .2f;
    action.ManualUpdate(bot);
    Check(Pending(action), "medicine delay preserved");
    Time.time = .31f;
    Check(action.ManualUpdate(bot) == ReserveWayResult.stay, "medicine point stay preserved");
    Check(!Pending(action), "medicine pending consumed");
    Check(bot.Pose == 0, "native posture preserved");
    Check(action.TimeToUse(bot) == 35, "medicine point wait preserved");
    bot.PatrollingData.Status = PatrolStatus.go;
    Check(action.ManualUpdate(bot) == ReserveWayResult.move, "medicine point movement preserved");
    return action;
}

// Reproduce the entry into the raid's artificial-injury path using the installed native scripts.
var before = new BotOwner(WildSpawnType.bossSanitar);
Drop(new(), before);
Check(before.Health == 439 && before.Medecine.Using, "baseline reproduces unnecessary surgery at spawn");
foreach (var selected in Enum.GetValues<EMedsType>())
{
    var bot = new BotOwner(WildSpawnType.bossSanitar);
    Surge(bot, selected);
    Check(bot.Medecine.Using, $"baseline {selected} starts ambient medicine");
}
Console.WriteLine("Baseline reproduced: native patrol starts medicine on an uninjured Sanitar.");

SanitarPatrolMedicinePatch.Enable();
Check(SanitarPatrolMedicinePatch.Ready, string.Join("\n", Log.Lines));
SanitarPatrolMedicinePatch.Enable();
Check(Log.Lines.Count(l => l.EndsWith("guard ready")) == 1, "idempotent registration");

foreach (var role in Enum.GetValues<WildSpawnType>())
{
    bool skip = role == WildSpawnType.bossSanitar;
    var bot = new BotOwner(role);
    var drop = new DropItemAndHealReservWay();
    Drop(drop, bot);
    Check(bot.Health == (skip ? 440 : 439), $"{role} artificial injury policy");
    Check(bot.Medecine.Using == !skip, $"{role} surgery policy");
    Check(bot.Medecine.SurgicalKit.PrepareCalls == (skip ? 0 : 1), $"{role} preparation policy");
    Check(bot.Medecine.SurgicalKit.ApplyCalls == (skip ? 0 : 1), $"{role} application policy");
    foreach (var selected in Enum.GetValues<EMedsType>())
    {
        bot = new(role);
        var action = Surge(bot, selected);
        Check(bot.Medecine.Using == !skip, $"{role} {selected} policy");
        Check(bot.Health == (skip || selected == EMedsType.stimulator ? 440 : 439), $"{role} {selected} health");
        var applications = bot.Medecine.FirstAid.ApplyCalls + bot.Medecine.SurgicalKit.ApplyCalls + bot.Medecine.Stimulators.ApplyCalls;
        Check(applications == (skip ? 0 : 1), $"{role} {selected} application count");
        // Same map point reused by another bot must retain its medical behaviour.
        var follower = new BotOwner(WildSpawnType.followerSanitar);
        Time.time = 0;
        action.ComeTo(follower);
        Time.time = .31f;
        action.ManualUpdate(follower);
        Check(follower.Medecine.Using, "shared patrol point unchanged for followers");
    }
}

var injured = new BotOwner(WildSpawnType.bossSanitar) { Health = 350 };
injured.Medecine.SurgicalKit.ApplyToCurrentPart();
Check(injured.Medecine.Using && injured.Medecine.SurgicalKit.ApplyCalls == 1, "real surgical treatment remains callable");
injured.Medecine.FirstAid.TryApplyToCurrentPart();
injured.Medecine.Stimulators.TryApply();
Check(injured.Medecine.FirstAid.ApplyCalls == 1 && injured.Medecine.Stimulators.ApplyCalls == 1, "normal first aid and stimulants remain callable");
Drop(new(), injured);
Check(injured.Medecine.Using && injured.Health == 350, "patrol does not clear an existing treatment or damage health again");

// Wrapper arguments must survive for all non-Sanitar callers.
var other = new BotOwner(WildSpawnType.assault);
var callback = new Action(() => { });
var stimCallback = new Action<bool>(_ => { });
AccessTools.Method(typeof(SanitarPatrolMedicinePatch), "ApplySurgery").Invoke(null, new object[] { other.Medecine.SurgicalKit, callback, other });
Check(other.Medecine.SurgicalKit.Callback == callback, "surgery callback retained");
AccessTools.Method(typeof(SanitarPatrolMedicinePatch), "ApplyFirstAid").Invoke(null, new object[] { other.Medecine.FirstAid, 7, callback, other });
Check(other.Medecine.FirstAid.Callback == callback && other.Medecine.FirstAid.Animation == 7, "first aid arguments retained");
AccessTools.Method(typeof(SanitarPatrolMedicinePatch), "ApplyStimulator").Invoke(null, new object[] { other.Medecine.Stimulators, true, 9, stimCallback, other });
Check(other.Medecine.Stimulators.Callback == stimCallback && other.Medecine.Stimulators.Animation == 9 && other.Medecine.Stimulators.NoDelay, "stimulator arguments retained");

var repeated = new BotOwner(WildSpawnType.bossSanitar);
Log.Lines.Clear();
var repeatedAction = Surge(repeated, EMedsType.stimulator);
for (var i = 0; i < 10000; i++) { Time.time = 0; repeatedAction.ComeTo(repeated); Time.time = 1; repeatedAction.ManualUpdate(repeated); }
long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < 10000; i++) { Time.time = 0; repeatedAction.ComeTo(repeated); Time.time = 1; repeatedAction.ManualUpdate(repeated); }
long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
Check(allocated == 0, $"repeated patrol calls allocate {allocated} bytes");
Check(Log.Lines.Count == 1, "one diagnostic per bot per raid");
Check(repeated.Medecine.Stimulators.ApplyCalls == 0, "repeat visits remain protected");
SanitarPatrolMedicinePatch.Clear();
Time.time = 0; repeatedAction.ComeTo(repeated); Time.time = 1; repeatedAction.ManualUpdate(repeated);
Check(Log.Lines.Count == 2, "raid cleanup resets diagnostic history");

var transpiler = AccessTools.Method(typeof(SanitarPatrolMedicinePatch), "GuardMedicine");
var original = AccessTools.Method(typeof(DropItemAndHealReservWay), "ManualUpdate");
var surgeryPrepare = AccessTools.Method(typeof(BotSurgicalKit), "SetRandomPartToHeal");
var surgeryApply = AccessTools.Method(typeof(BotSurgicalKit), "ApplyToCurrentPart");
var label = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
var prepare = new CodeInstruction(OpCodes.Callvirt, surgeryPrepare);
prepare.labels.Add(label);
var transformed = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { new[] { prepare, new CodeInstruction(OpCodes.Callvirt, surgeryApply) }, original })).ToArray();
Check(transformed.Length == 4 && transformed[0].opcode == OpCodes.Ldarg_1 && transformed[0].labels.Contains(label), "branch labels land on owner load");
foreach (var malformed in new[] { Array.Empty<CodeInstruction>(), new[] { new CodeInstruction(OpCodes.Callvirt, surgeryPrepare), new CodeInstruction(OpCodes.Callvirt, surgeryPrepare), new CodeInstruction(OpCodes.Callvirt, surgeryApply) } })
{
    bool rejected = false;
    try { transpiler.Invoke(null, new object[] { malformed, original }); }
    catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { rejected = true; }
    Check(rejected, "changed native call shape rejected");
}
Console.WriteLine($"Sanitar patrol: {checks} checks passed; 10000 repeat visits allocated {allocated} bytes.");
