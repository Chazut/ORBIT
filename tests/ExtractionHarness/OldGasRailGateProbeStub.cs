namespace Orbit.Navigation;

// The doorway probe (OldGasRailGate.Probe.cs) is an in-game diagnostic, and the static shut-leaf switch
// (OldGasRailGate.StaticLeaf.cs) works on scene colliders: the harness has no scene for either.
internal sealed partial class OldGasRailGate
{
    private void ProbeDoorway() => _probed = true;
    private bool _staticLeafOff;
    private void SyncStaticLeaf() => _staticLeafOff = Open;
}
