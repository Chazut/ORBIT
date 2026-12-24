using System.Diagnostics;
using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

static class StagedWakeTests
{
    static readonly GhostWakeReason Near = new(GhostWakeCause.HumanProximity, "test proximity");
    static Player Human(float x=0, float z=0) => new() { Position=new(x,0,z), AIData=new(){IsAI=false} };
    static DormancySystem System(out Player human)
    {
        Time.frameCount+=10; Time.realtimeSinceStartup=1000; Physics.Occluded=false;
        var sys=new DormancySystem(); human=Human(); sys.Human(human); return sys;
    }
    static Squad Managed(DormancySystem sys,int count,float x=180,float z=0)
    {
        var squad=new Squad();
        for(var i=0;i<count;i++)
        {
            var a=new Agent { Squad=squad, IsDormant=true };
            a.Player.Position=new(x+i,0,z); a.Bot.gameObject.SetActive(false); a.Bot.BotState=EBotState.NonActive;
            squad.Members.Add(a);sys.Add(a);
        }
        return squad;
    }
    static (Group key,List<BotOwner> bots) Native(DormancySystem sys,int count,float x=180,float z=0)
    {
        var key=new Group();var bots=new List<BotOwner>();
        for(var i=0;i<count;i++)
        {
            var b=new BotOwner { BotsGroup=key, BotState=EBotState.NonActive };
            b.GetPlayer.Position=new(x+i,0,z);b.GetPlayer.Profile.Info.Settings.Role=WildSpawnType.bossSanitar;
            b.gameObject.SetActive(false);key.Members.Add(b);bots.Add(b);sys.AddNative(b,true);
        }
        sys._vanillaGroups[key]=bots;return(key,bots);
    }
    static void Frame(DormancySystem sys) { Time.frameCount++;Time.realtimeSinceStartup+=0.01f;sys.Pump(); }
    static void Drain(DormancySystem sys) { for(var i=0;i<20&&sys.Pending>0;i++)Frame(sys); }
    internal static void RunCurrent(Action<bool,string> check)
    {
        var sys=System(out _);sys._cfg.WakeIntervalMs=0;
        var blocked=Managed(sys,1,180);var ready=Managed(sys,1,-180);
        sys.UnsafeGround.Add(blocked.Members[0].Bot);
        sys.Wake(blocked,Near);sys.Wake(ready,Near);Time.realtimeSinceStartup+=1;
        Frame(sys);Frame(sys);
        check(blocked.Members[0].IsDormant&&sys.Pending==1,"unsafe member retained");
        check(!ready.Members[0].IsDormant,"old unsafe group does not starve ready group");
        sys.UnsafeGround.Clear();Time.realtimeSinceStartup+=.3f;Frame(sys);
        check(!blocked.Members[0].IsDormant&&sys.Pending==0,"retry finishes certified member");
        sys=System(out var human);sys._cfg.WakeIntervalMs=0;
        var target=Managed(sys,3,180);var unrelated=Managed(sys,3,-180);
        sys.Wake(target,Near);sys.Wake(unrelated,Near);
        human.HandsController=new Player.FirearmController{IsAiming=true};human.LookDirection=new(1,0,0);Frame(sys);
        check(target.Members.All(a=>!a.IsDormant),"ADS still wakes target immediately");
        check(unrelated.Members.All(a=>a.IsDormant),"ADS does not flush unrelated groups");
        Drain(sys);check(sys.Pending==0,"ordinary queue drains after urgent wake");
        foreach(var native in new[]{false,true}) foreach(var blockedIndex in new[]{0,1,3}) {
            sys=System(out _);sys._cfg.WakeIntervalMs=0;BotLandingGuard.Unsafe.Clear();
            var managed=native?null:Managed(sys,4);var group=native?Native(sys,4):default;
            var bots=native?group.bots:managed.Members.Select(x=>x.Bot).ToList();
            var stuck=bots[blockedIndex];
            if(native)BotLandingGuard.Unsafe.Add(stuck);else sys.UnsafeGround.Add(stuck);
            if(native)sys.WakeNativeGroup(group.key,group.bots,Near);else sys.Wake(managed,Near);
            for(var i=0;i<12;i++)Frame(sys);
            check(stuck.Activations==0&&bots.Where(b=>b!=stuck).All(b=>b.Activations==1),"blocked member does not starve its own followers "+native+"/"+blockedIndex);
            check(sys.Pending==1,"unsafe member keeps retry membership");
            BotLandingGuard.Unsafe.Clear();sys.UnsafeGround.Clear();Time.realtimeSinceStartup+=.3f;Drain(sys);
            check(sys.Pending==0&&bots.All(b=>b.Activations==1),"only pending member activates after recovery");
        }
        foreach(var native in new[]{false,true}) {
            sys=System(out _);sys._cfg.WakeIntervalMs=0;BotLandingGuard.Unsafe.Clear();
            var m=native?null:Managed(sys,4);var g=native?Native(sys,4):default;
            var bots=native?g.bots:m.Members.Select(a=>a.Bot).ToList();
            foreach(var b in bots){if(native)BotLandingGuard.Unsafe.Add(b);else sys.UnsafeGround.Add(b);}
            if(native)sys.WakeNativeGroup(g.key,g.bots,Near);else sys.Wake(m,Near);
            for(var i=0;i<15;i++)Frame(sys);
            check(bots.All(b=>b.Activations==0)&&sys.Pending==1,"all unsafe followers wait without activation");
            BotLandingGuard.Unsafe.Remove(bots[3]);sys.UnsafeGround.Remove(bots[3]);Time.realtimeSinceStartup+=.3f;
            for(var i=0;i<8;i++)Frame(sys);
            check(bots[3].Activations==1&&bots.Take(3).All(b=>b.Activations==0),"only newly safe follower wakes");
            if(native)check(!sys._vanillaHpBaseline.ContainsKey(bots[3]),"awake follower no longer contributes stale dormant HP damage");
            bots[0].IsDead=true;bots[0].GetPlayer.HealthController.IsAlive=false;Frame(sys);
            Time.realtimeSinceStartup+=.3f;Frame(sys);
            check(bots[0].Activations==0&&sys.Pending==1,"dead member does not discard the other unsafe members' wake request");
            BotLandingGuard.Unsafe.Clear();sys.UnsafeGround.Clear();
            Time.realtimeSinceStartup+=.3f;Drain(sys);
            check(sys.Pending==0&&bots.Skip(1).All(b=>b.Activations==1),"surviving unsafe members can finish after a death");
        }
        foreach(var native in new[]{false,true}) {
            sys=System(out human);sys._cfg.WakeIntervalMs=0;Time.time=1000;
            var m=native?null:Managed(sys,3);var g=native?Native(sys,3):default;
            var bots=native?g.bots:m.Members.Select(a=>a.Bot).ToList();
            foreach(var b in bots){if(native)BotLandingGuard.Unsafe.Add(b);else sys.UnsafeGround.Add(b);}
            var fight=new GhostWakeReason(GhostWakeCause.RealFight,"raid387 encounter");
            if(native)sys.WakeNativeGroup(g.key,g.bots,fight);else sys.Wake(m,fight);
            human.LookDirection=new(1,0,0);human.HandsController=new Player.FirearmController{IsAiming=true};Frame(sys);
            check(sys.Pending==1&&bots.All(b=>b.Activations==0),"urgent failed wake remains queued "+native);
            Time.time+=12;Time.realtimeSinceStartup+=12;
            if(native)sys.WakeNativeGroup(g.key,g.bots,Near);else sys.Wake(m,Near);
            BotLandingGuard.Unsafe.Clear();sys.UnsafeGround.Clear();Time.realtimeSinceStartup+=.3f;Drain(sys);
            check(sys.Pending==0&&bots.All(b=>b.Activations==1),"ground recovery activates once "+native);
            var until=native?sys._vanillaSleepAllowedAt[g.key]:m.DormancySleepAllowedAt;
            check(until>=Time.time+30,"combat 30s starts after recovery despite proximity request "+native);
            if(native)sys.WakeNativeGroup(g.key,g.bots,Near);else sys.Wake(m,Near);
            check((native?sys._vanillaSleepAllowedAt[g.key]:m.DormancySleepAllowedAt)>=until,"later proximity cannot shorten combat protection");
        }
        var budget=new GhostWakeBudget();var tick=Stopwatch.Frequency/1000;
        check(budget.TryBegin(1,0)&&!budget.TryBegin(1,tick),"one unfinished wake at a time");
        budget.Complete(tick,50);
        check(!budget.TryBegin(2,50*tick)&&budget.TryBegin(3,52*tick),"50ms delay starts after completion");
    }
    internal static void Run(Action<bool,string> check)
    {
        void Check(bool value,string name)=>check(value,"staged wake: "+name);
        {
            var sys=System(out _);var unsafeGroup=Managed(sys,1,180);var ready=Managed(sys,1,-180);
            sys.UnsafeGround.Add(unsafeGroup.Members[0].Bot);
            sys.Wake(unsafeGroup,Near);sys.Wake(ready,Near);Time.realtimeSinceStartup+=1;
            Frame(sys);Frame(sys);
            Check(unsafeGroup.Members[0].IsDormant&&sys.Pending==1,"unsafe ground retains member in queue");
            Check(!ready.Members[0].IsDormant,"unsafe aged group does not starve another group");
            sys.UnsafeGround.Clear();Time.realtimeSinceStartup+=.3f;Frame(sys);
            Check(!unsafeGroup.Members[0].IsDormant&&sys.Pending==0,"certified member retries and completes once");
        }
        var budget=new GhostWakeBudget();var tick=Stopwatch.Frequency/1000;
        Check(budget.TryBegin(1,0),"first body admitted");
        Check(budget.TryBegin(1,tick),"second body within budget");
        Check(!budget.TryBegin(1,tick),"third body denied");
        Check(budget.TryBegin(2,0)&&!budget.TryBegin(2,3*tick),"soft time limit stops subsequent body");
        budget.Urgent(3);Check(!budget.TryBegin(3,0)&&budget.TryBegin(4,0),"urgent work consumes this frame only");

        foreach(var native in new[]{false,true})
        {
            var sys=System(out _);var m=native?null:Managed(sys,4);
            var n=native?Native(sys,4):default;var bots=native?n.bots:m.Members.Select(a=>a.Bot).ToList();
            if(native)sys.WakeNativeGroup(n.key,n.bots,Near);else sys.Wake(m,Near);
            Check(sys.Pending==1&&bots.All(b=>b.Activations==0),"queue leaves all bodies asleep initially "+native);
            Frame(sys);var count=bots.Sum(b=>b.Activations);
            Check(count>=1&&count<=2&&sys.Pending==1,"frame has bounded progress "+native);
            sys.Pump();Check(bots.Sum(b=>b.Activations)<=2,"repeat pump shares frame budget "+native);
            if(native) { sys.TrySleepNative(n.key,n.bots); sys.WakeNativeGroup(n.key,n.bots,Near); }
            else { sys.TrySleep(m);Check(!sys.Eligible(m),"cannot resleep waking squad");sys.Wake(m,Near); }
            Check(sys.Pending==1,"repeat wake does not duplicate entry "+native);
            Drain(sys);
            Check(sys.Pending==0&&bots.All(b=>b.Activations==1&&b.gameObject.activeSelf),"all bodies activated exactly once "+native);
            Check(bots.All(b=>!sys.DormantProfileIds.Contains(b.ProfileId)),"all ghost profile flags removed "+native);
            Check(sys.WakeEvents.Count==4,"per member wake diagnostics "+native);
        }
        {
            var sys=System(out _);var a=Managed(sys,5,180);var b=Native(sys,5,-180);
            sys.Wake(a,Near);sys.WakeNativeGroup(b.key,b.bots,Near);
            Frame(sys);Frame(sys);
            Check(a.Members.Any(x=>!x.IsDormant)&&b.bots.Any(x=>x.Activations>0),"round robin serves both families");
            Check(a.Members.Sum(x=>x.Bot.Activations)+b.bots.Sum(x=>x.Activations)<=4,"budget global across families");
            Drain(sys);Check(sys.Pending==0,"mixed queue completes");
        }
        // A single ADS must never drain unrelated queued squads.
        foreach(var native in new[]{false,true})
        {
            var sys=System(out var human);var target=Managed(sys,5);var remote=Managed(sys,5,-180);
            var n=native?Native(sys,5,0,-180):default;
            sys.Wake(target,Near);sys.Wake(remote,Near);if(native)sys.WakeNativeGroup(n.key,n.bots,Near);
            human.HandsController=new Player.FirearmController{IsAiming=true};human.LookDirection=new(1,0,0);
            Frame(sys);
            Check(target.Members.All(a=>!a.IsDormant&&a.Bot.Activations==1),"ADS target complete same pump "+native);
            Check(remote.Members.All(a=>a.IsDormant)&&sys.Pending==(native?2:1),"ADS leaves unrelated queue intact "+native);
            if(native)Check(n.bots.All(b=>b.Activations==0),"ADS preserves unrelated native group");
            Check(sys.WakeEvents.All(e=>e.reason.Cause==GhostWakeCause.ScopedView),"ADS attribution");
            Drain(sys);Check(remote.Members.All(a=>a.Bot.Activations==1),"unrelated work resumes progressively");
        }
        {
            var sys=System(out var human);var group=Managed(sys,4,0,180);
            human.HandsController=new Player.FirearmController{IsAiming=true};Physics.Occluded=true;
            sys.Wake(group,Near);Check(sys.Pending==1,"opaque cover avoids unrelated ADS wake");
            Physics.Occluded=false;Frame(sys);Check(sys.Pending==0&&group.Members.All(a=>!a.IsDormant),"new line of sight promotes group");
        }
        foreach(var situation in new[]{"close","visible","no-human","dead-human","unknown-view","remote-ADS"})
        {
            var sys=System(out var human);var group=Managed(sys,4);
            switch(situation)
            {
                case "close": human.Position=new(160,0,0);break;
                case "visible": human.LookDirection=new(1,0,0);break;
                case "no-human":sys.Humans();break;
                case "dead-human":human.HealthController.IsAlive=false;break;
                case "unknown-view":human.LookDirection=new(0,0,0);break;
                case "remote-ADS": var remote=Human(0,20);remote.LookDirection=new(1,0,0);remote.HandsController=new Player.FirearmController{IsAiming=true};sys.Humans(human,remote);break;
            }
            sys.Wake(group,Near);Check(sys.Pending==0&&group.Members.All(a=>!a.IsDormant),"immediate safety fallback "+situation);
        }
        foreach(var cause in new[]{GhostWakeCause.Damage,GhostWakeCause.Targeted,GhostWakeCause.RealFight,GhostWakeCause.ScopedView,GhostWakeCause.Extraction,GhostWakeCause.NativeFallback,GhostWakeCause.GroupChanged})
        {
            var sys=System(out _);var group=Managed(sys,4);sys.Wake(group,new(cause,"urgent"));
            Check(sys.Pending==0&&group.Members.All(a=>a.Bot.Activations==1),"urgent bypass "+cause);
        }
        foreach(var native in new[]{false,true}) foreach(var urgent in new[]{"damage","targeted","combat","under-fire","scope","fallback","neighbour","live-targeter"})
        {
            if(!native&&urgent=="fallback")continue;
            var sys=System(out _);var m=native?null:Managed(sys,5);var n=native?Native(sys,5):default;
            var bots=native?n.bots:m.Members.Select(a=>a.Bot).ToList();
            if(native)sys.WakeNativeGroup(n.key,n.bots,Near);else sys.Wake(m,Near);
            Frame(sys);var last=bots[^1];
            switch(urgent)
            {
                case "damage":last.GetPlayer.HealthController.Hp-=20;break;
                case "targeted":sys._targetedBy[last.ProfileId]=Human();break;
                case "combat":last.Memory.GoalEnemy=new();break;
                case "under-fire":last.Memory.IsUnderFire=true;break;
                case "scope":last.Scoped=true;last.GetPlayer.Position=new(400,0,0);break;
                case "fallback":sys._nativeGhosts.Reasons[last]="native-fallback";break;
                case "neighbour":sys.AddNative(new(){GetPlayer=new(){Position=new(180,0,10)}});break;
                case "live-targeter":sys.AddNative(new(){Memory=new(){GoalEnemy=new(){Person=last.GetPlayer}},GetPlayer=new(){Position=new(1000,0,0)}});break;
            }
            Frame(sys);Check(sys.Pending==0&&bots.All(b=>b.Activations==1),"new urgency completes once "+native+"/"+urgent);
        }
        {
            var sys=System(out var human);var group=Managed(sys,3,215);
            Check(!sys.PreWake(group).HasValue,"stationary no anticipation");
            human.Position=new(2,0,0);sys.Human(human);
            Check(sys.PreWake(group)?.Cause==GhostWakeCause.PreWake,"approaching outer ring anticipates");
            human.Position=new(0,0,0);sys.Human(human);Check(!sys.PreWake(group).HasValue,"receding no anticipation");
            human.Position=new(2,0,0);human.LookDirection=new(1,0,0);sys.Human(human);
            Check(!sys.PreWake(group).HasValue,"visible group never prewakes through staging");
        }
        foreach(var wakePreferred in new[]{false,true})
        {
            var sys=System(out _);var group=Managed(sys,5);sys.Wake(group,Near);Frame(sys);
            var activated=group.Members.Count(a=>!a.IsDormant);
            sys.Run(group.Members,new(){group},wakePreferred);
            Check(sys.Pending==1&&group.Members.Count(a=>!a.IsDormant)==activated,"poll preserves pending managed group "+wakePreferred);
            Drain(sys);
            var ns=System(out _);var n=Native(ns,5);ns.WakeNativeGroup(n.key,n.bots,Near);Frame(ns);activated=n.bots.Sum(b=>b.Activations);
            ns.Run(new(),new(),wakePreferred);
            Check(ns.Pending==1&&n.bots.Sum(b=>b.Activations)==activated,"poll preserves pending native group "+wakePreferred);
            Drain(ns);Check(ns.Pending==0,"pooled collections can recycle during pending wake "+wakePreferred);
        }
        foreach(var native in new[]{false,true})
        {
            var sys=System(out _);var m=native?null:Managed(sys,5);var n=native?Native(sys,5):default;
            var bots=native?n.bots:m.Members.Select(a=>a.Bot).ToList();
            if(native)sys.WakeNativeGroup(n.key,n.bots,Near);else sys.Wake(m,Near);
            Time.realtimeSinceStartup+=0.3f;Frame(sys);
            Check(sys.Pending==0&&bots.All(b=>b.Activations==1),"bounded deadline "+native);
        }
        foreach(var action in new[]{"remove","dead","late-member","transfer"})
        {
            var sys=System(out _);var group=Managed(sys,5);sys.Wake(group,Near);Frame(sys);
            var last=group.Members[^1];Squad moved=null;Agent added=null;
            switch(action)
            {
                case "remove":sys.OnAgentRemoved(last);group.Members.Remove(last);break;
                case "dead":last.Bot.IsDead=true;last.Player.HealthController.IsAlive=false;break;
                case "late-member":added=new(){Squad=group,IsDormant=true};added.Player.Position=new(185,0,0);group.Members.Add(added);sys.Add(added);break;
                case "transfer":moved=Managed(sys,2,300);group.Members.Remove(last);moved.Members.Add(last);last.Squad=moved;break;
            }
            Frame(sys);Check(sys.Pending==0&&group.Members.All(a=>!a.IsDormant),"membership resolves "+action);
            Check(group.Members.All(a=>a.Bot.Activations<=1),"no duplicate activation "+action);
            if(action is "dead" or "remove")Check(last.Bot.Activations==0&&last.Bot.gameObject.activeSelf,"removed body visible without brain "+action);
            if(moved!=null)Check(moved.Members.All(a=>!a.IsDormant),"transferred member's new group wakes");
            if(added!=null)Check(added.Bot.Activations==1,"late member also activated");
        }
        foreach(var action in new[]{"remove","dead","health-dead","late-member","pool-reuse","transfer"})
        {
            var sys=System(out _);var n=Native(sys,5);sys.WakeNativeGroup(n.key,n.bots,Near);Frame(sys);
            var snapshot=n.bots.ToList();var last=n.bots[^1];BotOwner added=null;List<BotOwner> transferred=null;
            switch(action)
            {
                case "remove":sys.OnVanillaRemoved(last);n.bots.Remove(last);break;
                case "dead":last.IsDead=true;last.GetPlayer.HealthController.IsAlive=false;break;
                case "health-dead":last.GetPlayer.HealthController.IsAlive=false;break;
                case "late-member":added=new(){BotsGroup=n.key};added.GetPlayer.Position=new(185,0,0);n.bots.Add(added);sys.AddNative(added,true);break;
                case "pool-reuse":sys._vanillaGroups.Clear();n.bots.Clear();break;
                case "transfer":var other=Native(sys,3,350);last.BotsGroup=other.key;other.key.Members.Add(last);other.bots.Add(last);transferred=other.bots;break;
            }
            Drain(sys);Check(sys.Pending==0&&snapshot.All(b=>!sys._vanillaDormant.Contains(b)),"native membership resolves "+action);
            Check(snapshot.All(b=>b.Activations<=1),"native no duplicate activation "+action);
            if(action is "dead" or "remove" or "health-dead")Check(last.Activations==0&&last.gameObject.activeSelf,"native removed body restored "+action);
            if(added!=null)Check(added.Activations==1,"native late member wakes");
            if(transferred!=null)Check(transferred.All(b=>b.Activations==1),"native transferred group coherent");
        }
        {
            var sys=System(out _);var group=Managed(sys,5);sys.Wake(group,Near);sys.ClearPending();Frame(sys);
            Check(sys.Pending==0&&group.Members.All(a=>a.Bot.Activations==0),"teardown drops queue references");
            sys.Wake(group,Near);Check(sys.Pending==1,"teardown clears membership map");
        }
        {
            var sys=System(out _);
            for(var i=0;i<32;i++)sys.Wake(Managed(sys,1,180,-i*2),Near);
            Check(sys.Pending==32,"queue has fixed group capacity");
            var overflow=Managed(sys,4,180,-80);sys.Wake(overflow,Near);
            Check(sys.Pending==32&&overflow.Members.All(a=>!a.IsDormant),"overflow immediately safe, no stranded group");
        }
    }
}
