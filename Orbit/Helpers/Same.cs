#if SPT5
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime.InteropTypes;

namespace Orbit.Helpers;

// SPT 5.0: one native object can have more than one C# wrapper (a cast or TryCast elsewhere can replace the pooled
// wrapper), so ReferenceEquals on game objects is unreliable. Seen in game: COMET's ReferenceEquals(world, current)
// failed every frame for the same GameWorld. Game objects compare by native pointer; managed objects by reference.
internal static class Same
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Ref(object a, object b)
        => a is Il2CppObjectBase x && b is Il2CppObjectBase y ? x.Pointer == y.Pointer : ReferenceEquals(a, b);
}
#endif
