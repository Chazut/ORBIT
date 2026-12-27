from pathlib import Path
import sys
root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[2]
text = (root / 'Orbit/Entities/AgentComponents.cs').read_text(encoding='utf-8-sig')
start = text.rindex('#if SPT5', 0, text.index('public struct AreaSweepHandle'))
end = text.index('public enum LookType')
Path(__file__).with_name('Components.Generated.cs').write_text(
    'using Unity.Jobs; using Unity.Collections; using UnityEngine; using Orbit.Navigation;\nnamespace Orbit.Entities;\n' + text[start:end], encoding='utf-8')
