import os
from pathlib import Path
import hashlib
source = (Path(os.environ['EFT_SOURCE']) / 'PatrolLootPointsData.cs')
text = source.read_text(encoding='utf-8-sig')
def method(name):
    start = text.index(name)
    start = text.rfind('\n', 0, start) + 1
    brace = text.index('{', start)
    depth = 1
    end = brace + 1
    while depth:
        depth += (text[end] == '{') - (text[end] == '}')
        end += 1
    return text[start:end]
fields = text[text.index('public class PatrolLootPointsData'):text.index('\tpublic PatrolLootPointsData(BotOwner owner)')]
fields = fields.replace('public class PatrolLootPointsData : _E180', 'public partial class PatrolLootPointsData : BotData')
parts = [fields, 'public PatrolLootPointsData(BotOwner owner) { _owner = owner; }']
for name in ['CheckWantLeave()', '_E000(EAIDropLootPointCause cause)', 'ComeToLootPoint()', '_E001(AILootPoint lootPoint)',
             'UpdateLootState()', '_E002(AILootPoint aiLootPoint)', '_E003(AILootPoint aiLootPoint', '_E004(AILootPoint aiLootPoint)',
             '_E005()', '_E006(float pTime)', '_E007(InventoryEquipment botEquipment)', '_E008(Item containerItem', 'ResetLootState()']:
    # Select declarations, never calls earlier in the source.
    matches = [line for line in text.splitlines() if name in line and ('private ' in line or 'public ' in line)]
    assert len(matches) == 1, (name, matches)
    m = method(matches[0].strip())
    if name in ['ComeToLootPoint()', 'UpdateLootState()']:
        m = '[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n' + m
    parts.append(m)
output = '\n'.join(parts) + '\n}\n'
# Expose the installed SPT API names for the original decompiled method.
output = output.replace('private enum EAIDropLootPointCause', 'public enum EAIDropLootPointCause')
output = output.replace('private void _E000(', 'public void DropCachedPoint(').replace('_E000(EAIDropLootPointCause.', 'DropCachedPoint(EAIDropLootPointCause.')
for old, new in {'_E07F':'_owner', '_E401.Random':'NativeLootRandom.Range', '_EFBA':'ItemManipulator',
                 '_E754<_EFBF>':'OperationResult', '_E754<_EFD1>':'OperationResult'}.items():
    output = output.replace(old, new)
header = '// Generated from installed-version decompilation. Native loot methods retained; engine APIs are doubles.\n'
header += '// Non-loot methods are omitted, leaving some original fields unused.\n#pragma warning disable CS0169, CS0649\n'
header += '// Source SHA256: ' + hashlib.sha256(source.read_bytes()).hexdigest() + '\n'
header += 'using System.Collections.Generic;\nusing System.Threading.Tasks;\nusing EFT;\nusing EFT.InventoryLogic;\nusing UnityEngine;\n'
Path(__file__).with_name('PatrolLootPointsData.Decompiled.cs').write_text(header + output, encoding='utf-8')
