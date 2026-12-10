namespace Orbit.Looting;
internal sealed class LootAccessBlockedException(string collider, float distance, bool retryApproach = false) : System.Exception("Loot target is obstructed")
{
    internal bool RetryApproach => retryApproach;
    internal string Collider => collider;
    internal float Distance => distance;
}
