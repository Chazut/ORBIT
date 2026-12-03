class PriceProbe { private object _bot; const float DefaultMinPickupPrice=123; public float Read()=>GetMinPickupPrice();
    private float GetMinPickupPrice()
    {
        var agent = Singleton<BotRoster>.Instance?.GetAgent(_bot);
        if (agent == null) return DefaultMinPickupPrice;
        if (agent.Squad?.Rush?.OwnsMarkedLoot(agent, agent.Objective.Location) == true) return 0f;
        var threshold = Orbit.Tasks.Actions.LootContainerAction.GetOrResolveAgentMiniLootThreshold(agent);
        return threshold > 0f ? threshold : DefaultMinPickupPrice;
    }

}