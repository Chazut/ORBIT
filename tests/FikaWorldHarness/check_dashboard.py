import importlib.util
import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
parser=importlib.util.module_from_spec(spec);sys.modules[spec.name]=parser;spec.loader.exec_module(parser)
def rows(msg):
    return {v['name']:v for v in parser.process_raid([('Info',12,msg)] if msg else [])['validations.json']}
cases={
 'compatible host':'WORLD SYNC: host handshake complete',
 'exit sent':'WORLD SYNC: exit sent id=car status=NotPresent revision=2 peers=1',
 'exit applied':'WORLD SYNC: exit applied id=car status=Countdown revision=1',
 'death pose sent':'WORLD SYNC: death pose sent id=bot net=7 revision=1 peers=1',
 'death pose received':'WORLD SYNC: death pose received id=bot net=7 revision=1',
 'death pose applied':'WORLD SYNC: death pose applied id=bot net=7 correction=333.00m',
 'reconnect snapshot':'WORLD SYNC: native exit snapshot reconciled',
}
for name,msg in cases.items():
    key='Fika world sync: '+name
    assert rows(msg)[key]['status']=='green',key
    assert rows(None)[key]['status']=='grey',key
for msg in ['WORLD SYNC: peer lacks world sync','WORLD SYNC: host lacks world sync','WORLD SYNC: exit update failed: error','WORLD SYNC: packet rejected: error','WORLD SYNC: invalid death pose id=bot','WORLD SYNC: death pose send failed: error','WORLD SYNC: death pose apply failed: error','WORLD SYNC: exit snapshot rejected: error','WORLD SYNC: exit unavailable id=car','WORLD SYNC: update failed: error','EXFIL SYNC: observer failed: error','WORLD SYNC: receiver cleanup failed: error']:
    assert rows(msg)['Fika world sync: failure']['status']=='amber',msg
assert rows(None)['Fika world sync: failure']['status']=='grey'
print('PASS: 27 world synchronization dashboard checks')
