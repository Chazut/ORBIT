using EFT.InventoryLogic;
using EFT.HealthSystem;
using Orbit.Brain;
using Orbit.Interop;
using Orbit.Entities;

int checks = 0;
void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
var ifak = new Meds { MedKitComponent = new Kit(200, 50) };
ifak.HealthEffectsComponent.DamageEffects.Add(EDamageEffectType.HeavyBleeding, new CostSpec(30));
var a = new Agent();
var care = a.PatrolCare;
var h = a.Player.HealthController;
var inv = a.Player.InventoryController;
var aid = a.Bot.Medecine.FirstAid;
inv.Items.Add(ifak);
care.Check(a, 10);
Check(inv.Scans == 0 && aid.Calls == 0, "healthy patrol does not scan inventory");
int[] current = [27,63,44,47,60,50,50];
int[] maximum = [35,85,44,60,60,65,65];
for (int i = 0; i < 7; i++) h.Parts[i] = (current[i], maximum[i]);
care.Check(a, 20);
Check(inv.Scans == 1 && aid.CurUsingMeds == ifak && aid._bodyPartToHeal == EBodyPart.Chest, "squad1x selects his newly acquired IFAK for his injured chest");
h.Parts[(int)EBodyPart.LeftLeg] = (0,65);
h.Effects.Add((typeof(IHeavyBleeding), EBodyPart.LeftLeg));
care.Check(a, 30);
Check(aid.Calls == 2 && aid._bodyPartToHeal == EBodyPart.LeftLeg, "use the kit's bleed effect on a destroyed limb before topping up head HP");
a.Bot.Medecine.Using = true; care.Check(a, 40);
a.Bot.Medecine.Using = false; a.Bot.Memory.IsUnderFire = true; care.Check(a, 50);
a.Bot.Memory.IsUnderFire = false; a.LootHandler = new() { LootTaskRunning = true }; care.Check(a, 60);
Check(aid.Calls == 2 && inv.Scans == 2, "injuries do not interrupt combat, medical hands or a loot transaction");
a.LootHandler.LootTaskRunning = false;
var bandage = new Meds(); bandage.HealthEffectsComponent.DamageEffects[EDamageEffectType.HeavyBleeding] = new(0);
inv.Items.Clear(); inv.Items.Add(new Meds { MedKitComponent = new(0,50) }); inv.Items.Add(bandage);
care.Surgery.OnCombatWake(69);
care.Check(a, 70);
Check(aid.CurUsingMeds == bandage && aid._bodyPartToHeal == EBodyPart.LeftLeg, "tourniquet treats bleeding even on a destroyed limb");
h.Effects.Clear();
var cms = new Meds(); cms.HealthEffectsComponent.DamageEffects[EDamageEffectType.DestroyedPart] = new(1);
inv.Items.Clear(); inv.Items.Add(cms); care.Check(a, 80);
var mover = new Orbit.Systems.MovementSystem();
Check(care.Surgery.Requested && a.Bot.Medecine.SurgicalKit.Calls == 0, "approach or stop before opening a surgical kit");
care.Surgery.Update(a, mover, 80);
care.Surgery.OnCombatWake(80);
care.Check(a, 82);
Check(!care.Surgery.Requested && !care.Surgery.Holding && a.Bot.Medecine.SurgicalKit.Calls == 0, "a combat wake invalidates shelter and delays surgery only");
care.Check(a, 85);
Check(care.Surgery.Requested, "shelter is checked again after the wake grace period");
care.Surgery.Update(a, mover, 85);
care.Check(a, 86);
Check(a.Bot.Medecine.SurgicalKit.Calls == 1 && a.Bot.Medecine.SurgicalKit._bodyPartToHeal == EBodyPart.LeftLeg, "surgery uses native surgical action");
h.Refuse = true; care.Check(a, 90);
Check(a.Bot.Medecine.SurgicalKit.Calls == 1 && aid.Calls == 3, "refused treatment cannot start");
h.Refuse = false;
h.Parts = Enumerable.Repeat((50f,50f),7).ToArray();
h.Effects.Add((typeof(ILightBleeding), EBodyPart.RightArm)); inv.Items.Clear(); inv.Items.Add(bandage);
care.Check(a,100); Check(aid.Calls == 3, "heavy-only dressing does not treat light bleed, even at full HP");
var stim = new Stimulator(); stim.HealthEffectsComponent.StimulatorBuffs = "hemostatic";
stim.HealthEffectsComponent.BuffSettings.Add(new(EStimulatorBuffType.RemoveAllBloodLosses, 90, 1));
inv.Items.Add(stim); care.Check(a,110); care.Check(a,120);
Check(a.Bot.Medecine.Stimulators.Calls == 1, "hemostatic stim can treat new bleed with full HP, without repeated injection");
h.Effects.Clear(); h.Effects.Add((typeof(IFracture),EBodyPart.LeftArm)); inv.Items.Clear();
var splint = new Meds(); splint.HealthEffectsComponent.DamageEffects[EDamageEffectType.Fracture] = new(0);
inv.Items.Add(splint); care.Check(a,130);
Check(aid.CurUsingMeds == splint && aid._bodyPartToHeal == EBodyPart.LeftArm, "fracture treated at full HP");
Check(PatrolMedicalCare.Ready(a), "awake ORBIT agent eligible");
a.IsDormant = true; Check(!PatrolMedicalCare.Ready(a), "no real medical animation while asleep");
a.IsDormant = false; a.IsActive = false; Check(!PatrolMedicalCare.Ready(a), "outside ORBIT control");
bool Control(float elapsed, bool comet, bool combat=false, bool fire=false, bool usingMeds=false, bool hands=false)
    => OrbitControlPolicy.CanTakeControl(false, combat, fire, elapsed, usingMeds, hands, comet);
Check(Control(0,true) && !Control(14.99f,false) && Control(15,false), "skip grace only with COMET");
Check(Control(0,true,true) && Control(0,true,fire:true), "declined higher layers hand back despite last tick's combat and under-fire memory");
Check(!Control(40,true,usingMeds:true) && !Control(40,true,hands:true), "genuine treatment retains the hands");
CareScenarios.Run(Check);
BleedingScenarios.Run(Check);
var old = PatrolHandoff.Bind(false, typeof(string));
Check(!old.Installed && old.For("p") == HandoffCapabilities.None, "older SAIN retains vanilla handoff");
var native = PatrolHandoff.Bind(false, typeof(NativePatrolApi));
Check(native.Installed && !native.Standalone && native.For("other") == 0, "native is per actor");
for (int flags = 0; flags <= 7; flags++)
{
    NativePatrolApi.Flags = flags;
    Check((int)native.For("p") == flags, "live switch combination " + flags);
}
var legacy = PatrolHandoff.Bind(true, null);
Check(legacy.Installed && (int)legacy.For("p") == 7, "standalone retains its original bridge");
Console.WriteLine($"PASS {checks} patrol medicine and control checks.");

internal static class NativePatrolApi
{
    internal static int Flags;
    public static int GetPatrolHandoffCapabilities(string profileId) => profileId == "p" ? Flags : 0;
}
