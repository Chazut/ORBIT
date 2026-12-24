using EFT;
using UnityEngine;

public enum EBodyPart { Head, Chest, Stomach, LeftArm, RightArm, LeftLeg, RightLeg, Common }
public struct ValueStruct(float current, float maximum)
{
    public float Current = current, Maximum = maximum;
    public bool AtMaximum => Current >= Maximum;
}
internal static class GhostHealingRandom
{
    internal static float value => 0;
    internal static int Range(int min, int max) => min;
}

internal static class GhostHealingTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        float human = 600;
        NativeGhostSystem System()
        {
            reset(); human = 600;
            return new(new DoorSystem(), _ => human * human, 200);
        }
        BotOwner Bot(NativeGhostSystem system, WildSpawnType role = WildSpawnType.ruafRifleman)
        {
            var bot = new BotOwner(); bot.Profile.Info.Settings.Role = role;
            bot.Brain.LastDecision = role == WildSpawnType.ruafRifleman ? (BotLogicDecision)9021 : BotLogicDecision.simplePatrol;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot, CurLayerInfo = new AdvAssaultTargetLayer() };
            if (role == WildSpawnType.ruafRifleman)
                bot.Components[typeof(RUAFComeHome.Components.BotRuafManager)] = new RUAFComeHome.Components.BotRuafManager();
            check(system.CanSleep(bot), "checkpoint can enter Ghost before attrition");
            system.Add(bot); bot.gameObject.activeSelf = false;
            bot.Medecine.FirstAid.OnRefresh = () => bot.Medecine.FirstAid.Have2Do = Hp(bot) < 440;
            return bot;
        }
        bool Guard(BotOwner bot, BotLogicDecision action)
        {
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? result = new(action, "test");
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref result);
            return result.HasValue;
        }
        float Hp(BotOwner bot) => bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common).Current;
        void Damage(BotOwner bot, float delta) => bot.GetPlayer.HealthController.ChangeHealth(EBodyPart.RightLeg, -delta, null);
        void FirstAid(BotOwner bot)
        {
            var operation = new BotFirstAid { _owner = bot };
            operation.TryApplyToCurrentPart(); operation.ApplyToSelf();
            check(operation.Calls == 0, "inactive body never runs either first-aid operation");
        }

        // Raid168: actual production attrition/healing methods feed the native action and body guards.
        var system = System(); var group = new[] { Bot(system), Bot(system), Bot(system) };
        var driver = new GhostHealingDriver(system, group);
        Time.time = 261; driver.Wound(54);
        foreach (var bot in group) check(Hp(bot) == 386, "raid168 simulated wound applied");
        Time.time = 290.5f; driver.Poll();
        foreach (var bot in group) check(Hp(bot) == 386, "original thirty-second recovery delay retained");
        for (int i = 0; i < 50; i++) { Time.time = 291 + i * .5f; driver.Poll(); }
        foreach (var bot in group)
        {
            check(Math.Abs(Hp(bot) - 416) < .01f, "original 1.2 HP/s recovery retained");
            check(driver.Baseline(bot) == Hp(bot), "ordinary damage wake baseline follows simulated recovery");
            check(Guard(bot, BotLogicDecision.runToCover), "raid159 cover support still executes");
            bot.Mover.GoToPoint(new(5,0,0), false, .1f);
            var hp = Hp(bot);
            check(!Guard(bot, BotLogicDecision.heal), "physical heal node suppressed for raid168");
            check(system.WakeReason(bot) == null && !bot.gameObject.activeSelf, "no group wake request from simulated care");
            check(!bot.Mover.ActualPathController.HavePath && !bot.Mover.IsMoving, "heal pauses previous approach");
            check(Hp(bot) == hp && !bot.Medecine.Using && !bot.Medecine.FirstAid.Using, "guard itself adds no HP or medicine operation");
            FirstAid(bot);
            check(system.WakeReason(bot) == null, "direct first-aid calls inside native decision also remain Ghost");
        }
        var reports = Log.Messages.Count(x => x.StartsWith("NATIVE GHOST HEAL:"));
        var refreshes = group[0].Medecine.FirstAid.Refreshes;
        for (var i=0;i<1000;i++) Guard(group[0], BotLogicDecision.heal);
        check(Log.Messages.Count(x=>x.StartsWith("NATIVE GHOST HEAL:")) == reports, "medical diagnostic is rate limited");
        check(group[0].Medecine.FirstAid.Refreshes == refreshes, "native medical refresh is paced independently");
        for (int i=0;i<41;i++) { Time.time += .5f; driver.Poll(); }
        foreach (var bot in group)
        {
            check(Hp(bot) == 440, "simulated care eventually restores original maximum");
            Guard(bot, BotLogicDecision.heal);
            check(!bot.Medecine.FirstAid.Have2Do, "native medical need refreshed after recovery");
            check(Guard(bot, BotLogicDecision.holdPosition), "native guard decision resumes");
            check(system.WakeReason(bot) == null, "full recovery never queues a wake");
        }
        Time.time += 2; driver.Wound(20);
        check(!Guard(group[0], BotLogicDecision.heal) && system.WakeReason(group[0]) == null, "second simulated fight in same sleep remains supported");

        // Safety boundaries must work at both decision selection and direct physical entry points.
        foreach (var entry in new[] { "decision", "first-aid" })
        foreach (var mode in new[] { "no-provenance", "prior-injury", "new-damage", "damage-before-heal", "damage-before-second-wound",
            "enemy", "under-fire", "human", "boundary", "nan-human", "medicine", "first-aid-using", "surgery-using", "stim-using",
            "surgery-needed", "bleeding", "destroyed-part", "destroyed-by-attrition", "reload", "grenade", "missing-medicine", "pending-wake", "refresh-error", "new-sleep" })
        {
            system = System(); var bot = Bot(system); driver = new(system, bot);
            if (mode == "prior-injury") Damage(bot,8);
            if (mode != "no-provenance") driver.Wound(mode == "destroyed-by-attrition" ? 60 : 54);
            switch (mode)
            {
                case "new-damage": Damage(bot,8); break;
                case "damage-before-heal": Damage(bot,8); Time.time=31; driver.Poll(); break;
                case "damage-before-second-wound": Damage(bot,8); driver.Wound(1); break;
                case "enemy": bot.Memory.GoalEnemy=new(); break;
                case "under-fire": bot.Memory.IsUnderFire=true; break;
                case "human": human=100; break;
                case "boundary": human=200; break;
                case "nan-human": human=float.NaN; break;
                case "medicine": bot.Medecine.Using=true; break;
                case "first-aid-using": bot.Medecine.FirstAid.Using=true; break;
                case "surgery-using": bot.Medecine.SurgicalKit.Using=true; break;
                case "stim-using": bot.Medecine.Stimulators.Using=true; break;
                case "surgery-needed": bot.Medecine.SurgicalKit.HaveWork=true; break;
                case "bleeding": bot.Medecine.FirstAid.OnRefresh=()=>bot.Medecine.FirstAid.IsBleeding=true; break;
                case "destroyed-part": bot.GetPlayer.HealthController.ChangeHealth(EBodyPart.LeftArm,-6,null); break;
                case "reload": bot.WeaponManager.Reload.Reloading=true; break;
                case "grenade": bot.WeaponManager.Grenades.ThrowindNow=true; break;
                case "missing-medicine": bot.Medecine=null; break;
                case "pending-wake": NativeGhostSystem.DeferBodyOperation(bot,"reload"); break;
                case "refresh-error": bot.Medecine.FirstAid.OnRefresh=()=>throw new InvalidOperationException(); break;
                case "new-sleep": system.Remove(bot); system.Add(bot); break;
            }
            if (entry == "decision") check(!Guard(bot,BotLogicDecision.heal), "unsafe heal never executes: "+mode);
            else FirstAid(bot);
            check(system.WakeReason(bot) != null, "awake fallback preserved at "+entry+": "+mode);
        }

        system=System(); var hearing=Bot(system,WildSpawnType.assault);
        NativeGhostSystem.TryMoveOrder(hearing.Mover,new(10,0,0),.1f,out _);
        check(system.Investigate(new[]{hearing},new(5,0,0)), "hearing detour starts before medical decision");
        new GhostHealingDriver(system,hearing).Wound(54);
        Guard(hearing,BotLogicDecision.heal);
        check(system.IsInvestigating(hearing) && hearing.Mover.ActualPathController.HavePath
            && system.WakeReason(hearing)==null, "medical decision preserves active hearing route");
        Time.time=500; system.Move(hearing);
        check(!system.IsInvestigating(hearing) && hearing.Mover.TargetPoint?.x==10, "hearing still restores previous native destination");

        system=System(); var awake=Bot(system); new GhostHealingDriver(system,awake).Wound(54);
        system.Remove(awake); awake.gameObject.activeSelf=true;
        check(Guard(awake,BotLogicDecision.heal), "awake native heal action unchanged");
        var liveOperation=new BotFirstAid{_owner=awake}; liveOperation.ApplyToSelf();
        check(liveOperation.Calls==1, "awake first aid executes normally");
        awake.Brain.LastDecision=BotLogicDecision.heal;
        check(!system.CanSleep(awake), "heal is not globally whitelisted for sleep admission");
    }
}
