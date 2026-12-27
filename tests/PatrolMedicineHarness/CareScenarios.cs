using Comfort.Common;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Orbit.Brain;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class CareScenarios
{
    private static void CheckMedicalHands(Action<bool,string> check)
    {
        var a = new Agent();
        var care = a.PatrolCare;
        var meds = a.Bot.Medecine;
        var selector = a.Bot.WeaponManager.Selector;
        var kit = new Meds { MedKitComponent = new(80, 50) };
        var inventory = a.Player.InventoryController;
        inventory.Items.Add(kit);
        a.Player.HealthController.Parts[(int)EBodyPart.Head] = (34, 35);
        care.Check(a, 0);
        check(care.OwnsTreatment && meds.FirstAid.CurUsingMeds == kit, "Customs patrol starts first aid on Head");
        var hands = new EFT.Player.MedsController { Item = kit };
        a.Player.HandsController = hands;
        a.Player.HealthController.Parts[(int)EBodyPart.Head] = (35, 35);
        int now = 0;
        void Wait(int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                care.ObserveHands(meds.Using, a.Player.HandsController is EFT.Player.MedsController);
                care.Check(a, ++now);
            }
        }
        meds.Using = true;
        Wait(10);
        meds.Using = meds.FirstAid.Using = false;
        hands.Callback = new();
        Wait(10);
        hands.Callback = null;
        inventory.HasEvents = true;
        Wait(10);
        inventory.HasEvents = false;
        inventory.Blocked = true;
        Wait(10);
        inventory.Blocked = false;
        a.Bot.Memory.HaveEnemy = true;
        Wait(10);
        a.Bot.Memory.HaveEnemy = false;
        selector.IsChanging = true;
        Wait(10);
        selector.IsChanging = false;
        hands.Item = new();
        Wait(10);
        hands.Item = kit;
        Wait(5);
        a.Player.HandsController = new EFT.Player.MedsController { Item = kit };
        Wait(6);
        check(selector.Draws == 0, "active treatment, native callback, inventory, combat, selector or changed kit prevent a redraw");
        Wait(1);
        check(selector.Draws == 1 && care.OwnsTreatment, "stable idle kit requests a redraw without claiming it completed");
        Wait(35);
        check(selector.Draws == 2 && care.OwnsTreatment, "failed restoration stays bounded even with the same controller");
        a.Player.HandsController = new EFT.Hands();
        Wait(2);
        check(!care.OwnsTreatment && meds.FirstAid.Calls == 1, "actual controller change releases treatment without a second dressing");

        a.Player.HealthController.Parts[(int)EBodyPart.Head] = (34, 35);
        Wait(1);
        meds.FirstAid.Using = false;
        a.Player.HandsController = hands;
        care.Release();
        Wait(10);
        check(selector.Draws == 2, "a handoff revokes authority to redraw");
    }

    internal static void Run(Action<bool,string> check)
    {
        CheckMedicalHands(check);
        var patient = new Agent();
        var care = patient.PatrolCare;
        var health = patient.Player.HealthController;
        var inv = patient.Player.InventoryController;
        var meds = patient.Bot.Medecine;
        var supplies = new Meds { MedKitComponent = new(70, 18) };
        var cms = new Meds();
        cms.HealthEffectsComponent.DamageEffects[EDamageEffectType.DestroyedPart] = new(1);
        inv.Items.Add(cms);
        health.Parts[(int)EBodyPart.LeftLeg] = (0, 65);
        var mover = new MovementSystem();
        var point = new Vector3(6,0,0);
        var world = Singleton<OrbitManager>.Instance.WaypointSystem.Points;
        world.Add(new(point, CoverCategory.Soft));
        Physics.Wall = (origin, dir) => origin.x >= 5 && dir.z > .8f;
        void Tick(float now) => care.Check(patient, now);
        Tick(1);
        check(!care.Surgery.Requested && meds.SurgicalKit.Calls == 0, "open ground and foliage cannot start surgery");
        world.Add(new(point, CoverCategory.Hard));
        NavMesh.Blocked = true;
        Tick(7);
        check(!care.Surgery.Requested, "unreachable cover leaves the patrol free to move");
        NavMesh.Blocked = false;
        patient.Bot.Memory.GoalEnemy = new() { HaveSeen = true, TimeLastSeenReal = 12,
            EnemyLastPositionReal = new Vector3(6, 0, -15) };
        Tick(13);
        check(!care.Surgery.Requested, "wall on the wrong side of a known threat is rejected");
        patient.Bot.Memory.GoalEnemy.EnemyLastPositionReal = new Vector3(6, 0, 15);
        NavMesh.Blocked = true;
        NavMesh.ConnectedAroundCorner = true;
        Tick(19);
        care.Surgery.Update(patient, mover, 19);
        check(mover.Routes == 1 && mover.Target == point && !care.Surgery.Holding && meds.SurgicalKit.Calls == 0,
            "injured patrol walks to reachable cover without opening the kit en route");
        patient.Position = point;
        care.Surgery.Update(patient, mover, 20);
        check(care.Surgery.Holding && patient.Movement.Status == MovementStatus.Stopped, "arriving at cover stops the route");
        patient.Player.Velocity = Vector3.right;
        Tick(21);
        check(meds.SurgicalKit.Calls == 0, "wait for the actual body to stop");
        patient.Player.Velocity = Vector3.zero;
        Physics.Wall = (_,_) => false;
        Tick(22);
        check(meds.SurgicalKit.Calls == 0, "recheck the actual position before surgery");
        Physics.Wall = (origin, dir) => origin.x >= 5 && dir.z > .8f;
        Tick(23);
        check(meds.SurgicalKit.Calls == 1 && meds.SurgicalKit.Using && care.OwnsTreatment, "one stationary surgery begins under physical cover");
        meds.Using = true;
        Tick(24);
        care.Surgery.Update(patient, mover, 60);
        check(meds.SurgicalKit.Calls == 1 && care.Surgery.Holding, "the route stays stopped throughout the surgery animation");

        // EFT restores one HP and reduces the maximum. Medical supplies must restore the rest.
        health.Parts[(int)EBodyPart.LeftLeg] = (1, 38);
        health.Parts[(int)EBodyPart.RightArm] = (42.75f, 50);
        meds.Using = meds.SurgicalKit.Using = false;
        care.ObserveHands(false, false);
        care.Surgery.Update(patient, mover, 61);
        check(!care.Surgery.Holding && !care.Surgery.Requested, "the normal task can resume immediately after surgery");
        inv.Items.Clear();
        inv.Items.Add(supplies);
        meds.FirstAid.Ready = false;
        Tick(62);
        check(meds.FirstAid.Calls == 0 && care.FollowUp, "native cooldown defers the next dressing and schedules a recheck");
        meds.FirstAid.Ready = true;
        var order = new List<EBodyPart>();
        for (int i = 0; i < 8; i++)
        {
            var count = meds.FirstAid.Calls;
            Tick(63 + i);
            if (meds.FirstAid.Calls == count) break;
            var target = meds.FirstAid._bodyPartToHeal;
            var kit = meds.FirstAid.CurUsingMeds.MedKitComponent;
            var (hp, max) = health.Parts[(int)target];
            float healed = Math.Min(kit.HpResource, Math.Min(kit.HpResourceRate, max - hp));
            health.Parts[(int)target] = (hp + healed, max);
            supplies.MedKitComponent = kit with { HpResource = kit.HpResource - healed };
            order.Add(target);
            check(care.OwnsTreatment && !care.Surgery.Holding && OrbitControlPolicy.CanTakeControl(false, false, false,
                20, true, true, false, care.OwnsTreatment), "ordinary healing retains patrol movement");
            meds.FirstAid.Using = false;
            care.ObserveHands(false, false);
        }
        check(order.SequenceEqual(new[]{EBodyPart.LeftLeg,EBodyPart.LeftLeg,EBodyPart.LeftLeg,EBodyPart.RightArm}),
            "heal the repaired limb over several native uses, then the remaining wound");
        check(health.Parts[(int)EBodyPart.LeftLeg] == (38f, 38f) && health.Parts[(int)EBodyPart.RightArm] == (50f,50f)
            && supplies.MedKitComponent.HpResource == 25.75f && !care.FollowUp, "only real charges restore the post-surgery maximum");
        health.Parts[(int)EBodyPart.RightArm] = (49.99999f,50);
        Tick(79);
        check(!care.OwnsTreatment && !care.FollowUp, "rounding noise does not trigger a separate heal");
        health.Parts[(int)EBodyPart.Chest] = (49.75f,50);
        Tick(80);
        check(meds.FirstAid._bodyPartToHeal == EBodyPart.Chest && care.OwnsTreatment, "fractional missing HP is eligible");
        int attempts = meds.FirstAid.Calls;
        meds.FirstAid.Using = false;
        care.ObserveHands(false, false);
        inv.Items.Add(new Meds { MedKitComponent = new(70, 18) });
        Tick(80.25f);
        check(meds.FirstAid.Calls == attempts, "unchanged HP pauses the failed item");
        Tick(80.4f);
        check(meds.FirstAid.Calls == attempts, "a different kit cannot restart unchanged chest care");
        health.Parts[(int)EBodyPart.Chest] = (45,50);
        Tick(80.5f);
        check(meds.FirstAid.Calls == attempts+1, "new damage bypasses the failed item pause");
        care.Release();
        check(!care.OwnsTreatment && !OrbitControlPolicy.CanTakeControl(false, false, false, 20, true, true),
            "a handoff never lets patrol take another controller's treatment");
        inv.Items.Clear();
        int calls = meds.FirstAid.Calls;
        Tick(81);
        check(meds.FirstAid.Calls == calls && !care.FollowUp, "empty inventory cannot grant HP or pin a bot awake");
        world.Clear();
        var interrupted = new Agent();
        var interruptedCare = interrupted.PatrolCare;
        interrupted.Player.HealthController.Parts[(int)EBodyPart.RightLeg] = (0, 60);
        interrupted.Player.InventoryController.Items.Add(cms);
        cms.HealthEffectsComponent.DamageEffects[EDamageEffectType.HeavyBleeding] = new(0);
        interrupted.Player.HealthController.Effects.Add((typeof(IHeavyBleeding), EBodyPart.RightLeg));
        world.Add(new(point, CoverCategory.Hard));
        interruptedCare.Check(interrupted, 90);
        interruptedCare.Surgery.Update(interrupted, mover, 90);
        check(!interruptedCare.Surgery.Requested && interrupted.Bot.Medecine.FirstAid.Calls == 0,
            "multi-effect surgery kit cannot start surgery or mobile first aid during bleeding");
        interrupted.Player.HealthController.Effects.Clear();
        interruptedCare.Check(interrupted, 90.5f);
        interruptedCare.Surgery.Update(interrupted, mover, 90.5f);
        check(interruptedCare.Surgery.Requested, "surgery resumes after the bleed stops");
        interrupted.Bot.Memory.IsUnderFire = true;
        interruptedCare.Surgery.Update(interrupted, mover, 91);
        check(!interruptedCare.Surgery.Requested && interrupted.Movement.Status == MovementStatus.Stopped
            && interrupted.Bot.Medecine.SurgicalKit.Calls == 0, "incoming fire abandons the approach before opening the kit");

        interrupted.Bot.Memory.IsUnderFire = false;
        interruptedCare.Check(interrupted, 100);
        interruptedCare.Surgery.Update(interrupted, mover, 100);
        int ownedRevision = interrupted.Movement.PathRevision;
        interrupted.Movement.PathRevision++;
        interruptedCare.Surgery.Update(interrupted, mover, 101);
        interruptedCare.Surgery.ReleaseRoute(interrupted);
        check(interrupted.Movement.Status == MovementStatus.Moving && interrupted.Movement.PathRevision == ownedRevision + 1
            && !interruptedCare.Surgery.Requested, "a superseding order keeps its route");
        var mobile = new Agent();
        mobile.Player.HealthController.Parts[(int)EBodyPart.RightLeg] = (0, 60);
        mobile.Player.InventoryController.Items.Add(cms);
        mobile.PatrolCare.Check(mobile, 110);
        mobile.PatrolCare.Surgery.Update(mobile, mover, 110);
        check(mobile.PatrolCare.Surgery.Requested, "surgery detour is pending before an ordinary injury is treated");
        mobile.Player.HealthController.Parts[(int)EBodyPart.LeftArm] = (27, 50);
        mobile.Player.InventoryController.Items.Add(supplies);
        mobile.PatrolCare.Check(mobile, 111);
        check(mobile.Bot.Medecine.FirstAid.Using && !mobile.PatrolCare.Surgery.Requested,
            "mobile first aid releases the surgery detour instead of stopping at cover during bandaging");
        var bleeding = new Agent();
        bleeding.Player.HealthController.Parts[(int)EBodyPart.RightLeg] = (0, 60);
        bleeding.Player.InventoryController.Items.Add(cms);
        bleeding.PatrolCare.Check(bleeding, 112);
        bleeding.PatrolCare.Surgery.Update(bleeding, mover, 112);
        check(bleeding.PatrolCare.Surgery.Requested, "a surgical approach can begin after blood loss ends");
        bleeding.Player.HealthController.Effects.Add((typeof(ILightBleeding), EBodyPart.LeftArm));
        bleeding.PatrolCare.Check(bleeding, 113);
        check(!bleeding.PatrolCare.Surgery.Requested && bleeding.Bot.Medecine.SurgicalKit.Calls == 0,
            "a fresh bleed elsewhere cancels an outstanding surgical approach even without a dressing");
        world.Clear();
    }
}
