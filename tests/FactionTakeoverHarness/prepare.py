from pathlib import Path
import re
root=Path(__file__).resolve().parents[2]
out=Path(__file__).resolve().parent
def block(text,pattern):
    match=re.search(pattern,text,re.M)
    assert match,pattern
    pos=text.index('{',match.start())+1
    depth=1
    while depth:
        depth+=(text[pos]=='{')-(text[pos]=='}');pos+=1
    return text[match.start():pos]
source=(root/'Orbit/Brain/OrbitBrainLayer.cs').read_text(encoding='utf-8-sig')
start=source.index('    private static readonly HashSet<string> _excludedRoleSubstrings')
end=source.index('    public OrbitBrainLayer(')
fields = source[start:source.index('\n', source.index('internal static bool LegacyUntarHunts', start))]
policy = source[source.index('    public static void AddExcludedRoleSubstring', start):end]
(out/'Policy.Generated.cs').write_text('using EFT; using Orbit.Helpers;\nnamespace Orbit.Brain; public partial class OrbitBrainLayer {\n'+fields + policy+'\n}',encoding='utf-8')
source=(root/'Orbit/Helpers/ServerConfig.cs').read_text(encoding='utf-8-sig')
(out/'Config.Generated.cs').write_text('using System.Text.Json.Serialization;\n#if !SPT5\nusing Newtonsoft.Json;\n#endif\nnamespace Orbit.Helpers; public static class ServerConfig {\n'+block(source,r'^    public sealed class FactionsSection')+'\n}',encoding='utf-8')
source=(root/'Orbit/Helpers/BotTypeUtils.cs').read_text(encoding='utf-8-sig')
methods=[]
for name in ['IsScav','IsGoon','IsCultist','IsBloodhound','IsRaider','IsBlackDivision','IsRuaf']:
    match=re.search(r'    public static bool '+name+r'\([^;]+;',source)
    assert match,name
    methods.append(match.group())
(out/'Types.Generated.cs').write_text('using EFT;\nnamespace Orbit.Helpers; public static class BotTypeUtils {\n'+'\n'.join(methods)+'\n}',encoding='utf-8')
