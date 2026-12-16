using UnityEngine;

namespace Orbit.Navigation;

// A new corpse, looter or dispatch must not renew an isolated member's wait.
internal sealed class EscortProgress
{
    private Vector3 origin;
    private float since = -1f, retryAt = -1f;

    internal bool Released(Vector3 position, float now)
    {
        if (since < 0f) return false;
        if (now < since || (position-origin).sqrMagnitude >= 25f || retryAt >= 0f && now >= retryAt)
        {
            since = retryAt = -1f;
            return false;
        }
        if (retryAt >= 0f) return true;
        if (now-since < 8f) return false;
        retryAt = now + 45f;
        return true;
    }

    internal void Waiting(Vector3 position, float now)
    {
        if (since >= 0f) return;
        origin = position;
        since = now;
    }

    internal void Reachable() => since = retryAt = -1f;
}
