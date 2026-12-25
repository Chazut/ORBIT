using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

internal struct AirdropAmbushWatch
{
    internal const int Lanes = 3;
    private int _lane;
    private int _misses;
    private bool _checkAbove;

    // Test the opposite edge and both sides. A ray to the crate itself can
    // stop on the lid without showing any of the ground where someone could loot.
    internal static bool Clear(Vector3 feet, Vector3 eye, Vector3 drop, int lane, out Vector3 target)
    {
        target = default;
        var near = feet - drop;
        near.y = 0;
        if (near.sqrMagnitude < 1f) return false;
        near.Normalize();
        var side = new Vector3(-near.z, 0, near.x);
        var offset = lane == 0 ? near * -1.25f : side * (lane == 1 ? 2f : -2f);
        if (!NavMesh.SamplePosition(drop + offset, out var ground, .9f, NavMesh.AllAreas)
            || Mathf.Abs(ground.position.y - drop.y) > 1f) return false;
        target = ground.position + Vector3.up * 1.05f;
        var mask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.Foliage;
        return !Physics.Linecast(eye, target, mask, QueryTriggerInteraction.Collide);
    }

    // One lane per guard tick. Stand only after a higher eye would restore
    // visibility, then verify the approaches from the actual animated head.
    internal bool Watch(Agent agent, Vector3 drop)
    {
        var guard = agent.Guard;
        var feet = agent.Position;
        var eye = agent.Player.PlayerBones.Head.position;
        bool crouched = agent.Movement.Pose < .5f;
        // After a ghost wake the head bone can still report standing height.
        if (crouched && eye.y > feet.y + 1.05f)
            eye = feet + Vector3.up * 1.05f;
        bool tryStanding = crouched && (_checkAbove || _misses >= Lanes);
        _checkAbove = false;
        var origin = tryStanding ? feet + Vector3.up * 1.6f : eye;
        if (Clear(feet, origin, drop, _lane, out var target))
        {
            _misses = 0;
            if (tryStanding)
            {
                MovementSystem.ResetGait(agent, pose: 1f);
                guard.WatchTimeout = Time.time + .8f;
                return true;
            }
            var bearing = (target - (feet + Vector3.up)).normalized;
            if (agent.Look.Type != LookType.Direction || agent.Look.Target is not Vector3 previous
                || (previous - bearing).sqrMagnitude > .0001f)
                LookSystem.LookToDirection(agent, bearing, 90f);
#if SPT5
            guard.WatchTimeout = Time.time + UnityEngine.Random.Range(3f, 8f);
#else
            guard.WatchTimeout = Time.time + Random.Range(3f, 8f);
#endif
            _lane = (_lane + 1) % Lanes;
            return true;
        }

        guard.WatchTimeout = Time.time + .1f;
        // A clear flank does not mean the drop itself can be watched. Prefer
        // looking over a low obstacle, without cycling back into a crouch.
        if (crouched && !tryStanding && _lane == 0)
        {
            _checkAbove = true;
            return true;
        }
        _lane = (_lane + 1) % Lanes;
        if (++_misses < (crouched ? Lanes * 2 : Lanes)) return true;
        _misses = 0;
        guard.WatchTimeout = Time.time + 4f;
        return false;
    }
}
