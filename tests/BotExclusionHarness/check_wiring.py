from pathlib import Path

root = Path(__file__).resolve().parents[2]
def read(path):
    return (root / path).read_text(encoding='utf-8-sig')
def method(path, marker):
    s = read(path)
    start = s.index(marker)
    end = s.index('{', start)
    depth = 1
    p = end + 1
    while depth:
        depth += (s[p] == '{') - (s[p] == '}')
        p += 1
    return s[end:p]

brain = 'Orbit/Brain/OrbitBrainLayer.cs'
active = method(brain, 'public override bool IsActive()')
assert active.index('IsBotExcluded') < active.index('_agent.IsDormant')
handoff = method(brain, 'private void OnLayerChanged(')
assert handoff.index('IsBotExcluded') < handoff.index('mover.Stop()')
assert 'OnLayerChangedTo -= OnLayerChanged' in handoff
assert handoff.index('_sainCombatActive = sainCombatNow') < handoff.index('IsBotExcluded')
constructor = method(brain, 'public OrbitBrainLayer(')
assert constructor.index('RegisterLayer(') < constructor.index('if (!excluded) AttachAgent()')
assert 'if (_excluded)' in constructor
attach = method(brain, 'private void AttachAgent(')
assert 'ReferenceEquals(_brain, BotOwner.Brain.BaseBrain)' in attach
assert 'AddAgent(BotOwner)' in attach and 'DoorSystem.RegisterBot' in attach
assert 'ActiveLayerName()' not in attach
assert '_brain.CurLayerInfo?.Name()' in attach
assert 'HasAgent(_agent)' in method(brain, 'private void OnDead(')
manager = 'Orbit/Core/OrbitManager.cs'
admission = method(manager, 'public Agent AddAgent(')
assert 'if (BotExclusions.BlocksRegistration(bot)) return null' in admission
assert 'ReferenceEquals(existing.Bot, bot)' in admission
assert 'SquadRegistry.AddAgent(agent)' in admission
update = method(manager, 'public void Update()')
assert update.index('BotExclusions.Tick()') < update.index('StrategyManager.Update()')
assert 'BotExclusions.Forget(bot)' in method(manager, 'private void OnBotRemoved(')
assert 'BotExclusions.Dispose()' in method(manager, 'public void Dispose()')
dormancy = 'Orbit/Systems/DormancySystem.cs'
for marker in ('private bool CanSleep(', 'private void SleepSquad(', 'private void SleepAgent(',
               'private void SleepVanillaGroup(', 'private bool CanVanillaSleep(',
               'private void CollectVanillaGroups(', 'private static bool IsSquadDormant('):
    assert 'IsBotSleepBlocked' in method(dormancy, marker), marker
assert '!Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)' in read('Orbit/Systems/DormancySystem.NativePolicy.cs')
wake = method(dormancy, 'private void WakeAgentWithReason(')
assert wake.index('IsBotExcluded') < wake.index('_movementSystem.MoveToByPath(')
assert 'HasSleepBlockedMember(fight.Winner)' in read(dormancy)
registry = method('Orbit/Core/Registries.cs', 'internal void RemoveAgent(')
assert 'if (cause == AgentRemoval.Death) LootContainerAction.ReevaluateExtractOnDeath' in registry
assert 'else if (cause == AgentRemoval.Detached) LootContainerAction.ReevaluateExtractForSquad' in registry
removed = method(manager, 'private void OnBotRemoved(')
assert 'ReferenceEquals(agent.Bot, bot)' in removed
assert 'agent.ExtractionInProgress ? AgentRemoval.Extracted : AgentRemoval.Death' in removed
assert 'RemoveAgent(agent, cause)' in removed
assert 'SquadRegistry.RemoveAgent(agent, cause)' in method(manager, 'internal void RemoveAgent(')
assert 'public void RemoveAgent(Agent agent) => RemoveAgent(agent, AgentRemoval.Death)' in read(manager)
assert 'GetAssemblies' not in read('Orbit/Core/BotExclusions.cs')
assert 'PbtCheater' not in read('Orbit/Brain/OrbitBrainLayer.cs')
print('Exclusion and enable wiring: integration guards passed.')

assert 'IsBotSleepBlocked' not in read(brain)
assert 'IsBotSleepBlocked' in method(dormancy, 'private GhostWakeReason? WakeReason(')
assert 'TickSleepRestrictions()' in read('Orbit/Core/BotExclusions.cs')
for marker in ('public bool CanSleep(', 'public void Add(', 'public static bool ScheduleBrain(', 'public void Move('):
    assert 'IsBotSleepBlocked' in method('Orbit/Systems/NativeGhostSystem.cs', marker), marker
print('Sleep-only API guards preserve control and cover all Ghost admission paths.')
