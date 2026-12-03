using Orbit.Api;
using Orbit.Systems;
using RAID_REVIEW;
using UnityEngine;

partial class Program
{
    static void SourceTests()
    {
        GhostUnit Unit(float position, bool native=false, Squad squad=null)
        {
            var unit=new GhostUnit { Squad=squad };
            var player=new Player { Position=new Vector3(position) };
            if(native) unit.VanillaBots.Add(new NativeBot { GetPlayer=player });
            else unit.Agents.Add(new Agent { Player=player });
            return unit;
        }
        var h=Start(); var a=Unit(0); var b=Unit(300,true); var s=new Squad();
        h.Fight(a,b); h.Tick(s);
        var e=OrbitTelemetry.DrainGhostHearing()[0];
        Check(s.InvestigateNoisePosition.Value.x==0 && e.SourceX==0 && e.Distance==100,
            "300m duel investigates nearby shooter, never midpoint at 150m");
        Check(UnityEngine.Random.Calls==1 && h.Count==1,"two sides share one event and roll");
        var other=new Squad {Id=13}; other.Members[0].Position=new Vector3(230);
        Time.time+=2;h.Tick(other);e=OrbitTelemetry.DrainGhostHearing()[0];
        Check(other.InvestigateNoisePosition.Value.x==300 && e.SourceX==300 && e.Distance==70,
            "opposite listener investigates native shooter on other side of same fight");
        Check(e.NoiseId==1,"both listeners retain same combat identity");

        h=Start();a=Unit(0);b=Unit(300,true);s=new Squad();s.Members[0].Position=new Vector3(140);
        h.Weapon(a.Agents[0].Player,true);h.Fight(a,b);h.Tick(s);e=OrbitTelemetry.DrainGhostHearing()[0];
        Check(e.SourceX==300 && e.Range==350 && e.Distance==160,"inaudible suppressed closer shooter does not win over audible farther shot");
        h=Start();s=new Squad();h.Weapon(a.Agents[0].Player,true);h.Fight(a,b);h.Tick(s);
        var rr=Orbit_Integration.GetGhostHearing("test",9000)[0];
        Check(rr.sourceX==0 && rr.range==120 && rr.distance==100 && rr.simulated==1,
            "suppressed audible source retained through RR conversion");
        Check(Math.Abs(rr.chance-(.6f*(1f-.5f*100f/120f)))<.00001f,"chance uses chosen weapon range");

        h=Start();s=new Squad();h.Weapon(a.Agents[0].Player,true);h.Weapon(b.VanillaBots[0].GetPlayer,true);
        s.Members[0].Position=new Vector3(150);h.Fight(a,b);h.Tick(s);
        Check(UnityEngine.Random.Calls==0 && OrbitTelemetry.DrainGhostHearing()==null,
            "listener beside fictitious midpoint hears neither suppressed shooter out of range");
        h=Start();s=new Squad();a=Unit(0);b=Unit(300,true);
        a.Agents.Add(new Agent {Player=new Player {Position=new Vector3(160)}});
        h.Fight(a,b);h.Tick(s);e=OrbitTelemetry.DrainGhostHearing()[0];
        Check(e.SourceX==160 && e.Distance==60,"nearest squad member can be shooter, not just leader");
        a.Agents[1].Player.Position=new Vector3(999);
        Check(h.Select(new Vector3(100)).Position.x==160,"captured sources survive pooled unit/player movement");
        var before=h.Lookups;
        for(int i=0;i<10000;i++)h.Select(new Vector3(100));
        var bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)h.Select(new Vector3(100));
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        Check(bytes==0 && h.Lookups==before,"cached source selection has no allocations or weapon lookup per poll");
        Console.WriteLine($"Hearing source selection: {bytes} bytes and {h.Lookups-before} weapon lookups for 10000 selections.");

        h=Start();s=new Squad();a=Unit(0);b=Unit(300,true);UnityEngine.Random.Next=1;
        h.Fight(a,b);h.Tick(s);Time.time+=2;s.Members[0].Position=new Vector3(230);h.Tick(s);
        Check(UnityEngine.Random.Calls==1 && OrbitTelemetry.DrainGhostHearing().Count==1,
            "ignored fight cannot reroll when nearer shooter changes");
        h.Fight(Unit(-100),Unit(400,true));Time.time+=2;h.Tick(s);
        Check(h.Count==2 && UnityEngine.Random.Calls==2,"distinct fights sharing centre do not merge sources or rolls");

        h=Start();s=new Squad();a=Unit(0,squad:s);b=Unit(300,true);h.Fight(a,b);h.Tick(s);
        Check(UnityEngine.Random.Calls==0,"source squad cannot investigate own fight");
        h=Start();a=Unit(0);b=Unit(300,true);a.Agents[0].Player.HealthController.IsAlive=false;
        h.Fight(a,b);Check(h.Select(new Vector3(100)).Position.x==300,"dead shooters excluded");
        b.VanillaBots[0].GetPlayer.HealthController.IsAlive=false;h=Start();h.Fight(a,b);
        Check(h.Count==0,"empty fight has no invented midpoint source");
        h=Start();h._hearingEnabled=false;h.Fight(Unit(0),Unit(300));
        Check(h.Count==0 && h.Lookups==0,"disabled hearing captures no sources");

        h=Start();s=new Squad();h.Fight(Unit(0),Unit(300,true),duration:30);
        Time.time+=74;h.Tick(s);Check(UnityEngine.Random.Calls==1,"fight duration plus linger preserved");
        h=Start();s=new Squad();h.Fight(Unit(0),Unit(300,true),duration:30);
        Time.time+=76;h.Tick(s);Check(UnityEngine.Random.Calls==0 && h.Count==0,"expired combat sources removed together");
        h=Start();s=new Squad();h.Fight(Unit(0),Unit(300));h.Tick(s);
        s.InvestigateNoisePosition=null;h.Fight(Unit(-100),Unit(400));Time.time+=2;h.Tick(s);
        Check(UnityEngine.Random.Calls==1,"successful investigation retains 150 second cooldown across fights");
        h=Start();s=new Squad();UnityEngine.Random.Next=1;h.Fight(Unit(0),Unit(300));h.Tick(s);
        h.Fight(Unit(-100),Unit(400));Time.time+=1;h.Tick(s);
        Check(UnityEngine.Random.Calls==1,"new sources retain two second poll interval");
    }
}
