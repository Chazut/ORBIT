import os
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
native = (Path(os.environ['EFT_SOURCE']) / 'PatrollingData.cs').read_text(encoding='utf-8-sig')
unpause = method(native, '\tpublic void Unpause()')
(out/'Native.Generated.cs').write_text('public partial class PatrollingData {\n[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n'+unpause+'\n}', encoding='utf-8')
handler = (root/'Orbit/Looting/OrbitLootHandler.cs').read_text(encoding='utf-8-sig')
(out/'Cleanup.Generated.cs').write_text('using Comfort.Common;using Orbit.Core;namespace Orbit.Looting;public partial class OrbitLootHandler {\n'+method(handler,'    private void UnfreezeBotAfterLootSession()')+'\n}', encoding='utf-8')
