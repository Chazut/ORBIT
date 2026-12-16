using Orbit.Navigation;
using UnityEngine;
int n=0;void Check(bool ok,string why){n++;if(!ok)throw new Exception(why);}
var memory=new MemberWaypointRejections();var origin=new Vector3(1,2,3);
Check(memory.Reject(1300,origin,315),"first unreachable pickup recorded");
for(int i=1;i<=28;i++)Check(memory.Contains(1300,origin,315+i*.52f),"raid385 repeated pickup suppressed "+i);
Check(!memory.Reject(1300,origin,329),"retry does not extend cooldown forever");
Check(!memory.Contains(1300,origin,330),"retry eligible after 15s");
memory.Reject(1300,origin,330);
Check(memory.Contains(1300,new(6,2,3),331),"changed approach still observes minimum retry delay");
Check(!memory.Contains(1300,new(6,2,3),333),"changed approach eligible after 5m and three seconds");
memory.Reject(1300,origin,334);var second=new MemberWaypointRejections();Check(!second.Contains(1300,origin,335),"independent member can still loot");
memory.DoorOpened(1300);Check(memory.Contains(1300,origin,335),"unrelated door change does not clear unreachable failure");
memory.Reject(12,origin,330,true);memory.DoorOpened(12);Check(!memory.Contains(12,origin,331),"physical unlock immediately clears door refusal");
var excluded=new HashSet<int>{777};memory.AddTo(excluded,origin,331);Check(excluded.SetEquals(new[]{777,1300}),"union preserves caller excludes");
for(int i=0;i<220;i++)memory.Reject(2000+i,origin,340+i*.003f);
excluded.Clear();memory.AddTo(excluded,origin,341);Check(excluded.Count==192 && excluded.Contains(2219) && !excluded.Contains(2000),"bounded per-member memory");
excluded.Clear();memory.AddTo(excluded,origin,400);Check(excluded.Count==0,"expiry prunes retained entries");
var half=new Vector3(1,1,1);
Check(MineSegmentBox.Intersects(new(-2,0,0),new(2,0,0),half),"crossing route rejected even with both endpoints outside");
Check(!MineSegmentBox.Intersects(new(-2,3,0),new(2,3,0),half),"other floor unaffected");
Check(!MineSegmentBox.Intersects(new(-3,0,0),new(-2,0,0),half),"segment stops before mine");
Check(MineSegmentBox.Intersects(new(0,0,0),new(0,0,0),half),"stationary point inside");
Check(MineSegmentBox.Intersects(new(-2,1,0),new(2,1,0),half),"tangent includes trigger edge");
Check(!MineSegmentBox.Intersects(new(-2,1.01f,0),new(2,1.01f,0),half),"just beyond trigger edge unaffected");
for(int rotation=0;rotation<360;rotation+=15)
{
    MineDirectional.Mines.Clear();var mine=new MineDirectional();MineDirectional.Mines.Add(mine);
    var box=new BoxCollider{isTrigger=true,size=new(2,2,2),center=new(0,1,0)};box.gameObject=mine.gameObject;
    box.transform.position=new(10,12,10);box.transform.Angle=rotation*MathF.PI/180;mine.Colliders.Add(box);
    DirectionalMineSafety.Refresh();
    Check(DirectionalMineSafety.IsInside(new(10,12,10)),"upstairs rotated footprint "+rotation);
    Check(!DirectionalMineSafety.IsInside(new(10,0,10)),"ground below mine unaffected "+rotation);
    Check(DirectionalMineSafety.Blocks(new(6,12,10),new[]{new Vector3(14,12,10)},out _),"full route crosses rotated footprint "+rotation);
    Check(!DirectionalMineSafety.Blocks(new(6,12,16),new[]{new Vector3(14,12,16)},out _),"safe route preserved "+rotation);
    mine.gameObject.activeInHierarchy=false;
    Check(!DirectionalMineSafety.Blocks(new(6,12,10),new[]{new Vector3(14,12,10)},out _),"detonated mine no longer blocks "+rotation);
    mine.gameObject.activeInHierarchy=true;box.enabled=false;
    Check(!DirectionalMineSafety.IsInside(new(10,12,10)),"disabled trigger no longer blocks "+rotation);
    box.enabled=true;Check(DirectionalMineSafety.IsInside(new(10,12,10)),"reenabled trigger blocks again "+rotation);
    DirectionalMineSafety.Clear();Check(!DirectionalMineSafety.IsInside(new(10,12,10)),"raid teardown releases registry "+rotation);
}
Console.WriteLine($"Raid385 safety: {n} production geometry/cooldown checks passed.");
