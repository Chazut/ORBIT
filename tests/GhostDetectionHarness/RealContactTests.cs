using EFT;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Systems;

public partial class DormancySystem
{
    private enum GhostFightsMode { Real, Simulated }
    private sealed class Config { public string GhostAwakeBehavior = "wake_ghost"; }
    private readonly Config _cfg = new();
    private GhostFightsMode _fightsMode = GhostFightsMode.Real;
    private const float _skirmishCooldown = 180, _contactChanceMul = 1;
    private const int MaxQueuedWakeGroups = 32;
    private readonly GhostContactHistory _ghostContacts = new();
    private readonly List<GhostUnit> _ghostUnits = new(), _sleepers = new();
    private readonly List<Squad> _squads = new();
    private readonly Dictionary<object, List<BotOwner>> _vanillaGroups = new();
    private readonly List<BotOwner> _nativeObservers = new();
    private readonly List<object> _stagedWakes = new(), _protected = new();
    private int _spare = int.MaxValue, _windowFights, _simulations;
    private (Agent Observer, Player Target) _handoff;
    private void QueueSniperPair(Agent observer, Player target) => _handoff = (observer, target);

    // The production resolver adds the awake opponents to this sleeping-only snapshot.
    private void BuildGhostUnits(List<Squad> squads)
    {
        _ghostUnits.Clear();
        foreach (var unit in _sleepers)
        {
            unit.Committed = false;
            _ghostUnits.Add(unit);
        }
    }

    private int SpareAwakeSlots(List<Squad> squads) => _spare;
    private static int SquadDormantCount(Squad squad) => squad.Members.Count(a => a.IsDormant);
    private int VanillaDormantCount(List<BotOwner> bots) => bots.Count(_vanillaDormant.Contains);
    private static bool IsActivatedNeighbour(Player player) => player.Active;
    private bool IsWaking(object key) => _stagedWakes.Contains(key);
    private static bool UnitsHostile(GhostUnit a, GhostUnit b) => a.IsSavage != b.IsSavage;
    private static bool UnitInFight(GhostUnit unit) => false;
    private static float ContactAggressionMul(GhostUnit a, GhostUnit b) => 1;
    private void ResolveFight(GhostUnit a, GhostUnit b, float distance, Vector3 pa, Vector3 pb) => _simulations++;
    private void WakeSquad(Squad squad, GhostWakeReason reason) => Queue(squad, reason);
    private void WakeVanillaGroup(object key, List<BotOwner> group, GhostWakeReason reason) => Queue(key, reason);
    private void Queue(object key, GhostWakeReason reason)
    {
        if (reason.Cause != GhostWakeCause.RealFight) throw new Exception("Wrong wake cause");
        _stagedWakes.Add(key);
    }
    private void ProtectWake(object key, Squad squad, GhostWakeReason reason)
    {
        if (reason.Cause != GhostWakeCause.RealFight || key as Squad != squad) throw new Exception("Wrong protection");
        _protected.Add(key);
    }

    private GhostUnit AddUnit(string key, float x, bool asleep, bool native, bool scopedPmc)
    {
        var bot = new BotOwner();
        var player = bot.GetPlayer;
        player.ProfileId = player.Profile.Nickname = key;
        player.Position = new(x, 0, 0);
        player.WeaponRange = scopedPmc ? 240 : 60;
        player.Profile.Side = scopedPmc ? EPlayerSide.Usec : EPlayerSide.Savage;
        var unit = new GhostUnit { Key = key, Label = key, IsSavage = !scopedPmc };
        if (native)
        {
            unit.VanillaKey = new object();
            unit.VanillaBots.Add(bot);
            _vanillaGroups.Add(unit.VanillaKey, unit.VanillaBots);
            if (asleep) _vanillaDormant.Add(bot);
        }
        else
        {
            unit.Squad = new Squad();
            unit.Agents.Add(new Agent { Bot = bot, IsDormant = asleep });
            unit.Squad.Members.AddRange(unit.Agents);
            _squads.Add(unit.Squad);
        }
        if (asleep) _sleepers.Add(unit);
        return unit;
    }

    private void Poll() => ResolveGhostSkirmishes(_squads);

    private static void TestRealContacts(Action<bool, string> check)
    {
        Time.time = 10;
        UnityEngine.Random.value = .1f;
        foreach (var nativeGhost in new[] { false, true })
        foreach (var nativeAwake in new[] { false, true })
        foreach (var awakeHasScope in new[] { false, true })
        {
            var d = new DormancySystem { _spare = 1 };
            var ghost = d.AddUnit("ghost", 0, true, nativeGhost, !awakeHasScope);
            var awake = d.AddUnit("awake", 140, false, nativeAwake, awakeHasScope);
            d.Poll();
            check(d._stagedWakes.SequenceEqual([ghost.Squad ?? ghost.VanillaKey]) &&
                d._protected.SequenceEqual([awake.Squad ?? awake.VanillaKey]) && d._simulations == 0,
                $"140 m mixed wake, native ghost={nativeGhost}, native awake={nativeAwake}, scoped awake={awakeHasScope}");
            d._stagedWakes.Clear();
            d.Poll();
            check(d._stagedWakes.Count == 0 && d._protected.Count == 1, "accepted contact enters pair cooldown");
        }

        static DormancySystem Pair(bool bothAsleep = false)
        {
            var d = new DormancySystem();
            d.AddUnit("scav", 0, asleep: true, native: true, scopedPmc: false);
            d.AddUnit("pmc", 140, asleep: bothAsleep, native: false, scopedPmc: true);
            return d;
        }
        static DormancySystem PostPair()
        {
            var d = Pair(true);
            var squad = d._squads.Single();
            squad.Rush = new();
            squad.Rush.Sniper.ContactObserver = squad.Members.Single();
            return d;
        }
        foreach (var reverse in new[] { false, true })
        {
            var shot = PostPair();
            var target = shot._sleepers[0].VanillaBots.Single().GetPlayer;
            var sniper = shot._sleepers[1].Agents.Single();
            shot._hiddenX = 140; // The reverse lateral ray clips cover, as on Interchange.
            if (reverse) shot._sleepers.Reverse();
            shot.Poll();
            check(shot._stagedWakes.Count == 2 && shot._handoff == (sniper, target),
                $"occupied post sees outward regardless of group order, reversed={reverse}");

            var blocked = PostPair();
            blocked._hiddenX = 0;
            if (reverse) blocked._sleepers.Reverse();
            blocked.Poll();
            check(blocked._windowFights == 0 && blocked._handoff.Observer == null,
                "a clear reverse ray cannot overrule blocked sniper sight");

            var other = new BotOwner();
            other.GetPlayer.Position.x = -12;
            var group = blocked._sleepers.Single(u => u.VanillaKey != null);
            group.VanillaBots.Add(other);
            blocked._vanillaDormant.Add(other);
            blocked.Poll();
            check(blocked._stagedWakes.Count == 2 && blocked._handoff.Target == other.GetPlayer,
                "fallback keeps the exact visible target behind a blocked nearest pair");
        }
        foreach (var reason in new[] { "travelling", "unscoped", "simulated", "opponent-only", "roll", "disabled" })
        {
            var rejected = PostPair();
            rejected._hiddenX = 140;
            var squad = rejected._squads.Single();
            switch (reason)
            {
                case "travelling": squad.Rush.Sniper.ContactObserver = null; break;
                case "unscoped": squad.Members.Single().Scoped = false; break;
                case "simulated": rejected._fightsMode = GhostFightsMode.Simulated; break;
                case "opponent-only":
                    squad.Members.Single().Player.WeaponRange = 80;
                    rejected._sleepers[0].VanillaBots.Single().GetPlayer.WeaponRange = 240;
                    break;
                case "roll": UnityEngine.Random.value = .99f; break;
                case "disabled": Orbit.Helpers.ServerConfig.Rush.Enabled = false; break;
            }
            rejected.Poll();
            check(rejected._stagedWakes.Count + rejected._simulations == 0 && rejected._handoff.Observer == null,
                $"no special contact for {reason}");
            UnityEngine.Random.value = .1f;
            Orbit.Helpers.ServerConfig.Rush.Enabled = true;
        }
        var heard = PostPair();
        var heardGroup = heard._sleepers[0];
        var near = new BotOwner();
        near.GetPlayer.Position.x = 130;
        heardGroup.VanillaBots.Add(near);
        heard._vanillaDormant.Add(near);
        heardGroup.ExtractCampers = [near];
        heard._blocked = true;
        heard.Poll();
        check(heard._stagedWakes.Count == 2 && heard._handoff.Observer == null,
            "extract hearing overrides the earlier visual candidate without assigning a target");
        var real = Pair(true);
        real._spare = 1;
        real.Poll();
        check(real._stagedWakes.Count == 0, "two sleeping opponents need two slots");
        real._spare = 2;
        real._stagedWakes.AddRange(Enumerable.Repeat(new object(), MaxQueuedWakeGroups - 1));
        real.Poll();
        check(real._stagedWakes.Count == MaxQueuedWakeGroups - 1 && real._windowFights == 0,
            "a one-slot queue cannot split a sleeping pair");
        real._stagedWakes.Clear();
        real.Poll();
        check(real._stagedWakes.Distinct().Count() == 2 && real._simulations == 0, "two ghosts wake on the same distant contact");
        var sim = Pair(true);
        sim._fightsMode = GhostFightsMode.Simulated;
        sim.Poll();
        check(sim._simulations == 1 && sim._stagedWakes.Count == 0, "simulated contact stays virtual");
        var mixed = Pair();
        mixed._fightsMode = GhostFightsMode.Simulated;
        mixed.Poll();
        check(mixed._simulations == 0 && mixed._stagedWakes.Count == 0, "no simulation against live bots");
        mixed._fightsMode = GhostFightsMode.Real;
        mixed._cfg.GhostAwakeBehavior = "sleep_awake";
        mixed.Poll();
        check(mixed._stagedWakes.Count == 0, "sleep preferred keeps its own encounter policy");

        var gated = Pair();
        var pmc = gated._squads.Single().Members.Single().Player;
        pmc.Active = false;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "initializing bots cannot cause contact");
        pmc.Active = true;
        pmc.Profile.Info.Settings.Role = WildSpawnType.shooterBTR;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "BTR gunner cannot trigger contact");
        pmc.Profile.Info.Settings.Role = WildSpawnType.assault;
        pmc.Profile.Side = EPlayerSide.Savage;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "friendly awake unit cannot trigger a distant fight");
        pmc.Profile.Side = EPlayerSide.Usec;
        pmc.WeaponRange = 60;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "no wake beyond both observers' reach");
        pmc.WeaponRange = 240;
        gated._blocked = true;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "blocked sight prevents mixed contact");
        gated._blocked = false;
        gated._spare = 0;
        gated.Poll();
        check(gated._stagedWakes.Count == 0, "no free slot defers mixed contact");
        gated._spare = 1;
        gated.Poll();
        check(gated._stagedWakes.Count == 1, "deferred contact did not burn cooldown");

        var crowd = Pair();
        crowd.AddUnit("second", 150, asleep: false, native: true, scopedPmc: true);
        crowd.Poll();
        check(crowd._stagedWakes.Count == 1 && crowd._protected.Count == 1, "one wake per sleeper per poll");

        var camper = Pair();
        var scav = camper._sleepers.Single();
        scav.ExtractCampers = [scav.VanillaBots.Single()];
        camper._squads.Single().Members.Single().Player.Position.x = 15;
        camper._blocked = true;
        camper.Poll();
        check(camper._stagedWakes.Count == 0, "mixed encounters cannot use the sleeping-only extract hearing shortcut");

        var observer = new DormancySystem { _spare = 1 };
        var sleeping = observer.AddUnit("scav", 0, asleep: true, native: false, scopedPmc: false);
        var native = observer.AddUnit("native", 140, asleep: false, native: true, scopedPmc: true);
        observer._vanillaGroups.Remove(native.VanillaKey);
        var lookout = native.VanillaBots.Single();
        lookout.BotsGroup = native.VanillaKey;
        observer._nativeObservers.Add(lookout);
        observer.Poll();
        check(observer._stagedWakes.SequenceEqual([sleeping.Squad]) && observer._protected.Count == 0,
            "an always-awake native can trigger a real fight without gaining a sleep timer");

        var shadow = Pair();
        UnityEngine.Random.value = .99f;
        shadow.Poll();
        UnityEngine.Random.value = .1f;
        Time.time += 1;
        shadow.Poll();
        check(shadow._stagedWakes.Count == 0, "failed acquisition respects the normal shadow cooldown");
        Time.time += 30;
        shadow.Poll();
        check(shadow._stagedWakes.Count == 1, "a missed contact can retry at the same distance");

        foreach (var mode in new[] { GhostFightsMode.Real, GhostFightsMode.Simulated })
        {
            var closing = Pair(true);
            closing._fightsMode = mode;
            var approaching = closing._sleepers[1].Agents.Single().Player;
            approaching.Position.x = 160;
            UnityEngine.Random.value = .99f;
            closing.Poll();
            UnityEngine.Random.value = .1f;
            Time.time += 1;
            approaching.Position.x = 120;
            closing.Poll();
            check(closing._windowFights + closing._simulations == 0, "approach retries are rate limited");
            Time.time += 2;
            approaching.Position.x = 121;
            closing.Poll();
            check(closing._windowFights + closing._simulations == 0, "small changes do not reroll acquisition");
            approaching.Position.x = 120;
            closing.Poll();
            check(closing._simulations == (mode == GhostFightsMode.Real ? 0 : 1)
                && closing._stagedWakes.Count == (mode == GhostFightsMode.Real ? 2 : 0),
                $"{mode}: two sleeping squads get the same second chance at 120 m");
            closing._stagedWakes.Clear();
            Time.time += 10;
            approaching.Position.x = 15;
            closing.Poll();
            check(closing._stagedWakes.Count == 0 && closing._windowFights + closing._simulations == 1,
                "closing to guaranteed range cannot bypass a successful encounter's cooldown");

            var flank = Pair(true);
            flank._fightsMode = mode;
            var squad = flank._sleepers[1];
            squad.Agents.Single().Player.Position.x = 15;
            flank._hiddenX = 15;
            var exposed = new Agent();
            exposed.Player.Position.x = 135;
            exposed.Player.WeaponRange = 240;
            squad.Agents.Add(exposed);
            squad.Squad.Members.Add(exposed);
            UnityEngine.Random.value = .99f;
            flank.Poll();
            check(flank._windowFights + flank._simulations == 0, "hidden member cannot grant guaranteed detection");
            UnityEngine.Random.value = .1f;
            Time.time += 3;
            flank.Poll();
            check(flank._windowFights + flank._simulations == 0, "hidden member cannot bypass a miss cooldown");
            exposed.Player.Position.x = 100;
            flank.Poll();
            check(flank._windowFights + flank._simulations == 1,
                $"{mode}: the visible squadmate can trigger contact past a blocked nearest pair");
        }
    }
}
