from pathlib import Path
import subprocess
import os
root = Path(__file__).resolve().parents[2]
# BASELINE_REF reproduces the missing queue on the pre-fix swap/move call sites.
ref = os.environ.get('BASELINE_REF')
file = 'Orbit/Looting/WeaponSwap/WeaponSwapper.cs'
text = subprocess.check_output(['git', 'show', f'{ref}:{file}'], cwd=root, text=True, encoding='utf-8') if ref else (root/file).read_text(encoding='utf-8-sig')
def method(name):
    import re
    start = re.search(r'^    (?:private|internal) static [^\n]*?\b' + name + r'\(',text,re.M).start()
    pos = text.index('{', start)
    depth = 1
    end = pos + 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}')
        end += 1
    return text[start:end]
body = '\n'.join(method(name) for name in ('SwapInPlaceAsync', 'MoveIntoSlotAsync', 'WeaponSlotsOf', 'AddWeaponSlot', 'SyncWeaponInfo'))
# Include the actual registration at the network boundary before the simulated transaction starts.
if 'CorpseSwapPatch.Track(swap, ic)' in text:
    start = text.index('var swap = op.Value as SwapResult;')
    stop = text.index('Task<IResult> transaction;', start)
    body += '\nprivate static void TrackSubmittedSwap(Operation op, Controller ic) {\n' + text[start:stop] + '\n}'
else:
    body += '\nprivate static void TrackSubmittedSwap(Operation op, Controller ic) { }'
out = Path(__file__).with_name('Production.Generated.cs')
out.write_text('using EFT; using EFT.InventoryLogic; using Comfort.Common; using Orbit.Core;\nnamespace Orbit.Looting.WeaponSwap;\npublic static partial class WeaponSwapper {\n' + body + '\n}\n', encoding='utf-8')
