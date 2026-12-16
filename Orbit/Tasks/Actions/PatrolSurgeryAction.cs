using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Tasks.Actions;

internal sealed class PatrolSurgeryAction(AgentData agents, MovementSystem movement) : Task<Agent>(0f)
{
    public override void UpdateScore(int ordinal)
    {
        foreach (var agent in agents.Entities.Values)
            agent.TaskScores[ordinal] = agent.PatrolCare.Surgery.Requested && !agent.IsDormant ? 1f : 0f;
    }

    public override void Update()
    {
        foreach (var agent in ActiveEntities)
            agent.PatrolCare.Surgery.Update(agent, movement, Time.time);
    }

    protected override void Deactivate(Agent agent)
    {
        agent.PatrolCare.Surgery.Cancel();
        agent.PatrolCare.Surgery.ReleaseRoute(agent);
    }
}
