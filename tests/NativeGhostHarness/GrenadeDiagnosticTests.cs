using EFT;
using Orbit.Systems;
using UnityEngine;
using SAIN.Components;

internal static class GrenadeDiagnosticTests
{
    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        DrakiaXYZ.BigBrain.Brains.BrainManager.CustomLogicsReadOnly[typeof(SAIN.Layers.Combat.Solo.AvoidGrenadeAction)] = 9900;
        var system = reset();
        var bot = new BotOwner();
        bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
        NativePatrolDiagnostics.BeforeSleep(bot);
        var manager = new BotManagerComponent();
        var component = new DiagnosticSainBot { BotOwner = bot };
        manager.Bots[bot.ProfileId] = component;
        Comfort.Common.Singleton<GameWorld>.Instance.Components[typeof(BotManagerComponent)] = manager;
        bot.Brain.LastDecision = (BotLogicDecision)9900;
        for (int second = 1; second <= 60; second++)
        {
            Time.time = second;
            NativePatrolDiagnostics.Observe(bot, false, false);
        }
        var report = Log.Messages.Single(m => m.StartsWith("NATIVE AWAKE GRENADE:"));
        check(report.Contains("sain=ready") && report.Contains("reaction=Retreat") && report.Contains("tracked=1"), "awake grenade diagnostics resolves the SAIN registry and reaction");
        check(report.Contains("remaining=0.0s") && report.Contains("thrownAgo=60.0s") && report.Contains("alive:121"), "snapshot identifies an old grenade with expired fuse and a live object");
        check(report.Contains("destination=") && report.Contains("nextRepathIn=-59.0s") && report.Contains("activeAction=SAIN.Layers.Combat.Solo.AvoidGrenadeAction"), "snapshot identifies movement target and overdue action tick");
        check(report.Contains("decisionFor=59") && report.Contains("combat=AvoidGrenade"), "snapshot includes action age from independent polls and SAIN decision");
        for (int i = 0; i < 1000; i++) NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Count(m => m.StartsWith("NATIVE AWAKE GRENADE:")) == 1, "one grenade snapshot per minute, not per poll");
        check(component.Grenade.GrenadeReactionClass.Mutations == 0 && bot.gameObject.activeSelf && !bot.Mover.ActualPathController.HavePath, "diagnostics never updates grenade state, movement or sleep");

        component.Grenade.GrenadeReactionClass.DangerGrenade.Grenade.Destroyed = true;
        Time.time = 120; NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Last().Contains("grenadeObject=destroyed"), "destroyed Unity grenade stays distinguishable from an absent tracker");
        component.Grenade.GrenadeReactionClass.DangerGrenade = null;
        Time.time = 180; NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Last().Contains("tracker=False") && Log.Messages.Last().Contains("danger=none") && Log.Messages.Last().Contains("grenadeObject=none"), "AvoidGrenade with no danger is logged without inventing a cause");
        manager.Bots.Clear(); manager.Bots["different-key"] = component;
        Time.time = 240; NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Last().Contains("sain=ready"), "registry fallback matches actual owner without trusting a dictionary key");
        Comfort.Common.Singleton<GameWorld>.Instance = new();
        Time.time = 300; NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Last().Contains("reason=manager-instance"), "raid changes do not reuse stale SAIN manager");

        foreach (var mode in new[] { "ghost", "moving", "other-action", "forgotten" })
        {
            reset(); bot = new BotOwner(); bot.Brain.LastDecision = (BotLogicDecision)9900;
            NativePatrolDiagnostics.BeforeSleep(bot);
            if (mode == "other-action") bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
            if (mode == "forgotten") NativePatrolDiagnostics.Forget(bot);
            for (int second = 1; second <= 120; second++)
            {
                Time.time = second;
                if (mode == "moving") bot.GetPlayer.Transform.position = new(second * 2, 0, 0);
                NativePatrolDiagnostics.Observe(bot, mode == "ghost", mode == "ghost");
            }
            check(!Log.Messages.Any(m => m.StartsWith("NATIVE AWAKE GRENADE:")), "no diagnostic noise for " + mode);
        }
        reset(); bot = new BotOwner(); bot.Brain.LastDecision = (BotLogicDecision)9900;
        NativePatrolDiagnostics.BeforeSleep(bot);
        manager = new(); manager.Bots[bot.ProfileId] = new MissingSainShape { BotOwner = bot };
        Comfort.Common.Singleton<GameWorld>.Instance.Components[typeof(BotManagerComponent)] = manager;
        Time.time = 60; NativePatrolDiagnostics.Observe(bot, false, false);
        check(Log.Messages.Last().Contains("sain=unavailable error=MissingMemberException"), "incompatible SAIN diagnostic contract fails harmlessly");
        foreach(var mode in new[]{"never-slept", "moving", "ghost", "inactive", "different-action", "removed", "new-raid"})
        {
            reset();bot=new BotOwner();bot.Brain.LastDecision=(BotLogicDecision)9900;
            manager=new();component=new(){BotOwner=bot};manager.Bots[bot.ProfileId]=component;
            Comfort.Common.Singleton<GameWorld>.Instance.Components[typeof(BotManagerComponent)]=manager;
            if(mode=="inactive")bot.gameObject.activeSelf=false;
            if(mode=="different-action")bot.Brain.LastDecision=BotLogicDecision.simplePatrol;
            for(int second=0;second<=90;second++)
            {
                Time.time=second;
                if(mode=="moving")bot.GetPlayer.Transform.position=new(second*2,0,0);
                if(mode=="removed" && second==20){NativePatrolDiagnostics.Forget(bot);break;}
                if(mode=="new-raid" && second==20){NativePatrolDiagnostics.Clear();break;}
                NativeAwakeGrenadeDiagnostics.ObserveAgent(bot,mode=="ghost");
            }
            var reports=Log.Messages.Where(x=>x.StartsWith("ORBIT AWAKE GRENADE:")).ToList();
            check(reports.Count==(mode=="never-slept"?2:0),"bounded Agent grenade diagnostics without any BeforeSleep: "+mode);
            if(mode=="never-slept")
            {
                check(reports[0].Contains("decisionFor=30") && reports[0].Contains("sain=ready"),"Agent observation captures age and live SAIN state");
                for(int i=0;i<1000;i++)NativeAwakeGrenadeDiagnostics.ObserveAgent(bot,false);
                check(Log.Messages.Count(x=>x.StartsWith("ORBIT AWAKE GRENADE:"))==2,"Agent diagnostics do not report every poll");
                check(component.Grenade.GrenadeReactionClass.Mutations==0 && bot.gameObject.activeSelf,"Agent diagnostic cannot change combat or sleep");
            }
            if(mode is "removed" or "new-raid")
            {
                Time.time=100;NativeAwakeGrenadeDiagnostics.ObserveAgent(bot,false);
                check(!Log.Messages.Any(x=>x.StartsWith("ORBIT AWAKE GRENADE:")),"cleared Agent starts a new observation: "+mode);
            }
        }
        reset();
    }
}

internal class MissingSainShape { public BotOwner BotOwner { get; set; } }
internal class DiagnosticSainBot
{
    public BotOwner BotOwner { get; set; }
    public bool BotActive => true;
    public bool BotInStandBy => false;
    public DiagnosticDecision Decision { get; } = new();
    public DiagnosticGrenadeManager Grenade { get; } = new();
    public object CurrentAction { get; } = new SAIN.Layers.Combat.Solo.AvoidGrenadeAction();
}
internal class DiagnosticDecision
{
    public string CurrentCombatDecision => "AvoidGrenade";
    public string CurrentSelfDecision => "None";
    public float TimeSinceChangeDecision => Time.time;
}
internal class DiagnosticGrenadeManager { public DiagnosticReaction GrenadeReactionClass { get; } = new(); }
internal class DiagnosticReaction
{
    public DiagnosticTracker DangerGrenade { get; set; } = new();
    public Vector3? GrenadeDangerPoint => DangerGrenade?.DangerPoint;
    public Dictionary<object, object> EnemyGrenadesList { get; } = new() { ["grenade"] = "tracker" };
    public string Reaction => "Retreat";
    public float EstimatedTimeRemaining => 0;
    public int Mutations;
    public void ManualUpdate() { Mutations++; }
    public bool ShallAvoidGrenade() { Mutations++; return true; }
}
internal class DiagnosticTracker
{
    public UnityEngine.Object Grenade { get; } = new();
    public Vector3 DangerPoint => new(4, 0, 0);
    public float TimeThrown => 0;
    public bool CanReact => true;
}
namespace SAIN.Components
{
    public class BotManagerComponent { public Dictionary<string, object> Bots { get; } = new(); }
}
namespace SAIN.Layers.Combat.Solo
{
    public class AvoidGrenadeAction
    {
#pragma warning disable CS0414 // The diagnostic reads the installed action's private field names through reflection.
        private Vector3? _destination = new(9, 0, 0);
        private Vector3 _committedDanger = new(4, 0, 0);
        private float _nextRepathTime = 1;
#pragma warning restore CS0414
    }
}
namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public int GetInstanceID() => 121;
        public static bool operator ==(Object a, Object b) =>
            (ReferenceEquals(a, null) || a.Destroyed) && (ReferenceEquals(b, null) || b.Destroyed) || ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object value) => ReferenceEquals(this, value);
        public override int GetHashCode() => 121;
    }
}
