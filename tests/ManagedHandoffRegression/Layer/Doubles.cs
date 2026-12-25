global using Il2CppSystem = global::System;
using Orbit.Interop;

namespace DrakiaXYZ.BigBrain.Brains
{
    public static class BrainManager { }
}

namespace EFT
{
    public sealed class BotOwner { public string ProfileId = "test"; }
}

public enum BotLogicDecision { Previous, Combat, PostCombat, Orbit, Danger }
public class CoreActionResultParams { }
public readonly record struct AICoreActionResult<T, U>(T Action);
public class AICoreLayer<T>
{
    public T Action;
    public int Polls, Updates;
    public bool Eligible = true;
    public virtual bool ShallUseNow() { Polls++; return Eligible; }
    public virtual AICoreActionResult<T, CoreActionResultParams>? Update(AICoreActionResult<T, CoreActionResultParams>? previous)
    {
        Updates++;
        if (previous == null) throw new Exception("Previous decision not forwarded");
        return new AICoreActionResult<T, CoreActionResultParams>(Action);
    }
}

public class AICoreStrategy<T>
{
    public List<AICoreLayer<T>> _activeLayers = new();
    public AICoreLayer<T> CurLayer;
    public Action<AICoreLayer<T>> OnLayerChangedToField;
    public AICoreActionResult<T, CoreActionResultParams>? Update(AICoreActionResult<T, CoreActionResultParams> prevResult)
        => throw new InvalidOperationException("The native update is outside this test");
}

public class BaseBrain : AICoreStrategy<BotLogicDecision> { public EFT.BotOwner _owner = new(); }
public class ExfiltrationLayer : AICoreLayer<BotLogicDecision> { }
public class PatrolStayAtPositionLayer : AICoreLayer<BotLogicDecision> { }
public class AvoidDangerLayer : AICoreLayer<BotLogicDecision> { }
public class BoarAvoidDangerLayer : AICoreLayer<BotLogicDecision> { }

namespace Orbit.Interop
{
    [Flags] internal enum HandoffCapabilities { None = 0, Encounters = 1, Treatment = 2, Recovery = 4 }
}

namespace Orbit
{
    internal static class Plugin { internal static readonly Handoff TacticalHandoff = new(); }
    internal sealed class Handoff
    {
        public bool Standalone;
        public HandoffCapabilities Capabilities = HandoffCapabilities.Encounters;
        public HandoffCapabilities For(string id) => Capabilities;
    }
}

namespace Orbit.Patches
{
    internal static class BypassGate
    {
        public static BaseBrain Owned;
        public static bool IsManaged(EFT.BotOwner bot, BaseBrain brain) => bot != null && brain == Owned;
    }
}
