using System.Reflection;
using HarmonyLib;
using Orbit.Brain;
namespace Orbit.Core {
 internal class BotRoster {
  internal Dictionary<EFT.BotOwner,HandoffAgent> Agents=new();
  internal HandoffAgent GetAgent(EFT.BotOwner b)=>b==null?null:Agents.GetValueOrDefault(b);
 }
}
internal static class HarmonyAdapter
{
    internal static void Install(SPTushonka.Reflection.Patching.ModulePatch patch)
    {
        var type = patch.GetType();
        var prefix = type.GetMethod("Prefix");
        var postfix = type.GetMethod("Postfix");
        new Harmony(type.FullName).Patch(patch.TargetForTests(),
            prefix == null ? null : new HarmonyMethod(prefix),
            postfix == null ? null : new HarmonyMethod(postfix));
    }
}
