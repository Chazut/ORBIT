using System.Reflection;
using HarmonyLib;
using Orbit.Brain;
namespace Orbit.Core {
 internal class BotRoster {
  internal Dictionary<EFT.BotOwner,HandoffAgent> Agents=new();
  internal HandoffAgent GetAgent(EFT.BotOwner b)=>b==null?null:Agents.GetValueOrDefault(b);
 }
}
namespace SPT.Reflection.Patching {
 public class PatchPrefixAttribute:Attribute{}
 public class PatchPostfixAttribute:Attribute{}
 public abstract class ModulePatch {
  protected abstract MethodBase GetTargetMethod();
  public void Enable(){var t=GetType();var prefix=t.GetMethod("Prefix");var postfix=t.GetMethod("Postfix");
   new Harmony(t.FullName).Patch(GetTargetMethod(),prefix:prefix==null?null:new HarmonyMethod(prefix),postfix:postfix==null?null:new HarmonyMethod(postfix));}
 }
}
