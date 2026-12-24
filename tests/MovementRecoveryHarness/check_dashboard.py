import importlib.util, sys
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'dashboard'))
spec=importlib.util.spec_from_file_location('parser',root/'dashboard/parse_log.py')
p=importlib.util.module_from_spec(spec);spec.loader.exec_module(p)
def evaluate(bodies):
    return {v['name']:v for v in p.process_raid([('Info',i,b) for i,b in enumerate(bodies)])['validations.json']}
cases={
    'Ghost groups: newcomers joined sleeping members':'GHOST GROUP JOIN: 2 members joined sleeping group (Sever +2); existing Ghost state preserved',
    'Movement: return to a validated anchor':'Agent(Id: 5) movement recovery: returned to validated NavMesh anchor from=(1,132,1) to=(1,0,1)',
    'Movement: failed rescue searches backed off':'Agent(Id: 5) idle-island rescue: no connected navmesh point within 45m; backing off before another local search',
    'Movement: off-mesh combat handoff protected':'Agent(Id: 5) combat handoff outside NavMesh: native route cleared, invalid recovery anchor rejected',
}
cases.update({
 'Movement: persistent stall repath':'MOVEMENT PROGRESS: Agent(Id: 2) action=repath assists=4 position=(0,0,0) target=(5,0,0) revision=2 objective=test',
 'Movement: nearby escape searched':'Agent(Id: 2) local escape search: next=32/160 sampled=32 surface=8 safety=0 route=24 ground=0 complete=False',
 'Movement: nearby escape placed':'Agent(Id: 2) local escape rescue: teleported 4.0m from=(0,0,0) to=(4,0,0) alternateFloor=False',
 'Movement: nearby floor escape placed':'Agent(Id: 2) local escape rescue: teleported 5.2m from=(0,6,0) to=(2,1,0) alternateFloor=True',
 'Squad: failed selection backed off':'Squad(id: 0) dispatch backoff: no eligible objective, retry in 5.0s',
 'Movement: obsolete path jobs discarded':'Agent(Id: 2) path job discarded: obsolete revision=1 current=4 ready=True origin=(0,0,0) target=(90,0,0)',
 'Movement: rescue route rebuilt':'Agent(Id: 2) movement recovery: new route from landing=(4,0,0) target=(90,0,0) revision=4',
 'Movement: spawn rescue candidate batches':'Agent(Id: 2) spawn-island candidates: total=85 start=40 tested=2 next=42 mesh=0 height=0 range=0 occupied=0 visible=0 unreachable=1 recent=0 found=True',
})
for reason in ['floor','line-of-sight','distance']:
 cases[f'Arrival: stopped with {reason} refusal']=f'Agent(Id: 0) stopped outside Waypoint arrival radius (1.3m / 1.0m), reason={reason} botY=9.64 targetY=10.45: failing objective to unblock re-dispatch'
checks=0
for label,line in cases.items():
    assert evaluate([])[label]['status']=='grey';checks+=1
    result=evaluate([line])[label];assert result['status']=='green' and result['count']==1;checks+=1
for prefix in ['NATIVE','ORBIT']:
    for state,label in [('ready','Awake bots: prolonged grenade avoidance'),('unavailable','Awake bots: grenade diagnostic unavailable')]:
        result=evaluate([f'{prefix} AWAKE GRENADE: egbog [id] stillFor=30.0s sain={state} reaction=Retreat'])[label]
        assert result['status']=='amber' and result['count']==1;checks+=1
print(f'Raid125 dashboard: {checks} checks passed.')

for reason in ['floor','line-of-sight','distance']:
 assert p.STUCK_PAT.search(cases[f'Arrival: stopped with {reason} refusal']);checks+=1
for text in ['blacklisting Waypoint after 3 arrival failures','blacklisting Waypoint after 3 consecutive arrival failures']:
 assert p.CONSECUTIVE_FAIL.search(text);checks+=1
print(f'With raid150 diagnostic formats: {checks} dashboard checks passed.')

for label, body, status in [
 ('physical landing placed', 'X placed source=wake from=(0,0,0)', 'green'),
 ('physical landing stable', 'X stable source=wake at=(0,0,0)', 'green'),
 ('unsafe landing rejected', 'X rejected source=wake reason=no-physical-floor', 'green'),
 ('landing fell or stayed unsupported', 'X fell after source=wake now=(0,-5,0)', 'amber'),
 ('landing fell or stayed unsupported', 'X unconfirmed source=wake at=(0,0,0)', 'amber'),
 ('landing local recovery', 'X local recovery source=wake attempt=1', 'green'),
 ('landing watch error', 'watch cancelled reason=InvalidOperationException', 'amber'),
]:
 label='Movement: '+label
 assert evaluate([])[label]['status']=='grey';checks+=1
 result=evaluate(['GROUND PLACEMENT: '+body])[label]
 assert result['status']==status and result['count']==1;checks+=1
print(f'With RC4 placement diagnostics: {checks} dashboard checks passed.')
for label, body in [
 ('Native Ghost: dead leader relationship repaired', 'NATIVE GHOST FOLLOWER: Svinec released dead leader; promoted=False rejoined=True'),
 ('Quest: unreachable main retired', "Squad(id: 4) Quest main 'quest_city_trotil1' retired after repeated arrival failures; attraction removed, quest not completed"),
]:
 assert evaluate([])[label]['status']=='grey';checks+=1
 result=evaluate([body])[label];assert result['status']=='green' and result['count']==1;checks+=1
for reason in ['quest-navmesh','quest-floor','quest-route','quest-geometry']:
 body=f'Agent(Id: 0) stopped outside Waypoint arrival radius (1.3m / 1.0m), reason={reason} botY=2.40 targetY=2.40: failing objective to unblock re-dispatch'
 assert evaluate([body])[f'Arrival: stopped with {reason} refusal']['count']==1;checks+=1
assert p.LOS_BLOCKED.search('blacklisting Quest after 10s of blocked arrival (reason=quest-geometry)');checks+=1
print(f'With raid151 recovery diagnostics: {checks} dashboard checks passed.')

for label, body in [
 ('Movement: local handoff without teleport', 'Agent(Id: 2) movement handoff: local navigation seeded without teleport'),
 ('Movement: unsupported handoff without teleport', 'Agent(Id: 2) movement handoff: no supported local navigation point, native route cleared without teleport'),
 ('Doors: rejected assignment discarded', 'Squad(id: 7) locked-door assignment rejected: Waypoint(515), FAILED force-unlock roll on door room (45%); excluded while locked'),
 ('Door carver opened, stays Locked', 'Squad(id: 7) granted force-unlock on door room (instance 4) for Waypoint(515): intermediate (0.45); navmesh carver opened, door stays Locked until a bot arrives'),
 ('Carver-open: no NavMeshDoorLink found', 'Squad(id: 7) granted force-unlock on door room (instance 4) for Waypoint(515): intermediate (0.45); NO NavMeshDoorLink found, carver not opened, POI may stay unreachable'),
]:
 assert evaluate([])[label]['status']=='grey';checks+=1
 assert evaluate([body])[label]['count']==1;checks+=1
print(f'With raid153 handoff and door diagnostics: {checks} dashboard checks passed.')

for label,body in [
 ('Movement: ordinary landing retained','GROUND PLACEMENT: X placed source=wake from=(0,0,0) corrected=False'),
 ('Movement: confirmed-fall placement','GROUND PLACEMENT: X placed source=anchor-return corrected=True'),
 ('Ghost spawn: initial contact deferred','GHOST SPAWN: Kollontay deferred initial AI contact with ixcetotis for first sleep poll'),
 ('Native Ghost: stale patrol action refreshed','NATIVE GHOST DECISION: guard refreshed stale SAIN action in FollowerPatrolLayer to followerPatrol'),
]:
 assert evaluate([])[label]['status']=='grey';checks+=1
 assert evaluate([body])[label]['count']==1;checks+=1
print(f'With raid154 diagnostics: {checks} dashboard checks passed.')

label='Ghost spawn: proximity wake deferred'
body='GHOST SPAWN: Kondor deferred proximity wake during group initialization'
assert evaluate([])[label]['status']=='grey';checks+=1
assert evaluate([body])[label]['count']==1;checks+=1
print(f'With raid155 initialization diagnostics: {checks} dashboard checks passed.')

for label,body,status in [
 ('Movement: refused wake height recovered','GROUND PLACEMENT: X placed source=wake-validated from=(0,-1.12,0) corrected=False','green'),
 ('Movement: wake validation deferred','GROUND PLACEMENT: X wake validation deferred from=(0,-1.12,0) surface=(0,0,0) reason=no-physical-floor','amber'),
 ('Movement: fall recovery deferred','GROUND PLACEMENT: X recovery deferred source=wake-pending reason=blocked-probe','amber'),
]:
 assert evaluate([])[label]['status']=='grey';checks+=1
 result=evaluate([body])[label];assert result['status']==status and result['count']==1;checks+=1
assert evaluate(['GROUND PLACEMENT: X placed source=wake-validated corrected=False'])['Movement: ordinary landing retained']['count']==0;checks+=1
print(f'With raid165 wake/fall diagnostics: {checks} dashboard checks passed.')

for label in ('Movement: spawn rescue reference accepted','Movement: spawn rescue bot reference used'):
 assert evaluate([])[label]['status']=='grey';checks+=1
 result=evaluate(['Agent(Id: 1) spawn-island reference: selected=bot name=External from=(100,0,0) raw=(100,0.3,0) landing=(20,0,0) queries=2'])[label]
 assert result['status']=='green' and result['count']==1;checks+=1
human=evaluate(['Agent(Id: 1) spawn-island reference: selected=human name=Human from=(100,0,0) landing=(20,0,0) queries=1'])
assert human['Movement: spawn rescue reference accepted']['count']==1;checks+=1
assert human['Movement: spawn rescue bot reference used']['count']==0;checks+=1
new=evaluate(['Agent(Id: 1) spawn-island candidates: total=61 start=0 tested=1 next=1 mesh=0 height=0 range=0 occupied=0 visible=0 unreachable=0 recent=0 found=True references=3 queries=2 partial=1 invalid=0 referenceMesh=0 referenceUnavailable=0'])
assert new['Movement: spawn rescue candidate batches']['count']==1;checks+=1
print(f'With raid246 spawn reference diagnostics: {checks} dashboard checks passed.')

for label,body,status in [
 ('Movement: rescue awaiting travel','RESCUE VERIFY: pending source=local-escape landing=(2,0,0) failures=0','green'),
 ('Movement: rescue travel confirmed','RESCUE VERIFY: confirmed objective=10 target=(100,0,0) travelled=3.2m failures=0','green'),
 ('Movement: rescue without progress backed off','RESCUE VERIFY: no-progress objective=-1 status=None travelled=0.0m failures=1 retryIn=30s','amber'),
 ('Movement: rescue objective route rejected','RESCUE VERIFY: route-rejected objective=10 target=(100,0,0) path=PathPartial','amber'),
]:
 assert evaluate([])[label]['status']=='grey';checks+=1
 result=evaluate([body])[label];assert result['status']==status and result['count']==1;checks+=1
assert evaluate(['Agent(Id: 2) local escape rescue: teleported 2.0m alternateFloor=False'])['Movement: rescue travel confirmed']['count']==0;checks+=1
print(f'With raid299 travel verification: {checks} dashboard checks passed.')

label='Movement: persistent stall failed route'
assert evaluate([])[label]['status']=='grey';checks+=1
result=evaluate(['MOVEMENT PROGRESS: Agent(Id: 7) action=failed-route assists=4 position=(-245,-4,-302) target=(-251,4,-327) revision=8 objective=Loot'])[label]
assert result['status']=='amber' and result['count']==1;checks+=1
print(f'With raid399 bounded travel failure: {checks} dashboard checks passed.')

for label,action,status in [('completed owned animation released','release-owned-animation state=Open','green'),('completion release failed','release-failed error=test','amber')]:
 label='Doors: '+label
 assert evaluate([])[label]['status']=='grey'
 result=evaluate(['DOOR COMPLETION: Agent(Id: 2) door=gate action='+action])[label]
 assert result['status']==status and result['count']==1
print('Raid401 completion diagnostics: 4 checks passed.')

for label,line in [('Movement: retry awaits replacement path','MOVEMENT RETRY: Agent(Id: 2) action=queued retry=1 revision=4 target=(5,0,0) status=Moving'),('Doors: unrelated animation protected','DOOR COMPLETION: Agent(Id: 2) door=gate action=release-skipped reason=combat')]:
 assert evaluate([])[label]['status']=='grey'
 result=evaluate([line])[label];assert result['count']==1 and result['status']=='green'
print('Raid401 retained retry and protected interaction: 4 checks passed.')
