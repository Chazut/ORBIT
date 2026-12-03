from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = Path(__file__).resolve().parent
source = (root / 'Orbit/Systems/WaypointSystem.cs').read_text(encoding='utf-8-sig')
start = source.index('    public bool IsUnavailableLooseLoot(')
end = source.index('    private void RegisterWaypointInCell(', start)
(out / 'WaypointMethods.cs').write_text(
    'using EFT.Interactive; using Orbit.Navigation;\nnamespace Orbit.Systems;\n'
    'public partial class WaypointSystem\n{\n' + source[start:end] + '\n}\n', encoding='utf-8')
if '--baseline' in sys.argv:
    revision = sys.argv[sys.argv.index('--baseline') + 1]
    original = subprocess.check_output(['git', 'show', revision + ':Orbit/Tasks/Actions/LootContainerAction.cs'], cwd=root)
    baseline = out / 'baseline'
    baseline.mkdir(exist_ok=True)
    (baseline / 'LootContainerAction.cs').write_bytes(original)
