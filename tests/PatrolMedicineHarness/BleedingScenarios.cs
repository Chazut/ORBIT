using EFT.HealthSystem;
using EFT.InventoryLogic;
using Orbit.Entities;
using Orbit.Tasks.Strategies;

internal static class BleedingScenarios
{
    private static Meds Afak(float resource)
    {
        var med = new Meds { MedKitComponent = new(resource, 60) };
        med.HealthEffectsComponent.DamageEffects[EDamageEffectType.HeavyBleeding] = new(170);
        med.HealthEffectsComponent.DamageEffects[EDamageEffectType.LightBleeding] = new(30);
        return med;
    }

    internal static void Run(Action<bool, string> check)
    {
        const EBodyPart arm = EBodyPart.LeftArm;
        var a = new Agent { SoloExtractIsEmergency = true };
        var care = a.PatrolCare;
        var health = a.Player.HealthController;
        var meds = a.Bot.Medecine;
        var supplies = a.Player.InventoryController.Items;
        var cms = new Meds();
        cms.HealthEffectsComponent.DamageEffects[EDamageEffectType.DestroyedPart] = new(1);
        var kit = Afak(170);
        supplies.AddRange([cms, new Meds { MedKitComponent = new(100, 50) }, Afak(169), kit]);
        health.Parts[(int)arm] = (0, 60);
        health.Parts[(int)EBodyPart.Head] = (20, 35);
        health.Effects.Add((typeof(IHeavyBleeding), arm));
        a.Bot.Memory.IsUnderFire = true;
        care.Check(a, 0);
        check(care.FollowUp && meds.FirstAid.Calls == 0 && a.Player.InventoryController.Scans == 0,
            "a bleeding patrol defers treatment under fire and schedules a quick recheck");
        a.Bot.Memory.IsUnderFire = false;
        meds.FirstAid.Ready = false;
        care.Check(a, 1);
        check(care.FollowUp && meds.FirstAid.Calls == 0 && !care.Surgery.Requested,
            "the first aid cooldown cannot trigger surgery while bleeding");
        meds.FirstAid.Ready = true;
        care.Check(a, 2);
        check(meds.FirstAid.Calls == 1 && meds.FirstAid._bodyPartToHeal == arm && meds.FirstAid.CurUsingMeds == kit,
            "a destroyed arm needs exactly the AFAK effect cost and takes priority over head HP");
        check(health.Parts[(int)arm].Current == 0 && kit.MedKitComponent.HpResource == 170,
            "ORBIT leaves HP, bleeding and resource changes to the game");
        meds.FirstAid.Using = false;
        care.ObserveHands(false, false);
        health.Parts[(int)EBodyPart.Head] = (35, 35);
        care.Check(a, 3);
        check(meds.FirstAid.Calls == 1 && care.FollowUp, "an unchanged wound backs off after a failed AFAK");
        var tourniquet = new Meds();
        tourniquet.HealthEffectsComponent.DamageEffects[EDamageEffectType.HeavyBleeding] = new(0);
        supplies.Add(tourniquet);
        care.Check(a, 4);
        check(meds.FirstAid.Calls == 2 && meds.FirstAid.CurUsingMeds == tourniquet,
            "the failed kit does not block a dedicated tourniquet");
        meds.FirstAid.Using = false;
        care.ObserveHands(false, false);
        health.Effects.Clear();
        health.Effects.Add((typeof(ILightBleeding), arm));
        supplies.Clear();
        supplies.AddRange([cms, Afak(29)]);
        a.SoloExtractIsEmergency = false;
        care.Check(a, 5);
        check(!care.Surgery.Requested && meds.FirstAid.Calls == 2,
            "without a funded bleed treatment a destroyed arm gets neither a CMS nor a useless HP dressing");
        supplies.Add(Afak(30));
        health.Refuse = true;
        care.Check(a, 6);
        check(meds.FirstAid.Calls == 2 && !care.Surgery.Requested, "native refusal still vetoes bleed treatment");
        health.Refuse = false;
        care.Check(a, 7);
        check(meds.FirstAid.Calls == 3 && meds.FirstAid._bodyPartToHeal == arm
            && meds.FirstAid.CurUsingMeds == supplies[2], "light bleeding on a destroyed arm needs exactly 30 points");

        var other = new Agent();
        var h = other.Player.HealthController;
        h.Parts[(int)arm] = (35, 60);
        h.Effects.Add((typeof(IHeavyBleeding), arm));
        other.Player.InventoryController.Items.AddRange([Afak(170), Afak(195)]);
        other.PatrolCare.Check(other, 1);
        check(other.Bot.Medecine.FirstAid.CurUsingMeds == other.Player.InventoryController.Items[1],
            "an intact arm must budget for HP restoration before paying the bleed cost");

        var slow = new Agent { EmergencyHpLow = .63f, EmergencyHpLowTime = 0 };
        var state = slow.Player.HealthController;
        state.Effects.Add((typeof(IHeavyBleeding), arm));
        check(EmergencyRecovery.Observe(slow, 12, 305f / 440f) == RecoveryStatus.Unsafe,
            "Customs 305 HP during active blood loss must not cancel the emergency extraction");
        check(EmergencyRecovery.Observe(slow, 13, .78f) == RecoveryStatus.Unsafe,
            "a large health gain cannot override an active heavy bleed");
        state.Effects.Clear();
        state.Effects.Add((typeof(ILightBleeding), arm));
        check(EmergencyRecovery.Observe(slow, 25, .69f) == RecoveryStatus.Unsafe,
            "a light bleed also resets the emergency stability window");
        state.Effects.Clear();
        check(EmergencyRecovery.Observe(slow, 36, .69f) == RecoveryStatus.Unsafe
            && EmergencyRecovery.Observe(slow, 37, .69f) == RecoveryStatus.Stable,
            "wait for the post-bleed plateau before rejoining the squad");
        check(EmergencyRecovery.Observe(slow, 38, .59f) == RecoveryStatus.Unsafe
            && slow.EmergencyHpLow == .59f, "a fresh HP low wins over the cancellation deadline");
        check(EmergencyRecovery.Observe(slow, 39, .75f) == RecoveryStatus.Healed,
            "sufficient actual recovery cancels emergency travel once bleeding is gone");
        check(EmergencyRecovery.Observe(slow, 40, .40f) == RecoveryStatus.Unsafe
            && EmergencyRecovery.Observe(slow, 60, .40f) == RecoveryStatus.Unsafe,
            "a plateau below the danger floor does not cancel emergency travel");
    }
}
