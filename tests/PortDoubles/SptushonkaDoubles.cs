// Share the patch base and Harmony adapter between the two reflection namespaces.
#if SPT5
global using TestModulePatch = SPTushonka.Reflection.Patching.ModulePatch;
#else
global using TestModulePatch = SPT.Reflection.Patching.ModulePatch;
#endif
using System;
using System.Reflection;

#if SPT5
namespace SPTushonka.Reflection.Patching
#else
namespace SPT.Reflection.Patching
#endif
{
    public abstract class ModulePatch
    {
        protected abstract MethodBase GetTargetMethod();
        public MethodBase TargetForTests() => GetTargetMethod();
        // A harness that drives real Harmony patches sets this (SPTushonka patches prefix/postfix on Enable).
        public static Action<ModulePatch> OnEnable;
        public void Enable() => OnEnable?.Invoke(this);
        public void Disable() { }
    }

    [AttributeUsage(AttributeTargets.Method)] public sealed class PatchPrefixAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class PatchPostfixAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class PatchTranspilerAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class PatchFinalizerAttribute : Attribute { }
}
