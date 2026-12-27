from pathlib import Path
import re
root = Path(__file__).resolve().parents[2]
out = Path(__file__).resolve().parent
def extract(text, pattern):
    m = re.search(pattern, text, re.M)
    assert m, pattern
    start = text.index('{', m.start())
    end, depth = start + 1, 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}')
        end += 1
    return text[m.start():end]
source = (root/'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
parts = [extract(source, r'^    (?:public|private) [^\n=]+?\b'+m+r'\([^\n]*\)\s*\n    \{') for m in ['Update','ReleaseFightPins']]
(out/'Lifecycle.Generated.cs').write_text('using EFT; using Orbit.Entities; using Orbit.Helpers; using UnityEngine;\nnamespace Orbit.Systems; public partial class DormancySystem {\n'+'\n'.join(parts)+'\n}', encoding='utf-8')
source = (root/'Orbit/Helpers/ServerConfig.cs').read_text(encoding='utf-8-sig')
cfg = extract(source, r'^    public sealed class GhostModeSection')
(out/'Config.Generated.cs').write_text('#if SPT5\nusing System.Text.Json.Serialization;\n#else\nusing Newtonsoft.Json;\n#endif\nnamespace Orbit.Helpers; public static class ServerConfig {\n'+cfg+'\n}', encoding='utf-8')
with (out/'Lifecycle.Generated.cs').open('a', encoding='utf-8') as file:
    file.write('internal static class AwakeVisionDiagnostics { internal static void PollAirdropGuards(List<Agent> agents) { } }')
