namespace Orbit.Navigation;

// The doorway probe (OldGasRailGate.Probe.cs) is an in-game diagnostic.
internal sealed partial class OldGasRailGate
{
    private void ProbeDoorway() => _probed = true;
}
