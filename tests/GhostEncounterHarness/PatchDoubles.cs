using System.Reflection;
using System.Runtime.CompilerServices;
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace Orbit.Core { public class OrbitManager { public Orbit.Systems.DormancySystem DormancySystem; } }
namespace SPT.Reflection.Patching
{
    [AttributeUsage(AttributeTargets.Method)] public class PatchPrefixAttribute : Attribute { }
    public abstract class ModulePatch
    {
        protected abstract MethodBase GetTargetMethod();
        public void Enable()
        {
            var prefix=GetType().GetMethods().Single(x=>x.GetCustomAttribute<PatchPrefixAttribute>()!=null);
            new HarmonyLib.Harmony(GetType().FullName).Patch(GetTargetMethod(),prefix:new HarmonyLib.HarmonyMethod(prefix));
        }
    }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy { public EnemyInfo EnemyInfo { get; set; } }
    public class SAINEnemyController
    {
        private Enemy _goal;
        public int Changes;
        public Enemy GoalEnemy
        {
            [MethodImpl(MethodImplOptions.NoInlining)] get=>_goal;
            [MethodImpl(MethodImplOptions.NoInlining)] private set { _goal=value;Changes++; }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ChooseEnemy(Enemy value)
        {
            GoalEnemy=value;
            if(value!=null)value.EnemyInfo.Owner.Memory.GoalEnemy=GoalEnemy?.EnemyInfo;
        }
    }
}
