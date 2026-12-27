using System;
using System.Globalization;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;
using Orbit.Tasks.Actions;
using EFT.Interactive;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

static class Program
{
    static int Checks;
    static void Check(bool ok,string why){Checks++;if(!ok)throw new Exception(why);}
    static void Main()
    {
        Doors(); Guards(); PoolLimits(); Timings();
        Check(Allocations.Live==0,"all native buffers disposed");
        Console.WriteLine($"{Checks} checks passed using production door, guard, pool and timing code with engine doubles.");
    }
    static void Doors()
    {
        Physics.Reset();PhysicsExtensions.Pairs.Clear();PhysicsExtensions.Writes=0;
        var doors=Enumerable.Range(0,300).Select(i=>new Door{DoorState=i<60?EDoorState.Open:EDoorState.Shut}).ToArray();
        UnityEngine.Object.World=doors;var system=new DoorSystem();var bot=new Collider();var pom=new Collider();
        system.RegisterBot(bot,pom);
        Check(Physics.Writes==120,"only open doors need two writes at spawn");
        Check(PhysicsExtensions.Writes==60,"only changed native pairs written");
        Physics.Writes=PhysicsExtensions.Writes=0;system.ResyncBot(bot,pom);
        Check(Physics.Writes==0&&PhysicsExtensions.Writes==0,"unchanged resync performs zero writes");
        Physics.Reset();system.ResyncBot(bot,pom);
        Check(Physics.Writes==120&&PhysicsExtensions.Writes==0,"wake restores physics without redundant bookkeeping");
        foreach(var door in doors)
        {
            var expected=door.DoorState==EDoorState.Open;
            Check(Physics.GetIgnoreCollision(bot,door.Collider)==expected,"bot collision after wake");
            Check(Physics.GetIgnoreCollision(pom,door.Collider)==expected,"POM collision after wake");
        }
        Physics.Reset();doors[0].Change(EDoorState.Shut);doors[100].Change(EDoorState.Open);
        system.ResyncBot(bot,pom);
        Check(!Physics.GetIgnoreCollision(bot,doors[0].Collider)&&!PhysicsExtensions.GetIgnoreCollision(bot,doors[0].Collider),"closed while asleep restored");
        Check(Physics.GetIgnoreCollision(bot,doors[100].Collider)&&PhysicsExtensions.GetIgnoreCollision(bot,doors[100].Collider),"opened while asleep restored");
        // Another writer changed physical state without native bookkeeping.
        Physics.IgnoreCollision(bot,doors[250].Collider,true);Physics.IgnoreCollision(pom,doors[250].Collider,true);
        PhysicsExtensions.Writes=0;system.ResyncBot(bot,pom);
        Check(!Physics.GetIgnoreCollision(bot,doors[250].Collider)&&!Physics.GetIgnoreCollision(pom,doors[250].Collider),"physical divergence corrected for closed door");
        Check(PhysicsExtensions.Writes==0,"physical-only divergence needs no native allocation");
        doors[100].Change(EDoorState.Interacting);Check(Physics.GetIgnoreCollision(bot,doors[100].Collider),"swing remains passable");
        doors[100].Change(EDoorState.Locked);Check(!Physics.GetIgnoreCollision(bot,doors[100].Collider),"locked door collides");
        system.UnregisterBot(bot);Physics.Writes=0;doors[100].Change(EDoorState.Open);Check(Physics.Writes==0,"removed bot no longer receives state changes");
        system.ResyncBot(null,null);Check(true,"null colliders safe");
    }
    static (GuardAction action,Agent bot) Guard(bool dormant=false)
    {
        var data=new AgentData();var bot=new Agent{IsDormant=dormant};data.Entities.Values.Add(bot);
        bot.Guard.Status=GuardStatus.Moving;
        var action=new GuardAction(data,new MovementSystem(),0);action.ActiveEntities.Add(bot);return(action,bot);
    }
    static void Next(GuardAction action){Time.frameCount++;action.Update();}
    static void Guards()
    {
        var(action,bot)=Guard();Next(action);var job=bot.Guard.AreaSweepJob;
        Check(job!=null,"sweep scheduled");
#if SPT5
        Check(JobHandle.Flushes==0 && JobHandle.Jobs.Count==0,"SPT 5 never schedules native jobs");
        Check(job.Handle.IsCompleted && Physics.Rays==job.Count,"SPT 5 casts every ray at submission");
        var rays=Physics.Rays;
        var hits=job.Hits;
        var directions=job.Directions;
        Next(action);
        Check(bot.Guard.Status==GuardStatus.Watch&&bot.Guard.AreaSweepJob==null,"completed result consumed");
        Check(bot.Guard.WatchDirections.Count==5,"watch directions retained");
        Check(Physics.Rays==rays,"consuming the result casts no extra rays");
        bot.Guard.Status=GuardStatus.Moving;Next(action);
        Check(ReferenceEquals(job,bot.Guard.AreaSweepJob),"completed slot reused");
        Check(ReferenceEquals(job.Hits,hits)&&ReferenceEquals(job.Directions,directions),"buffers reused across sweeps");
        var pending=bot.Guard.AreaSweepJob;action.Stop(bot);
        Check(bot.Guard.AreaSweepJob==null&&pending.Retired,"combat removes bot lease immediately");
        Next(action);
        Check(!pending.InUse&&!pending.Retired,"retired result reclaimed without active guards");
        action.Dispose();action.Dispose();Next(action);
        Check(Allocations.Total==0 && JobHandle.Jobs.Count==0,"idempotent teardown without native storage");

        (action,bot)=Guard();Next(action);job=bot.Guard.AreaSweepJob;bot.Objective.Location=null;Next(action);
        Check(bot.Guard.AreaSweepJob==null&&job.Retired&&bot.Guard.Status==GuardStatus.Moving,"lost objective retires pending work");
        bot.Objective.Location=new();rays=Physics.Rays;Next(action);
        var replacement=bot.Guard.AreaSweepJob;
        Check(replacement!=null && !replacement.Retired && Physics.Rays==rays+replacement.Count,"restored objective gets a fresh sweep");
        Check(bot.Guard.WatchDirections.Count==0,"retired result not delivered to current objective");
        action.Dispose();
        Check(!job.InUse&&!replacement.InUse&&bot.Guard.AreaSweepJob==null,"teardown clears outstanding leases");

        (action,bot)=Guard(true);rays=Physics.Rays;Next(action);
        Check(bot.Guard.Status==GuardStatus.Watch&&Physics.Rays==rays,"Ghost guard does no physics sweep");action.Dispose();
#else
        Check(JobHandle.Flushes>0,"scheduled jobs flushed without a blocking Complete");var allocated=Allocations.Total;
        for(int i=0;i<10;i++)Next(action);
        Check(job.Handle.State.Completes==0&&bot.Guard.Status==GuardStatus.Sweep,"pending result never forces completion beyond four frames");
        job.Handle.State.Done=true;Next(action);
        Check(bot.Guard.Status==GuardStatus.Watch&&bot.Guard.AreaSweepJob==null,"completed result consumed");
        Check(bot.Guard.WatchDirections.Count==5,"watch directions retained");
        bot.Guard.Status=GuardStatus.Moving;Next(action);
        Check(Allocations.Total==allocated,"buffers reused across sweeps");
        Check(ReferenceEquals(job,bot.Guard.AreaSweepJob),"same safe completed slot reused");
        var pending=bot.Guard.AreaSweepJob;action.Stop(bot);
        Check(bot.Guard.AreaSweepJob==null&&pending.Retired,"combat removes bot lease immediately");
        Next(action);Check(pending.Handle.State.Completes==0,"inactive guard cleanup does not block");
        pending.Handle.State.Done=true;Next(action);
        Check(!pending.InUse&&pending.Handle.State.Completes==1,"retired job reclaimed without active guards");
        action.Dispose();action.Dispose();Next(action);
        Check(Allocations.Live==0,"idempotent raid teardown");

        (action,bot)=Guard();Next(action);job=bot.Guard.AreaSweepJob;bot.Objective.Location=null;Next(action);
        Check(bot.Guard.AreaSweepJob==null&&job.Retired&&bot.Guard.Status==GuardStatus.Moving,"lost objective retires pending work");
        bot.Objective.Location=new();Next(action);Next(action);var replacement=bot.Guard.AreaSweepJob;
        Check(replacement!=null&&!ReferenceEquals(job,replacement),"restored objective never reuses pending storage");
        job.Handle.State.Done=true;Next(action);
        Check(bot.Guard.WatchDirections.Count==0,"retired result not delivered to current objective");
        JobHandle.AllowBlocking=true;action.Dispose();JobHandle.AllowBlocking=false;
        Check(job.Handle.State.Done&&replacement.Handle.State.Done&&Allocations.Live==0,"raid teardown completes outstanding leases");

        (action,bot)=Guard(true);allocated=Allocations.Total;Next(action);
        Check(bot.Guard.Status==GuardStatus.Watch&&Allocations.Total==allocated,"Ghost guard does no physics sweep");action.Dispose();
#endif
    }
    static void PoolLimits()
    {
        var rays=Physics.Rays;using var pool=new AreaSweepPool();var directions=Enumerable.Repeat(new Vector3(1,0,0),30).ToList();var jobs=new List<AreaSweepJob>();
        for(int frame=0;frame<8;frame++)
        {
            Time.frameCount++;
            for(int i=0;i<4;i++){var j=pool.Submit(new(),directions,1);Check(j!=null&&j.Count==25,"candidate limit");jobs.Add(j);}
            Check(pool.Submit(new(),directions,1)==null,"per-frame submission limit");
        }
        Time.frameCount++;Check(pool.Submit(new(),directions,1)==null,"bounded outstanding job count");
#if SPT5
        Check(jobs.Select(j=>j.Hits).Distinct().Count()==32,"leases own independent hit buffers");
        Check(jobs.Select(j=>j.Directions).Distinct().Count()==32,"leases own independent direction buffers");
        Check(Physics.Rays-rays==8*4*25,"the cap prevents excess raycasts");
        pool.Retire(jobs[3]);
        pool.Poll();
        var reused=pool.Submit(new(),directions,1);
        Check(ReferenceEquals(jobs[3],reused),"only retired storage can be reused");
        foreach(var j in jobs)pool.Retire(j);
        pool.Poll();
        Check(jobs.All(j=>!j.InUse&&!j.Retired),"pool drains all synchronous results");
        pool.Dispose();
        Check(pool.Submit(new(),directions,1)==null,"disposed pool rejects new sweeps");

        using var failurePool=new AreaSweepPool();Time.frameCount++;
        var seed=failurePool.Submit(new(),directions,1);failurePool.Release(seed);
        Physics.FailRay=true;
        try { failurePool.Submit(new(),directions,1);throw new Exception("expected raycast failure"); }
        catch(InvalidOperationException e) when (e.Message=="raycast failed") { }
        finally { Physics.FailRay=false; }
        Check(!seed.InUse,"failed submission leaves no lease");
        var recovered=failurePool.Submit(new(),directions,1);
        Check(ReferenceEquals(seed,recovered),"failed submission leaves reusable buffers");
        failurePool.Dispose();
        Check(!recovered.InUse&&Allocations.Total==0&&JobHandle.Jobs.Count==0,"failure recovery does not allocate native storage");
#else
        Check(Allocations.Live==64,"32 pairs maximum");
        foreach(var j in jobs)pool.Retire(j);
        for(int i=0;i<12;i++)pool.Poll();Check(jobs.All(j=>j.Handle.State.Completes==0),"full retired pool does not block");
        jobs[3].Handle.State.Done=true;pool.Poll();var total=Allocations.Total;
        var reused=pool.Submit(new(),directions,1);Check(ReferenceEquals(reused,jobs[3])&&Allocations.Total==total,"only completed retired lease reusable");
        foreach(var j in jobs)j.Handle.State.Done=true;pool.Poll();
        reused.Handle.Complete();pool.Release(reused);pool.Dispose();Check(Allocations.Live==0,"bounded pool released");
        using var failurePool=new AreaSweepPool();Time.frameCount++;
        Allocations.FailNext=true;try{failurePool.Submit(new(),directions,1);throw new Exception("expected allocation failure");}catch(Exception e) when(e.Message=="allocation failed"){}
        Check(Allocations.Live==0,"allocation failure leaks nothing");
        RaycastCommand.FailSchedule=true;try{failurePool.Submit(new(),directions,1);throw new Exception("expected scheduling failure");}catch(InvalidOperationException){}finally{RaycastCommand.FailSchedule=false;}
        total=Allocations.Total;var recovered=failurePool.Submit(new(),directions,1);
        Check(recovered!=null&&Allocations.Total==total,"failed schedule leaves reusable buffers");
        recovered.Handle.State.Done=true;failurePool.Dispose();Check(Allocations.Live==0,"failed scheduling storage disposed");
#endif
    }
    static void Timings()
    {
        Log.Lines.Clear();TransitionPerformance.Reset();Plugin.PerfLogging.Value=false;
        using(TransitionPerformance.Measure(TransitionPhase.DoorSync)){}
        TransitionPerformance.Flush();Check(Log.Lines.Count==0,"disabled timing silent");
        Plugin.PerfLogging.Value=true;Time.frameCount=123;
        using(TransitionPerformance.Measure(TransitionPhase.WakeGroup))
        {using(TransitionPerformance.Measure(TransitionPhase.WakeBody)){}using(TransitionPerformance.Measure(TransitionPhase.WakeBody)){} }
        var culture=CultureInfo.CurrentCulture;CultureInfo.CurrentCulture=new CultureInfo("fr-FR");TransitionPerformance.Flush();CultureInfo.CurrentCulture=culture;
        Check(Log.Lines.Count==1&&Log.Lines[0].Contains("WakeGroup=1/")&&Log.Lines[0].Contains("WakeBody=2/"),"bounded inclusive count summary");
        Check(Log.Lines[0].Contains("@123")&&!Log.Lines[0].Contains(','),"frame recorded and decimals invariant");
        TransitionPerformance.Flush();Check(Log.Lines.Count==1,"flush resets samples");
        var stale=TransitionPerformance.Measure(TransitionPhase.DoorSync);TransitionPerformance.Reset();stale.Dispose();TransitionPerformance.Flush();Check(Log.Lines.Count==1,"old raid scope ignored");
        PerfMonitor.Reset();using(TransitionPerformance.Measure(TransitionPhase.DoorSync)){}Time.unscaledTime+=31;PerfMonitor.Tick(10,5);
        Check(Log.Lines.Count==3&&Log.Lines[2].Contains("DoorSync=1/"),"existing periodic toggle flushes transition timing");
        using(TransitionPerformance.Measure(TransitionPhase.DoorSync)){}Plugin.PerfLogging.Value=false;PerfMonitor.Tick(10,5);Plugin.PerfLogging.Value=true;TransitionPerformance.Flush();
        Check(Log.Lines.Count==3,"disabled interval discards stale samples");Plugin.PerfLogging.Value=false;
    }
}
