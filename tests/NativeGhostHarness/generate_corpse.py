import os
from pathlib import Path
import hashlib,re
p=Path(__file__).parent
src=(Path(os.environ['EFT_SOURCE']) / 'BotDeadBodyWork.cs')
s=src.read_text(encoding='utf-8-sig')
s=s.replace('public class BotDeadBodyWork : _E180','public partial class BotDeadBodyWork : BotData')
s=s.replace(': base(owner)', ': base()').replace('float b = 0.3f;', '_owner = owner; float b = 0.3f;')
s=s.replace('private float _E000 =>','private float LookPeriod =>').replace('this._E000','this.LookPeriod')
s=s.replace('private bool _E001\n','private bool FinishedLook\n').replace('this._E001','this.FinishedLook')
for a,b in {'_E07F':'_owner','_E09D':'CorpseData','_E401':'CorpseRandom','_E088':'CorpseMath','_E400':'CorpseMath','_E28A':'CorpsePath','_E3B0':'CorpseMath','_EFBA':'ItemManipulator','_E754<_EFD1>':'OperationResult','_E754<_EFBF>':'OperationResult','_E374':'ItemSize','_EF5C':'ExcludedItem'}.items():s=s.replace(a,b)
s=s.replace('public void ManualUpdate()', '[MethodImpl(MethodImplOptions.NoInlining)]\n\tpublic void ManualUpdate()')
header='// Native corpse state machine from installed EFT decompilation; engine APIs are doubles.\n// SHA256: '+hashlib.sha256(src.read_bytes()).hexdigest()+'\n#pragma warning disable CS0169, CS0649\n'
(p/'BotDeadBodyWork.Decompiled.cs').write_text(header+s,encoding='utf-8')
