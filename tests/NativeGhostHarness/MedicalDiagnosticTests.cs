using EFT;
using EFT.InventoryLogic;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class MedicalDiagnosticTests
{
    private class MedicalHands : Player.ItemHandsController { }
    private class FirearmHands : Player.ItemHandsController { }
    private class ThrowingHands : Player.ItemHandsController
    {
        public override Item Item { get => throw new InvalidOperationException(); set { } }
    }

    private static List<string> Reports() => Log.Messages.Where(x => x.StartsWith("NATIVE MEDICAL:")).ToList();
    private static void Poll(BotOwner bot, bool ghost = false) => NativePatrolDiagnostics.Observe(bot, ghost, false);
    private static BotOwner Bot(WildSpawnType role)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = role;
        bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
        return bot;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        var system = reset();
        var boss = Bot(WildSpawnType.bossSanitar);
        var guards = Enumerable.Range(0, 3).Select(_ => Bot(WildSpawnType.followerSanitar)).ToArray();
        var group = new[] { boss }.Concat(guards).ToArray();
        var nativeGroup = new BotsGroup();
        boss.Medecine.Using = true;
        foreach (var bot in group) { bot.BotsGroup = nativeGroup; Poll(bot); }
        check(Reports().Count == 4, "every member is observed before any successful Ghost entry");
        check(!system.CanSleep(boss), "diagnostic leaves the boss medical refusal intact");
        Time.time = 5;
        foreach (var bot in group) Poll(bot);
        var report = Reports().Last();
        check(report.Contains(boss.ProfileId) && report.Contains("lastRefusal=medicine") && report.Contains("refusalAge=5.0s"), "actual boss refusal is retained alongside medical observation");
        check(report.Contains("using=True usingObservedFor=5.0s") && report.Contains("surgery=False"), "aggregate flag is distinguished from specific medical modules");
        Time.time = 30;
        foreach (var bot in group) Poll(bot);
        foreach (var guard in guards)
        {
            var guardReports = Reports().Where(x => x.Contains(guard.ProfileId)).ToList();
            check(guardReports.Count == 2 && guardReports.Last().Contains("lastRefusal=none"), "chief veto neither hides a guard nor invents its refusal");
        }

        reset(); boss = Bot(WildSpawnType.bossSanitar);
        var med = new Item { Id = "instance", TemplateId = "surgery-template" };
        boss.Medecine.Using = boss.Medecine.SurgicalKit.Using = true;
        boss.Medecine.SurgicalKit.CurUsingMeds = med;
        boss.GetPlayer.HandsController = new MedicalHands { Item = med, CurrentHandsOperation = new() };
        boss.StandBy.StandByType = BotStandByType.paused;
        Poll(boss);
        for (int second = 1; second <= 90; second++) { Time.time = second; Poll(boss); }
        report = Reports().Last();
        check(Reports().Count == 4, "stable state reports every thirty seconds");
        check(report.Contains("usingObservedFor=90.0s") && report.Contains("surgeryObservedFor=90.0s"), "long medical flag has an independent observed duration");
        check(report.Contains("hands=MedicalDiagnosticTests+MedicalHands") && report.Contains("handsItem=surgery-template/instance"), "hands identify controller and actual item instance");
        check(report.Contains("operationState=Executing") && report.Contains("operationObservedFor=90.0s"), "hands operation state and observation age are included");
        check(report.Contains("standby=paused") && report.Contains("canStandby=True"), "native sleep state appears alongside blocked medical flags");
        check(boss.Medecine.Using && boss.Medecine.SurgicalKit.Using && boss.StandBy.StandByType == BotStandByType.paused
            && boss.StandBy.CanDoStandBy && boss.gameObject.activeSelf && NavMesh.Queries == 0
            && boss.Mover.OriginalRequests == 0 && ReferenceEquals(boss.GetPlayer.HandsController.Item, med), "observations preserve medicine, hands, sleep and movement with no NavMesh work");

        boss.Medecine.SurgicalKit.Using = false;
        boss.GetPlayer.HandsController = new FirearmHands { CurrentHandsOperation = new() };
        Time.time = 95; Poll(boss);
        report = Reports().Last();
        check(report.Contains("using=True") && report.Contains("surgery=False") && report.Contains("FirearmHands"), "stale aggregate candidate stays visible without resetting it");
        check(report.Contains("handsObservedFor=0.0s") && report.Contains("operationObservedFor=0.0s"), "controller replacement resets observed operation ages");
        boss.Medecine.Using = false;
        Time.time = 96; Poll(boss);
        check(Reports().Count == 5, "changes inside five seconds are coalesced");
        Time.time = 100; Poll(boss);
        check(Reports().Last().Contains("using=False usingObservedFor=0.0s"), "coalesced change is eventually reported");
        boss.Medecine.Using = true;
        Time.time = 101; Poll(boss);
        Time.time = 105; Poll(boss);
        check(Reports().Last().Contains("usingObservedFor=4.0s"), "new use duration starts at its first observed true poll");

        Time.time = 106;
        for (int i = 0; i < 10000; i++) Poll(boss);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) Poll(boss);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"stable medical poll allocates nothing outside report intervals (allocated={allocated})");
        check(Reports().Count == 7, "ten thousand same-state polls do not spam the log");

        Time.time = 110;
        Poll(boss, true);
        check(Reports().Last().Contains("ghost=True"), "snapshot follows Ghost entry without waking the bot");
        NativePatrolDiagnostics.Forget(boss);
        Time.time = 200; Poll(boss);
        check(Reports().Last().Contains("usingObservedFor=0.0s") && Reports().Last().Contains("lastRefusal=none"), "forget releases observation and refusal history");
        NativePatrolDiagnostics.Clear();
        Time.time = 300; Poll(boss);
        check(Reports().Last().Contains("usingObservedFor=0.0s"), "raid clear resets medical ages");

        reset(); boss = Bot(WildSpawnType.bossSanitar);
        boss.Medecine = null; boss.StandBy = null; boss.GetPlayer.HandsController = null;
        Poll(boss);
        report = Reports().Single();
        check(report.Contains("using=unknown") && report.Contains("standby=unknown") && report.Contains("hands=none"), "uninitialized modules are unknown rather than reported idle");
        boss.IsDead = true; Time.time = 30; Poll(boss);
        check(Reports().Count == 1, "dead bot is forgotten without another diagnostic");
        reset();
        foreach (var role in new[] { WildSpawnType.assault, WildSpawnType.bossPartisan, WildSpawnType.marksman })
        {
            var other = Bot(role); other.Medecine.Using = true;
            for (int second = 0; second <= 100; second++) { Time.time = second; Poll(other); }
        }
        check(Reports().Count == 0, "medical observation is scoped to Sanitar and his followers");

        reset(); boss = Bot(WildSpawnType.bossSanitar);
        boss.GetPlayer.HandsController = new ThrowingHands();
        for (int i = 0; i < 10000; i++) Poll(boss);
        check(Reports().Count == 1 && Reports().Single().Contains("snapshot-error=InvalidOperationException"), "failed snapshot is harmless and bounded even within the same frame");
        Time.time = 30; Poll(boss);
        check(Reports().Count == 2, "failed diagnostic retries only at the bounded interval");
        reset();
    }
}

namespace EFT.InventoryLogic
{
    public partial class Item { public string Id, TemplateId; }
}
