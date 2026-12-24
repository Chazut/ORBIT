using System;
using EFT;
using EFT.Interactive;
using Orbit;
using Orbit.Entities;
using Orbit.Systems;

static class Program
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static SharedExfiltrationPoint Paid(string name = "EXFIL_ScavCooperation") => new()
    {
        name = name,
        Settings = new() { Name = name, ExfiltrationType = EExfiltrationType.SharedTimer },
        Status = EExfiltrationStatus.UncompleteRequirements,
        Requirements = new[] { new ExfiltrationRequirement { Requirement = ERequirementState.TransferItem } }
    };

    private static Squad Party(bool scav)
    {
        var squad = new Squad();
        squad.Leader.Bot.Profile.PlayerScav = scav;
        squad.Leader.Bot.Profile.Info.Side = scav ? EPlayerSide.Savage : EPlayerSide.Usec;
        squad.Leader.Bot.Profile.Info.Settings.Role = scav ? WildSpawnType.Scav : WildSpawnType.Pmc;
        return squad;
    }

    private static void Main()
    {
        FlareTests.Run(Check);
        foreach (var runtime in new[] { false, true })
        foreach (var scav in new[] { false, true })
        foreach (var solo in new[] { false, true })
        {
            var selector = new WaypointSystem("RezervBase");
            var squad = Party(scav);
            var single = solo ? squad.Leader : null;
            bool Eligible(ExfiltrationPoint exit) => selector.Eligible(squad, !scav, exit, runtime, single);
            var exit = Paid();
            Check(Eligible(exit), $"paid Scav Lands must be eligible: runtime={runtime}, scav={scav}, solo={solo}");
            foreach (var status in Enum.GetValues<EExfiltrationStatus>())
            {
                exit.Status = status;
                var available = status is EExfiltrationStatus.UncompleteRequirements or EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown;
                Check(Eligible(exit) == available, $"paid exit respects live {status}");
            }
            exit = Paid();
            exit.Requirements[0].Requirement = ERequirementState.ScavCooperation;
            Check(!Eligible(exit), "SharedTimer alone must not bypass coop");
            exit.Settings.ExfiltrationType = EExfiltrationType.Individual;
            exit.Status = EExfiltrationStatus.RegularMode;
            Check(!Eligible(exit), "vanilla coop stays unavailable");
            exit = Paid();
            exit.Settings.ExfiltrationType = EExfiltrationType.Individual;
            Check(!Eligible(exit), "unsupported payment without SharedTimer stays unavailable");
            foreach (var requirement in new[] { ERequirementState.ScavCooperation, ERequirementState.WorldEvent,
                         ERequirementState.HasItem, ERequirementState.Reference, ERequirementState.Train })
            {
                exit = Paid();
                exit.Requirements = new[] { exit.Requirements[0], new ExfiltrationRequirement { Requirement = requirement } };
                Check(!Eligible(exit), $"payment cannot bypass remaining {requirement}");
            }
            foreach (var name in new[] { "EXFIL_Train", "EXFIL_Cliff", "EXFIL_Bunker", "EXFIL_Bunker_D2", "another_paid_exit" })
                Check(!Eligible(Paid(name)), $"new exception does not authorize {name}");
            exit = Paid();
            exit.Requirements = null;
            Check(!Eligible(exit), "missing requirements are not evidence of paid conversion");
            exit.Requirements = Array.Empty<ExfiltrationRequirement>();
            Check(!Eligible(exit), "empty requirements are not paid conversion");
            exit = Paid();
            exit.Requirements = new[] { (ExfiltrationRequirement)null, exit.Requirements[0] };
            Check(Eligible(exit), "null requirement entry does not hide valid payment");
            exit.Settings = null;
            Check(!Eligible(exit), "unloaded settings remain unavailable");
            exit = Paid();
            exit.Requirements[0].Requirement = ERequirementState.None;
            exit.Settings.ExfiltrationType = EExfiltrationType.Individual;
            exit.Status = EExfiltrationStatus.RegularMode;
            Check(!Eligible(exit), "free conversion is outside this paid-only change");
            exit = Paid();
            exit.Settings.Name = "";
            Check(Eligible(exit), "scene name identifies Scav Lands");
            exit = Paid();
            exit.name = "scene_wrapper";
            Check(Eligible(exit), "settings name identifies Scav Lands");
            exit.Settings.Name = "unrelated";
            Check(!Eligible(exit), "unrelated exit stays unavailable");

            ServerConfig.Loot.ExtractAllowedFor = ExtractFaction.None;
            Check(!Eligible(Paid()), "disabled extraction factions stay disabled");
            ServerConfig.Loot.ExtractAllowedFor = ExtractFaction.Pmc | ExtractFaction.PlayerScav;
            if (!runtime) Check(!selector.Eligible(squad, null, Paid(), runtime, single), "unknown faction stays unavailable");

            // Runtime requirements are read again after a conversion, without caching the initial coop state.
            exit = Paid();
            exit.Requirements[0].Requirement = ERequirementState.ScavCooperation;
            Check(!Eligible(exit), "initial coop state is blocked");
            exit.Requirements[0].Requirement = ERequirementState.TransferItem;
            Check(Eligible(exit), "late paid conversion is recognized");
            exit.Requirements[0].Requirement = ERequirementState.ScavCooperation;
            Check(!Eligible(exit), "restored cooperation is blocked again");

            // Existing native entrances and conditional routes retain their policy.
            foreach (var name in new[] { "EXFIL_Bunker_D2", "EXFIL_Bunker" })
            {
                var bunker = new ExfiltrationPoint { name = name, MultiStep = true, Active = true };
                Check(Eligible(bunker) == !scav, $"active {name} keeps its PMC restriction");
                bunker.Active = false;
                Check(!Eligible(bunker), $"inactive {name} stays unavailable");
            }
            var sewer = new ExfiltrationPoint { name = "EXFIL_vent", Requirements = new[] {
                new ExfiltrationRequirement { Requirement = ERequirementState.Empty, Backpack = true } } };
            Check(Eligible(sewer) == !scav, "no-backpack route retains its faction restriction");
            squad.CanDropBag = false;
            Check(!Eligible(sewer), "no-backpack route retains its inventory restriction");

            foreach (var map in new[] { "Woods", "Interchange", "Lighthouse" })
            {
                var other = new WaypointSystem(map);
                Check(other.Eligible(squad, !scav, Paid(), runtime, single), $"paid conversion on {map} unchanged");
                var coop = Paid();
                coop.Requirements[0].Requirement = ERequirementState.ScavCooperation;
                Check(!other.Eligible(squad, !scav, coop, runtime, single), $"coop on {map} unchanged");
            }
        }
        foreach (var runtime in new[] { false, true })
        {
            var squad = Party(false);
            squad.Leader.Bot.Profile.Info.EntryPoint = "OtherSide";
            Check(!new WaypointSystem("rezervbase").Eligible(squad, true, Paid(), runtime),
                "selection and runtime recheck both preserve spawn entry restrictions");
            squad.Leader.Bot.Profile.Info.Side = EPlayerSide.Savage;
            Check(!new WaypointSystem("rezervbase").Eligible(squad, true, Paid(), runtime),
                "SPT 5 PMC bots reporting Side Savage keep their entry restrictions");
            squad.Leader.Bot.Profile.Info.Side = EPlayerSide.Usec;
            squad.Leader.Bot.Profile.Info.Settings.Role = WildSpawnType.Boss;
            Check(!new WaypointSystem("RezervBase").Eligible(squad, true, Paid(), runtime), "boss faction stays excluded");
        }
        foreach (var solo in new[] { false, true })
        foreach (var choice in new[] { false, true })
        {
            var squad = Party(false);
            var member = solo ? squad.Leader : null;
            var point = new Orbit.Navigation.Waypoint { Target = new ExfiltrationPoint { Settings = new() { Name = "Cellars" } } };
            var gates = new System.Collections.Generic.Dictionary<string, Door>();
            KeyedExfilAccess.BindFactoryGate(point, gates);
            Check(point.FactoryKeyedExit && !KeyedExfilAccess.Choose(squad, member, point, true),
                "Factory cannot plan a locked exit without its gate");
            gates["door_Factory_Rework_Basement_00006"] = new Door { KeyId = "5448ba0b4bdc2d02308b456c" };
            KeyedExfilAccess.BindFactoryGate(point, gates);
            UnityEngine.Random.value = choice ? .19f : .21f;
            Check(KeyedExfilAccess.Choose(squad, member, point, true) == choice, "Factory chance is capped at 20 percent");
            UnityEngine.Random.value = choice ? .21f : .19f;
            Check(KeyedExfilAccess.Choose(squad, member, point, true) == choice, "Factory choice remains stable");
            Check(!KeyedExfilAccess.Choose(squad, member, point, false), "a Scav cannot reuse a PMC's keyed exit");
            Check((solo ? squad.KeyedExfilChoice : squad.Leader.SoloKeyedExfilChoice) == null, "solo and squad rolls are independent");
        }
        Console.WriteLine($"Exfil eligibility: {checks} checks passed using production selection methods.");
    }
}
