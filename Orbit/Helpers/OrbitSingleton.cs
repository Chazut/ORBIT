#if SPT5
namespace Orbit;

// SPT 5.0: Comfort.Common.Singleton<T> is an IL2CPP generic class. With a managed T (OrbitManager, BotRoster) its
// static constructor throws (TypeInitializationException from Il2CppType lookup), on every access. ORBIT's own
// singletons live here instead; game types (GameWorld, AbstractGame, ...) keep using Comfort.Common.Singleton<T>.
internal static class OrbitSingleton<T> where T : class
{
    internal static T Instance { get; private set; }
    internal static bool Instantiated => Instance != null;
    internal static void Create(T instance) => Instance = instance;

    internal static void Release(T instance)
    {
        if (Orbit.Helpers.Same.Ref(Instance, instance)) Instance = null;
    }
}
#endif
