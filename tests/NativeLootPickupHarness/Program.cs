using EFT;
using Orbit.Looting;
int checks=0;void Check(bool b,string why){checks++;if(!b)throw new Exception(why);}
var player=new Player();var m=player.MovementContext;var pickup=new NativeLootPickup(player);
for(int i=0;i<100;i++)pickup.Tick();Check(!pickup.Ready&&!pickup.Started&&m.Starts==0,"moving no-op cannot count as animation");
m.NativeState=m.IdleState;pickup.Tick();Check(pickup.Started&&!pickup.Ready&&m.Starts==1,"idle transition starts native operation");
var old=m.PickupAction;m.OverridenState=null;pickup.Tick();old();Check(!pickup.Ready&&m.Starts==2,"interrupted animation retries and ignores old callback");
m.PickupAction();m.PickupAction=null;Check(pickup.Ready,"only native callback makes pickup ready");pickup.Dispose();pickup.Dispose();Check(m.Ends==1,"owned animation disposed once");
player=new();m=player.MovementContext;m.NativeState=m.IdleState;pickup=new(player);pickup.Tick();old=m.PickupAction;Action other=()=>{};m.PickupAction=other;pickup.Dispose();old();Check(m.Ends==0&&m.PickupAction==other&&!pickup.Ready,"cancel does not stop replacement operation or accept late callback");
player=new();m=player.MovementContext;pickup=new(player);m.OverridenState=new(m,false);pickup.Tick();Check(m.Starts==0,"existing native override retains ownership");pickup.Dispose();Check(m.Ends==0,"no animation to cancel while waiting");
Console.WriteLine($"Native loose pickup: {checks} checks passed.");
