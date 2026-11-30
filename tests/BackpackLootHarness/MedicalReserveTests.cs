using EFT.HealthSystem;
using EFT.InventoryLogic;
using Orbit.Looting;

namespace EFT.HealthSystem
{
    public enum EStimulatorBuffType { HealthRate, RemoveAllBloodLosses, Antidote, StaminaRate, Pain }
}
namespace EFT.InventoryLogic
{
    public enum EDamageEffectType { HeavyBleeding, LightBleeding, DestroyedPart, Fracture, Pain, Contusion, Intoxication, LethalIntoxication, RadExposure }
    public record DamageEffect(int Cost);
    public record Buff(EStimulatorBuffType BuffType, float Value, float Duration, float Chance = 1);
    public class MedKitComponent { public float HpResource, HpResourceRate; }
    public class HealthEffectsComponent
    {
        public Dictionary<EDamageEffectType,DamageEffect> DamageEffects = new();
        public string StimulatorBuffs;
        public Buff[] BuffSettings = [];
    }
    public partial class InventoryController
    {
        public readonly List<(EquipmentSlot slot, Meds item)> MedicalItems = new();
        public void GetAcceptableItemsNonAlloc<T>(EquipmentSlot[] slots, IList<T> result) where T : Item
        {
            foreach (var (slot, item) in MedicalItems)
                if (slots.Contains(slot) && item is T supply) result.Add(supply);
        }
    }
}

internal static class MedicalReserveTests
{
    private static Meds Kit(float points, float rate = 0) =>
        new() { MedKitComponent = new() { HpResource=points, HpResourceRate=rate } };

    private static Meds For(Meds med, EDamageEffectType effect, int cost = 0)
    {
        med.HealthEffectsComponent.DamageEffects.Add(effect,new(cost));
        return med;
    }

    internal static void Run(Action<bool,string> check)
    {
        var policy = new MedicalLootReserve();
        var ic = new InventoryController();
        void Carry(Meds med, EquipmentSlot slot = EquipmentSlot.Pockets) => ic.MedicalItems.Add((slot,med));
        bool Needs(Meds med) => policy.Needed(ic,med,out _) != null;

        var ai2 = Kit(100,50);
        foreach (int points in new[] {399,400,401})
        {
            ic.MedicalItems.Clear();
            Carry(Kit(points,50),EquipmentSlot.SecuredContainer);
            check(Needs(ai2) == (points < 400), $"HP reserve at {points}/400 including existing pouch supplies");
        }
        foreach (var injury in Enum.GetValues<EDamageEffectType>())
        {
            ic.MedicalItems.Clear();
            var held = For(Kit(2),injury);
            var candidate = For(new Meds(),injury);
            Carry(held,EquipmentSlot.TacticalVest);
            check(Needs(candidate), $"{injury}: two doses need replenishment");
            held.MedKitComponent.HpResource=3;
            check(!Needs(candidate), $"{injury}: three real doses are enough");
            held.MedKitComponent.HpResource=4;
            check(!Needs(candidate), $"{injury}: four doses also use normal looting");
            held.MedKitComponent.HpResource=1;
            check(Needs(candidate), $"{injury}: use between inspections is observed");
        }
        ic.MedicalItems.Clear();
        var bandage=For(new Meds(),EDamageEffectType.LightBleeding);
        var esmarch=For(new Meds(),EDamageEffectType.HeavyBleeding);
        bandage.StackObjectsCount=3;
        Carry(bandage);
        check(!Needs(For(new Meds(),EDamageEffectType.LightBleeding)) && Needs(esmarch),
            "three single-use light dressings do not cover a heavy bleed");
        ic.MedicalItems.Clear();
        var cms=For(Kit(3),EDamageEffectType.DestroyedPart);
        var splint=For(new Meds(),EDamageEffectType.Fracture);
        var surv=For(For(Kit(3),EDamageEffectType.DestroyedPart),EDamageEffectType.Fracture);
        Carry(surv,EquipmentSlot.Backpack);
        check(Needs(cms) && Needs(splint),"three Surv12 charges cannot fund three surgeries plus three splints");
        Carry(cms);
        check(!Needs(splint) && !Needs(For(Kit(1),EDamageEffectType.DestroyedPart)),
            "CMS covers surgery while Surv12 covers the three fractures");
        var depleted=For(Kit(0),EDamageEffectType.Fracture);
        check(policy.Needed(ic,depleted,out bool usable)==null && !usable,"a depleted multi-use splint covers no treatment");
        ic.MedicalItems.Clear();
        var ifak=For(For(Kit(209,50),EDamageEffectType.HeavyBleeding,210),EDamageEffectType.LightBleeding,30);
        Carry(ifak);
        Carry(Kit(600,50));
        check(Needs(esmarch) && !Needs(For(new Meds(),EDamageEffectType.LightBleeding)),
            "IFAK at 209 points covers three light bleeds but cannot fund a heavy bleed");
        ic.MedicalItems.Clear();
        var salewa=For(For(Kit(400,85),EDamageEffectType.HeavyBleeding,175),EDamageEffectType.LightBleeding,45);
        Carry(salewa);
        check(Needs(ai2),"HP spent on Salewa bleed treatments cannot count again toward 400 HP");
        ic.MedicalItems.Clear();
        Carry(For(Kit(2),EDamageEffectType.HeavyBleeding));
        check(Needs(esmarch),"a third tourniquet is valuable");
        check(Needs(esmarch),"a refused transaction does not count as a pickup");
        Carry(esmarch);
        check(!Needs(For(new Meds(),EDamageEffectType.HeavyBleeding)),"confirmed pickup closes the shortage");

        Meds Injector(EStimulatorBuffType type, float value = 0, float chance = 1) =>
            new() { HealthEffectsComponent=new() { StimulatorBuffs="fixture", BuffSettings=[new(type,value,60,chance)] } };
        ic.MedicalItems.Clear();
        foreach (var type in new[] { EStimulatorBuffType.HealthRate, EStimulatorBuffType.Antidote })
        {
            var stim=Injector(type,1);
            Carry(stim);
            Carry(Injector(type,1));
            check(Needs(Injector(type,1)), $"third {type} dose");
            Carry(Injector(type,1));
            check(!Needs(Injector(type,1)), $"enough {type} doses");
        }
        check(!Needs(Injector(EStimulatorBuffType.StaminaRate,10)) && !Needs(Injector(EStimulatorBuffType.HealthRate,-1))
            && !Needs(Injector(EStimulatorBuffType.HealthRate,1,.25f)), "performance buffs, damage and chance effects do not fill the reserve");
        check(Needs(Injector(EStimulatorBuffType.RemoveAllBloodLosses)), "a reliable bleed-stopping injector replenishes bleed supplies");
    }
}
