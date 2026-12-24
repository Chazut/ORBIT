using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using Mono.Cecil;
using Orbit.Helpers;

int checks = 0;
void Check(bool condition, string label) { if (!condition) throw new Exception(label); checks++; }
MethodInfo Method(Type type, string name) => type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
HashSet<MethodInfo> Attempts(CodePreparationCache cache) => (HashSet<MethodInfo>)typeof(CodePreparationCache).GetField("_attempted", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(cache);
var cache = new CodePreparationCache();
cache.Include(Method(typeof(Cold), "Root"), 2);
cache.Include(Method(typeof(Cold), "Root"), 0);
var first = cache.Prepare();
Check(first.Prepared >= 3 && first.Unavailable == 0, "root and two nested managed bodies obtain entry points");
foreach (var name in new[] { "Root", "LevelOne", "LevelTwo" }) Check(Attempts(cache).Contains(Method(typeof(Cold), name)), "prepares " + name);
Check(!Attempts(cache).Contains(Method(typeof(Cold), "LevelThree")), "depth excludes third nested call");
Check(Effects.Bodies == 0 && Effects.Constructors == 0, "no body, type initializer or constructor ran");
cache.Include(Method(typeof(Cold), "Root"), 2);
var again = cache.Prepare();
Check(again.Prepared == 0 && again.Unavailable == 0 && again.Cached == 1, "repeat raid uses cached preparation and traversal");
cache.Include(Method(typeof(LatePlayer), "OnDead"), 2);
Check(cache.Prepare().Prepared > 0, "new concrete type can prepare after first raid");

var skip = new CodePreparationCache();
skip.Include(null, 2);
skip.Include(Method(typeof(Invalid), "Open"), 2);
skip.Include(Method(typeof(Invalid), "Abstract"), 2);
skip.Include(Method(typeof(Invalid), "Native"), 2);
skip.Include(new DynamicMethod("generated", typeof(void), Type.EmptyTypes), 2);
Check(skip.Prepare().Roots == 0, "missing, open generic, abstract, PInvoke and dynamic roots are ignored");
skip.Include(Method(typeof(Invalid), "Open").MakeGenericMethod(typeof(int)), 2);
Check(skip.Prepare().Prepared == 1, "closed generic managed method can prepare");

var operands = new CodePreparationCache();
operands.Include(Method(typeof(Cold), "Operands"), 2);
Check(operands.Prepare().Unreadable == 0, "IL traversal tolerates switch, wide constants, string and method handles");
Check(Attempts(operands).Contains(Method(typeof(Cold), "DelegateTarget")), "delegate target ldftn included");
Check(Attempts(operands).Any(m => m.Name == "Open" && !m.ContainsGenericParameters), "generic method tokens resolved");
Check(!Attempts(operands).Any(m => m.DeclaringType == typeof(Console)), "callee expansion stays in explicitly registered root assemblies");
Check(Effects.Bodies == 0 && Effects.Constructors == 0, "additional roots still execute nothing");

var bounded = new CodePreparationCache();
foreach (var method in typeof(ManyRoots).GetMethods(BindingFlags.Public | BindingFlags.Static)) bounded.Include(method, 2);
var limit = bounded.Prepare();
Check(limit.Roots == CodePreparationCache.MaximumMethods && limit.Prepared == CodePreparationCache.MaximumMethods, "explicit roots are bounded per preparation");
Check(limit.Capped > 0 && limit.Callees == 0, "overflow visible in result");
var wide = new CodePreparationCache();
wide.Include(Method(typeof(ManyRoots), "All"), 2);
wide.Include(Method(typeof(Receiver), "Global"), 2);
var wideResult = wide.Prepare();
Check(wideResult.Prepared == CodePreparationCache.MaximumMethods && wideResult.Capped > 0, "callee graph shares the same hard cap");
Check(Attempts(wide).Contains(Method(typeof(Receiver), "Global")), "explicit callback roots have priority over a wide callee graph");
Check(Effects.Bodies == 0 && Effects.Constructors == 0, "large preparation does not execute callbacks");

var player = new LocalRuntimePlayer();
player.OnPlayerDead += Receiver.First;
player.OnPlayerDead += Receiver.Second;
player.OnPlayerDeadOrUnspawn += Receiver.Unspawn;
player.OnIPlayerDeadOrUnspawn += Receiver.Throwing;
EFT.Player.OnPlayerDeadStatic += Receiver.Global;
var originals = player.OnPlayerDead.GetInvocationList();
DeathCodePreparation.Prepare(new EFT.Player[] { player, null });
var globalCache = (CodePreparationCache)typeof(RuntimeCodePreparation).GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
var attempted = Attempts(globalCache);
foreach (var type in new[] { typeof(EFT.Player), typeof(EFT.LocalPlayer), typeof(LocalRuntimePlayer), typeof(EFT.BotOwner), typeof(Orbit.Brain.OrbitBrainLayer) })
    Check(attempted.Any(m => m.DeclaringType == type && (m.Name == "OnDead" || m.Name == "OnDied")), "registered native/concrete callback " + type.Name);
foreach (var name in new[] { "First", "Second", "Unspawn", "Throwing", "Global" })
    Check(attempted.Contains(Method(typeof(Receiver), name)), "live subscriber registered " + name);
Check(attempted.Any(m => m.DeclaringType.FullName == "SAIN.Components.PlayerComponentSpace.PlayerSpawnTracker" && m.Name == "TryRemove"), "optional exact binding included");
Check(attempted.Any(m => m.DeclaringType.FullName == "SAIN.Components.PlayerComponentSpace.PlayerComponent" && m.Name == "Dispose"), "optional cleanup body prepared without disposal");
Check(attempted.Contains(Method(typeof(SAIN.SAINEnableClass), "ClearBot")), "prepares legacy SAIN eligibility subscriber");
Check(attempted.Contains(Method(typeof(SAIN.RaidBotEligibility), "Forget")), "prepares raid-scoped SAIN eligibility subscriber");
Check(Effects.Bodies == 0 && Effects.Constructors == 0, "full warmup executes no death/cleanup/event/static initializer");
Check(player.OnPlayerDead.GetInvocationList().SequenceEqual(originals), "event subscriptions and order unchanged");
Check(Orbit.Log.Warnings.Count == 0, "missing optional integrations fall back quietly");
Check(Orbit.Log.Lines.Last().Contains("unavailable=0") && Orbit.Log.Lines.Last().Contains("unreadable=0"), "normal preparation succeeds and reports diagnostics");
DeathCodePreparation.Prepare(new EFT.Player[] { new LatePlayer() });
Check(attempted.Any(m => m.DeclaringType == typeof(LatePlayer)), "later raid concrete override registered");
DeathCodePreparation.Prepare(null);
Check(Orbit.Log.Lines.Last().StartsWith("PERF CODE PREPARE: methods=0 "), "null player list safe and completed work reused");
Check(Effects.Bodies == 0 && Effects.Constructors == 0, "all loading passes remain side-effect free");

var source = File.ReadAllText(OrbitTestPaths.Repo("Orbit/Helpers/DeathCodePreparation.cs"));
using var game = AssemblyDefinition.ReadAssembly(OrbitTestPaths.Spt("BepInEx/interop/Assembly-CSharp.dll"));
using var sain = AssemblyDefinition.ReadAssembly(OrbitTestPaths.Spt("BepInEx/plugins/SAIN/SAIN.dll"));
var roots = ((string Type, string[] Methods)[])typeof(DeathCodePreparation)
    .GetField("OptionalRoots", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
var eligibilityCallbacks = new HashSet<string>();
foreach (var entry in roots)
{
    var type = game.MainModule.GetType(entry.Type) ?? sain.MainModule.GetType(entry.Type);
    if (entry.Type is "SAIN.SAINEnableClass" or "SAIN.RaidBotEligibility")
    {
        foreach (var method in entry.Methods)
            if (type?.Methods.SingleOrDefault(m => m.Name == method && m.HasBody) is { } callback)
                eligibilityCallbacks.Add(callback.FullName);
        continue;
    }
    Check(type != null, "installed exact optional type " + entry.Type);
    foreach (var name in entry.Methods)
        Check(type.Methods.Any(m => m.Name == name && m.HasBody), "installed callback " + entry.Type + "." + name);
}
var registrationMethods = sain.MainModule.Types
    .Where(t => t.FullName is "SAIN.SAINEnableClass" or "SAIN.RaidBotEligibility")
    .SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(i =>
        i.Operand is MethodReference called && called.Name == "add_OnIPlayerDeadOrUnspawn_Managed"));
var subscribers = registrationMethods.SelectMany(m => m.Body.Instructions)
    .Where(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldftn)
    .Select(i => ((MethodReference)i.Operand).FullName).Distinct().ToArray();
Check(subscribers.Length > 0 && subscribers.All(eligibilityCallbacks.Contains),
    "every installed eligibility death subscriber is covered by ORBIT warmup");
Console.WriteLine("Installed SAIN eligibility callback: " + string.Join(", ", subscribers));
var nativePlayer = game.MainModule.GetType("EFT.Player");
foreach(var contract in new[]{
    ("BotManagerComponent",new[]{"Bots"}),
    ("BotComponent",new[]{"BotOwner","EnemyController","BotActive","BotInStandBy"}),
    ("SAINEnemyController",new[]{"Enemies"}),
    ("Enemy",new[]{"Vision"}),
    ("EnemyVisionClass",new[]{"Angles","EnemyParts"}),
    ("EnemyAnglesClass",new[]{"CanBeSeen","AngleToEnemy","MaxVisionAngle"}),
    ("EnemyPartsClass",new[]{"CanBeSeen","LineOfSight","PartsArray"}),
    ("EnemyPartDataClass",new[]{"BodyPart","_raycastResults"}),
    ("RaycastResult",new[]{"TimeLastChecked","LastRaycastHit"})})
{
    var type=sain.MainModule.Types.Single(t=>t.Name==contract.Item1);
    foreach(var member in contract.Item2)
    {
        var current=type;var found=false;
        while(current!=null)
        {
            if(current.Fields.Any(f=>f.Name==member)||current.Properties.Any(p=>p.Name==member)){found=true;break;}
            current=current.BaseType==null?null:sain.MainModule.GetType(current.BaseType.FullName);
        }
        if(!found) Console.WriteLine(type.FullName+" fields="+string.Join(",",type.Fields.Select(f=>f.Name+":"+f.FieldType))+" properties="+string.Join(",",type.Properties.Select(p=>p.Name+":"+p.PropertyType))); Check(found,"installed vision contract "+contract.Item1+"."+member);
    }
}
foreach (var name in new[] { "OnPlayerDead", "OnPlayerDeadStatic", "OnPlayerDeadOrUnspawn", "OnIPlayerDeadOrUnspawn" })
    Check(nativePlayer.Properties.Any(p => p.Name == name + "Field" && p.GetMethod != null),
        "installed IL2CPP event accessor " + name);
Console.WriteLine("Native IL2CPP event accessors are not managed delegate fields. Explicit SAIN callback roots checked above.");
Check(!source.Contains("GetTypes("), "callback discovery does not scan assembly types");
Console.WriteLine($"PASS {checks} code preparation checks, including actual installed callback names; no game runtime or fake death used.");

public static class Cold
{
    static Cold() { Effects.Constructors++; }
    public static void Root() { Effects.Bodies++; LevelOne(); }
    private static void LevelOne() { Effects.Bodies++; LevelTwo(); }
    private static void LevelTwo() { Effects.Bodies++; LevelThree(); }
    private static void LevelThree() { Effects.Bodies++; }
    public static void DelegateTarget() { Effects.Bodies++; }
    public static void Operands(int value)
    {
        long wide = 987654321012345; double number = 1.2345;
        switch (value) { case 0: wide++; break; case 1: wide--; break; case 2: number++; break; case 3: number--; break; case 4: number *= 2; break; }
        Action callback = DelegateTarget;
        Invalid.Open<string>();
        Console.WriteLine("dummy" + wide + number);
        callback();
    }
}
public abstract class Invalid
{
    public static void Open<T>() { Effects.Bodies++; }
    public abstract void Abstract();
    [DllImport("absent-test-library")] public static extern void Native();
}
public sealed class LocalRuntimePlayer : EFT.LocalPlayer { public override void OnDead() { Effects.Bodies++; } }
public sealed class LatePlayer : EFT.Player { public override void OnDead() { Effects.Bodies++; } }
public static class Receiver
{
    static Receiver() { Effects.Constructors++; }
    public static void First() { Effects.Bodies++; }
    public static void Second() { Effects.Bodies++; }
    public static void Unspawn() { Effects.Bodies++; }
    public static void Throwing() { throw new Exception("must not run"); }
    public static void Global() { Effects.Bodies++; }
}
