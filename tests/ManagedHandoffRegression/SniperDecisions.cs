using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class SniperDecisions
{
    static void Main(string[] dirs)
    {
        Assembly fixture = null;
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            var name = new System.Reflection.AssemblyName(request.Name).Name + ".dll";
            if (name == "SAIN.dll") return fixture;
            var file = dirs.Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
            return file == null ? null : Assembly.LoadFrom(file);
        };
        fixture = WithoutUnityCalls(dirs);
        Run(fixture);
    }

    // Desktop CLR cannot JIT Unity's native calls. Keep the actual assemblies, types,
    // fields, properties and signatures and stub only the patched bodies in memory.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Assembly WithoutUnityCalls(string[] dirs)
    {
        using var resolver = new DefaultAssemblyResolver();
        foreach (var dir in dirs) resolver.AddSearchDirectory(dir);
        using var module = ModuleDefinition.ReadModule(Path.Combine(dirs[0], "SAIN.dll"), new ReaderParameters { AssemblyResolver = resolver });
        using var output = new MemoryStream();
        foreach (var type in module.Types)
        {
            if (type.Name is not ("SAINMoverClass" or "BotPathDataManual" or "SAINCoverClass" or "BotDecisionManager")) continue;
            foreach (var m in type.Methods)
            {
                if (m.Name is not ("WalkToPoint" or "RunToPoint" or "WalkToPointByWay" or "RunToPointByWay"
                    or "GoToCoverPoint" or "TryUpdatePath" or "CanGoToPoint" or "UpdateCover" or "SetDecisions")) continue;
                m.Body = new Mono.Cecil.Cil.MethodBody(m);
                if (m.ReturnType.MetadataType == MetadataType.Boolean) m.Body.GetILProcessor().Emit(OpCodes.Ldc_I4_1);
                m.Body.GetILProcessor().Emit(OpCodes.Ret);
            }
        }
        module.Write(output);
        return Assembly.Load(output.ToArray());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(Assembly assembly)
    {
        var type = assembly.GetType("SAIN.SAINComponent.Classes.Decision.BotDecisionManager", true);
        var target = AccessTools.Method(type, "SetDecisions");
        var args = target.GetParameters();
        var owner = "orbit.sniper.sain-decision";
        SniperSainDecisionPatch.Enable();
        if (!SniperSainDecisionPatch.Ready) throw new Exception("Decision or alert patch failed to bind");
        try
        {
            var prefix = Harmony.GetPatchInfo(target).Prefixes.Single(p => p.owner == owner).PatchMethod;
            if (prefix.GetParameters().Length != args.Length + 1) throw new Exception("Prefix argument count");
            // Exercise the emitted prefix without invoking Unity's native player or time APIs.
            AccessTools.Field(typeof(SniperSainDecisionPatch), "_owner").SetValue(null, (Func<object,BotOwner>)(_ => null));
            void Override(string field, object value) => AccessTools.Field(typeof(SniperSainAlertPatch), field).SetValue(null, value);
            Override("_suppressed", (Func<object,bool>)(_ => false));
            Override("_grenade", (Func<object,bool>)(_ => false));
            Override("_enemy", (Func<object,object>)(_ => null));
            void Check(string input, bool urgent, string expected, bool leased = true)
            {
                SniperCombat.Cancelled = false;
                SniperCombat.Leased = leased;
                var values = new object[args.Length + 1];
                values[0] = new object();
                for (int i = 0; i < 3; ++i) values[i + 1] = Enum.Parse(args[i].ParameterType, i == 0 ? input : "None");
                if (args.Length == 5) values[5] = urgent;
                prefix.Invoke(null, values);
                if (!SniperSainDecisionPatch.Ready || values[1].ToString() != expected
                    || SniperCombat.Cancelled != (urgent && leased))
                    throw new Exception("Unexpected hold for " + input + ", urgent=" + urgent + ", leased=" + leased);
            }
            Check("Search", false, "StandAndShoot");
            Check("Search", false, "Search", false);
            Check("SeekCover", false, "SeekCover");
            if (args.Length == 5)
            {
                Check("SeekCover", true, "SeekCover");
                Check("Search", true, "Search");
                Check("Search", true, "Search", false);
            }
            Console.WriteLine("PASS sniper decision and movement patches on " + assembly.GetName().Version + " (" + args.Length + " parameters)");
        }
        finally { new Harmony(owner).UnpatchSelf(); }
    }
}

namespace Orbit
{
    static class Log
    {
        public static void Warning(string line) => Console.WriteLine(line);
        public static void Info(string line) => Console.WriteLine(line);
    }
}

namespace Orbit.Systems
{
    static class SniperCombat
    {
        public static bool Leased, Cancelled;
        public static Func<object,bool> AlertDanger;
        public static bool HasLease(BotOwner bot) => Leased;
        public static bool CanHold(BotOwner bot) => true;
        public static void CancelAlert(BotOwner bot, string reason) => Cancelled = true;
        public static bool ObserveAlert(BotOwner bot, string decision, bool alone, bool visible, Vector3? known, bool danger, object context) => false;
        public static bool IsAlertHeld(BotOwner bot) => false;
        public static bool AllowAlertPath(BotOwner bot, NavMeshPath path) => true;
        public static bool AllowAlertPoint(BotOwner bot, Vector3 point) => true;
        public static bool AllowAlertCachedPath(BotOwner bot, IReadOnlyList<Vector3> corners) => true;
    }
}
