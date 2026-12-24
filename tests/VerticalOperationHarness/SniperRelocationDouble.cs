using UnityEngine;
namespace Orbit.Systems;
// These operation tests never install a sniper relocation callback.
internal static class SniperReturnRecovery
{
    internal static bool Near(Vector3 from, Vector3 to)
        => Mathf.Abs(from.y - to.y) <= 1f && (from - to).sqrMagnitude <= 625f;
}
