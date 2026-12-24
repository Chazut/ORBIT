from pathlib import Path
root = Path(__file__).resolve().parents[2]
out = Path(__file__).parent
def method(source, signature):
    start = source.index(signature)
    end = source.index('{', start) + 1
    depth = 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}'); end += 1
    return source[start:end]
handler = (root/'Orbit/Looting/OrbitLootHandler.cs').read_text(encoding='utf-8-sig')
(out/'Cleanup.Generated.cs').write_text('using Comfort.Common;using Orbit.Core;using Orbit.Helpers;namespace Orbit.Looting;public partial class OrbitLootHandler {\n'+method(handler,'    private void UnfreezeBotAfterLootSession()')+'\n}', encoding='utf-8')
