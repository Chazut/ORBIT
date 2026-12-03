import sys
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
import parse_log as p
def rows(lines):
    return {r['name']:r for r in p.process_raid([('Info',i,l) for i,l in enumerate(lines)])['validations.json']}
cases={
    'Diagnostics: logging settings': 'LOG SETTINGS: reason=export quiet=True configured=[Info, Debug, Warning, Error] effective=[Warning, Error] performance=False',
    'Diagnostics: RR transfer failures': 'RR EXPORT: endpoint=/api/raids/id/positions attempt=1 phase=body success=False bytes=10 seconds=30.0 error=body timeout',
    'Diagnostics: RR positions missing': 'RR EXPORT: raid=id status=Partial positions=Missing files=13 bytes=123 warnings=2',
    'Movement: ORBIT jump requests': 'MOVEMENT JUMP: Agent(Id: 5) phase=request source=orbit-soft-stuck mode=observe state=Run',
    'Movement: observed jumps': 'MOVEMENT JUMP: Agent(Id: 5) phase=begin source=unattributed mode=observe state=Jump',
    'Movement: jump outcomes': 'MOVEMENT JUMP: Agent(Id: 5) phase=end source=orbit-soft-stuck reason=state-Run observed=True seconds=1.2 mode=observe distance=0.5',
    'Movement: unstuck attempts': 'MOVEMENT UNSTUCK: Agent(Id: 5) action=vault-request source=orbit-soft-stuck seconds=1.5',
}
empty=rows([])
for name,line in cases.items():
    assert empty[name]['status']=='grey'
    result=rows([line])
    assert result[name]['count']==1
    for other in cases:
        if other!=name: assert result[other]['count']==0
assert rows(['RR EXPORT: endpoint=/api/raids/id/positions attempt=2 phase=complete success=True bytes=123'])['Diagnostics: RR transfer failures']['count']==0
assert rows(['RR EXPORT: raid=id status=Included positions=Included files=14'])['Diagnostics: RR positions missing']['count']==0
print('PASS 58 jump/export/settings dashboard checks')
