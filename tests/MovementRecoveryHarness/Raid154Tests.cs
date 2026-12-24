using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
static class Raid154Tests
{
    internal static void Run(Action<bool,string> check)
    {
        var p=new SpawnRescueProgress();
        p.Observe(new(0,-1.25f,0),0);
        check(p.Stalled(30),"stationary spawn can still be rescued");
        p.Observe(new(0,1,0),31);check(!p.Stalled(35),"ascending stairs is progress even at same horizontal position");
        p.Observe(new(0,3.4f,0),37);check(!p.Stalled(43),"Alves reached upper floor, no rescue at42s");
        check(p.Stalled(48),"persistent blockage eventually permits rescue");
        p=new();
        for(int t=0;t<60;t++) p.Observe(new(t%4<2?0:3,0,0),t);
        check(p.Stalled(60),"walking in a loop does not postpone rescue forever");
        var sys=new MovementSystem();var b=new EFT.BotOwner();b.Mover=new(){_owner=b};
        var a=new Agent {Bot=b,Player=new(){Owner=b},IsActive=true,IsDormant=true};
        for(int i=0;i<90;i++) sys._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=i,Position=new(4+i*.6f,0,0)});
        a.Stuck.SpawnIslandWaypointCursor=80;
        NavMesh.Sample=(v,r)=>v;Physics.Blocked=true;
        sys._waypointSystem.Reachable=(from,to)=>to.x==7 || to.x>50;
        check(sys.FindSpawn(a,out var dest)&&dest.x==7,"newly reachable nearby point wins over continued far search");
        sys=new();a.Stuck.SpawnIslandSeenAt=1;a.Stuck.SpawnIslandWaypointCursor=80;
        a.Stuck.SpawnProgress.Observe(new(0,-1.25f,0),1);
        a.Stuck.SpawnIslandDisconnectedSince=30;
        b.Position=new(0,3.4f,0);Time.time=42;sys.Spawn(a,new(){a});
        check(a.Player.Teleports==0&&a.Stuck.SpawnIslandWaypointCursor==0,"actual watchdog cancels stale far search during climb");
        check(a.Stuck.SpawnIslandDisconnectedSince<0,"new floor requires fresh disconnection confirmation");
    }
}
