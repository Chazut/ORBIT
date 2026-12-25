using System.Collections.Generic;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Systems;

// A local walking input only. Never assign a new objective or advance the route's corners.
internal sealed class BodySpacing
{
    private float _nextProbe, _until;
    private Vector3 _target;

    internal void Cancel() => _until = 0;

    internal void Defer(float now) { Cancel(); _nextProbe = now + .3f; }

    internal bool Due(float now) => _until > now || now >= _nextProbe;

    internal bool TryStep(Agent agent, List<Agent> bodies, float now, out Vector3 direction)
    {
        direction = default;
        var origin = agent.Position;
        if (_until > now)
        {
            var remaining = _target - origin;
            remaining.y = 0;
            if (remaining.sqrMagnitude > .025f && remaining.sqrMagnitude <= 2.25f)
            {
                direction = remaining.normalized;
                return true;
            }
            Cancel();
        }
        if (now < _nextProbe) return false;
        _nextProbe = now + .35f + .035f * (agent.Id % 5);
        Agent blocker = null;
        float nearest = .8f * .8f;
        foreach (var other in bodies)
        {
#if SPT5
            if (Orbit.Helpers.Same.Ref(agent, other) || other.IsDormant) continue;
#else
            if (ReferenceEquals(agent, other) || other.IsDormant) continue;
#endif
            var delta = origin - other.Position;
            if (Mathf.Abs(delta.y) > .65f) continue;
            float sq = delta.x * delta.x + delta.z * delta.z;
            if (sq >= nearest) continue;
            // Keep the occupied post or active interaction. Otherwise one stable ID yields.
            if (other.IsActive && other.Id > agent.Id && CanYield(other)) continue;
            nearest = sq;
            blocker = other;
        }
        if (blocker == null) return false;

        var away = origin - blocker.Position;
        away.y = 0;
        var forward = agent.Movement.HasPath && (uint)agent.Movement.CurrentCorner < (uint)agent.Movement.Path.Length
            ? agent.Movement.Path[agent.Movement.CurrentCorner] - origin : Vector3.zero;
        forward.y = 0;
        if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
        forward.Normalize();
        var side = new Vector3(forward.z, 0, -forward.x);
        if (Vector3.Dot(side, away) < 0 || nearest < .01f && (agent.Id & 1) != 0) side = side * -1;
        var preferred = nearest > .01f ? away.normalized : side;
        for (int i = 0; i < 4; i++)
        {
            var offset = i == 0 ? preferred : i == 1 ? side : i == 2 ? side * -1 : forward * -1;
            var candidate = origin + offset * 1.1f;
            if (!SquadTravel.TryLane(origin, candidate, out var stand)
                || (stand - origin).sqrMagnitude > 2.25f || Occupied(agent, bodies, stand)) continue;
            var step = stand - origin;
            step.y = 0;
            if (step.sqrMagnitude < .16f) continue;
            _target = stand;
            _until = now + .65f;
            _nextProbe = _until + .25f; // Return normal travel to the mover between attempts.
            direction = step.normalized;
            return true;
        }
        return false;
    }

    internal static bool CanYield(Agent agent)
        => agent.TaskAssignment.Task is Orbit.Tasks.Actions.GuardAction or Orbit.Tasks.Actions.GotoObjectiveAction
            && !agent.Movement.Prone && agent.Objective.Status is not (ObjectiveStatus.Extracting or ObjectiveStatus.Looting)
            && !agent.Bot.Medecine.Using && !agent.Bot.DoorOpener.Interacting;

    private static bool Occupied(Agent agent, List<Agent> bodies, Vector3 stand)
    {
        foreach (var other in bodies)
        {
#if SPT5
            if (Orbit.Helpers.Same.Ref(other, agent) || other.IsDormant) continue;
#else
            if (ReferenceEquals(other, agent) || other.IsDormant) continue;
#endif
            if (Near(stand, other.Position)) return true;
            var spacing = other.Movement.Spacing;
            if (spacing._until > Time.time && Near(stand, spacing._target)) return true;
        }
        return false;
    }

    private static bool Near(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, z = a.z - b.z;
        return Mathf.Abs(a.y - b.y) <= .65f && x * x + z * z < .85f * .85f;
    }
}
