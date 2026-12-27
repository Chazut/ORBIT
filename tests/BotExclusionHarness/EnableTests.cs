using Comfort.Common;
using EFT;
using Orbit.Api;
using Orbit.Brain;
using Orbit.Core;
using UnityEngine;

static class EnableTests
{
    private sealed class MedicalHands : IMedsController { }

    internal static void Run(Action<bool,string> check)
    {
        OrbitManager Raid() { Time.time=100; return Singleton<OrbitManager>.Instance=new(); }
        void Tick(OrbitManager m) { Time.time+=.3f;m.BotExclusions.Tick(); }
        Singleton<OrbitManager>.Instance=null;
        check(!OrbitBotControl.EnableBot(new()),"enable without raid refused");
        var m=Raid();
        foreach(var invalid in new BotOwner[]{null,new(){IsDead=true},new(){BotState=EBotState.Disposed},
            new(){GetPlayer=new(){IsYourPlayer=true}},new(){GetPlayer=new(){AIData=new(){IsAI=false}}}})
            check(!OrbitBotControl.EnableBot(invalid),"enable rejects invalid/dead/human");
        check(!Task.Run(()=>OrbitBotControl.EnableBot(new())).Result,"enable checks thread before Unity access");
        var bot=new BotOwner();var peer=new BotOwner{Group=bot.Group};
        var layer=new OrbitBrainLayer(bot,19);var peerLayer=new OrbitBrainLayer(peer,19);
        var peerAgent=m.Roster.GetAgent(peer);var initial=m.Roster.GetAgent(bot);
        check(OrbitBotControl.EnableBot(bot)&&ReferenceEquals(initial,m.Roster.GetAgent(bot)),"already enabled no-op preserves agent");
        bot.Brain.BaseBrain.Select("OrbitBrainLayer");
        for(int i=0;i<5;i++)
        {
            var old=m.Roster.GetAgent(bot);
            check(OrbitBotControl.ExcludeBot(bot,"PBT"),"exclude accepted");
            Tick(m);
            check(!layer.IsActive()&&m.Roster.GetAgent(bot)==null,"excluded layer inert and detached");
            check(OrbitBotControl.EnableBot(bot,"PBT"),"enable accepted");
            check(OrbitBotControl.EnableBot(bot,"PBT"),"duplicate enable accepted");
            check(OrbitBotControl.IsBotExcluded(bot)&&m.Roster.GetAgent(bot)==null,"enable is deferred");
            Tick(m);
            var current=m.Roster.GetAgent(bot);
            check(!OrbitBotControl.IsBotExcluded(bot)&&layer.IsActive(),"layer returns after enable");
            check(current!=null&&!ReferenceEquals(current,old)&&!current.LootHandler.Retired,"fresh agent and usable loot handler");
            check(current.IsActive,"same active brain layer restored even without a layer-change event");
            check(current.Squad==peerAgent.Squad&&peerAgent.Squad.Members.Count==2,"rejoins group without duplicates or changing peers");
            check(m.DoorSystem.Registered.Contains(bot.GetPlayer.CharacterController.GetCollider()),"door ownership restored");
            check(bot.Brain.BaseBrain.Subscribers==1,"no event subscription multiplication across toggles");
        }
        // Combat observed while excluded must still gate control and its 15s post-combat grace.
        OrbitBotControl.ExcludeBot(bot);Tick(m);
        bot.Brain.BaseBrain.Select("SAIN : Combat Layer");
        OrbitBotControl.EnableBot(bot);Tick(m);
        check(!layer.IsActive()&&!m.Roster.GetAgent(bot).IsActive,"enable cannot override active SAIN combat");
        bot.Brain.BaseBrain.Select("Patrol");check(!layer.IsActive(),"post-combat grace retained");
        Time.time+=16;check(layer.IsActive(),"control eligible after grace");
        bot.Medecine.Using=true;check(!layer.IsActive(),"enable retains real medical operation gate");bot.Medecine.Using=false;
        bot.GetPlayer.HandsController = new MedicalHands();
        check(!layer.IsActive(), "medical hands retain control after the medicine flag clears");
        bot.GetPlayer.HandsController = null;
        check(layer.IsActive(), "patrol resumes once the medical controller releases the hands");
        bot.Memory.IsUnderFire=true;check(!layer.IsActive(),"under-fire gate retained");bot.Memory.IsUnderFire=false;
        // Both directions in one frame. Cleanup stays safe even if loot was retired already.
        OrbitBotControl.ExcludeBot(bot);OrbitBotControl.EnableBot(bot);Tick(m);
        check(!OrbitBotControl.IsBotExcluded(bot)&&layer.IsActive(),"exclude then enable before tick ends enabled");
        OrbitBotControl.ExcludeBot(bot);OrbitBotControl.EnableBot(bot);OrbitBotControl.ExcludeBot(bot);Tick(m);
        check(OrbitBotControl.IsBotExcluded(bot)&&m.Roster.GetAgent(bot)==null,"last exclude cancels pending enable");
        OrbitBotControl.EnableBot(bot);Tick(m);
        var ghost=m.Roster.GetAgent(bot);ghost.IsDormant=true;bot.gameObject.activeSelf=false;m.DormancySystem.Safe=false;
        OrbitBotControl.ExcludeBot(bot);Tick(m);OrbitBotControl.EnableBot(bot);Tick(m);
        check(OrbitBotControl.IsBotExcluded(bot)&&ghost.IsDormant&&!layer.IsActive(),"pending enable never bypasses safe Ghost wake");
        m.DormancySystem.Safe=true;Tick(m);
        check(!OrbitBotControl.IsBotExcluded(bot)&&bot.gameObject.activeSelf&&!m.Roster.GetAgent(bot).IsDormant,"enable completes after safe wake");
        // Exclusion before constructor, initialization, and native/config exclusions.
        var early=new BotOwner{BotState=EBotState.PreActive};OrbitBotControl.ExcludeBot(early);
        var earlyLayer=new OrbitBrainLayer(early,19);OrbitBotControl.EnableBot(early);Tick(m);
        check(m.Roster.GetAgent(early)==null&&!earlyLayer.IsActive(),"preactive spawn not forced into ORBIT");
        early.BotState=EBotState.Active;Tick(m);
        check(m.Roster.GetAgent(early)!=null&&earlyLayer.IsActive(),"early-excluded brain can become managed");
        var native=new BotOwner{ExcludedRole=true};OrbitBotControl.ExcludeBot(native);
        var nativeLayer=new OrbitBrainLayer(native,19);Tick(m);OrbitBotControl.EnableBot(native);Tick(m);
        check(!OrbitBotControl.IsBotExcluded(native)&&!nativeLayer.IsActive()&&m.Roster.GetAgent(native)==null,"enable never overrides role opt-out");
        // Partial attachment errors are isolated, retained, cleaned and retried.
        OrbitBotControl.ExcludeBot(bot);Tick(m);OrbitBotControl.EnableBot(bot);m.DoorSystem.ThrowRegister=true;Tick(m);
        check(OrbitBotControl.IsBotExcluded(bot)&&!layer.IsActive()&&!m.Roster.GetAgent(bot).IsActive,"attachment failure keeps bot inert");
        m.DoorSystem.ThrowRegister=false;Tick(m);
        check(!OrbitBotControl.IsBotExcluded(bot)&&peerAgent.Squad.Members.Count==2,"failed attachment retried with no orphan squad member");
        // Brain replacement only reconnects the latest layer; a brain without ORBIT never gains it.
        OrbitBotControl.ExcludeBot(bot);Tick(m);
        var oldBrain=bot.Brain.BaseBrain;bot.Brain.BaseBrain=new();var replacement=new OrbitBrainLayer(bot,19);
        oldBrain.Select("OrbitBrainLayer");check(!layer.IsActive()&&oldBrain.Subscribers==0,"stale brain unsubscribed and inactive");
        OrbitBotControl.EnableBot(bot);Tick(m);
        check(replacement.IsActive()&&!layer.IsActive(),"only current replacement brain reattached");
        OrbitBotControl.ExcludeBot(bot);Tick(m);bot.Brain.BaseBrain=new();OrbitBotControl.EnableBot(bot);Tick(m);
        check(m.Roster.GetAgent(bot)==null&&!replacement.IsActive(),"replacement brain with no ORBIT layer not hijacked");
        // A native body may regain Ghost eligibility without acquiring an ORBIT agent.
        var sleeper=new BotOwner();sleeper.gameObject.activeSelf=false;m.DormancySystem._vanillaDormant.Add(sleeper);
        OrbitBotControl.ExcludeBot(sleeper);OrbitBotControl.EnableBot(sleeper);Tick(m);
        check(sleeper.gameObject.activeSelf&&!OrbitBotControl.IsBotExcluded(sleeper)&&m.Roster.GetAgent(sleeper)==null,"native Ghost wakes safely then returns to normal eligibility");
        var dying=new BotOwner();var dyingLayer=new OrbitBrainLayer(dying,19);
        OrbitBotControl.ExcludeBot(dying);Tick(m);OrbitBotControl.EnableBot(dying);dying.IsDead=true;dying.GetPlayer.Die();Tick(m);
        check(m.Roster.GetAgent(dying)==null&&!OrbitBotControl.IsBotExcluded(dying),"death during pending enable never reattaches");
        var despawn=new BotOwner();var despawnLayer=new OrbitBrainLayer(despawn,19);
        OrbitBotControl.ExcludeBot(despawn);Tick(m);OrbitBotControl.EnableBot(despawn);m.BotExclusions.Forget(despawn);Tick(m);
        check(m.Roster.GetAgent(despawn)==null&&!despawnLayer.IsActive(),"despawn cancels enable and old callback");
        check(!OrbitBotControl.IsBotExcluded(new()),"matching profile ID never inherits previous lifetime state");
        var collision=new BotOwner();var collisionLayer=new OrbitBrainLayer(collision,19);
        OrbitBotControl.ExcludeBot(collision);Tick(m);OrbitBotControl.EnableBot(collision);
        var unrelated=new Orbit.Entities.Agent{Bot=new()};m.Roster.RecycledIdLookup=unrelated;Tick(m);
        check(OrbitBotControl.IsBotExcluded(collision)&&unrelated.IsActive&&!unrelated.LootHandler.Retired,"enable never binds to reused bot ID");
        m.Roster.RecycledIdLookup=null;Tick(m);
        check(!OrbitBotControl.IsBotExcluded(collision)&&collisionLayer.IsActive(),"collision retry completes after ID is available");
        var reentrant=new BotOwner();OrbitBotControl.ExcludeBot(reentrant);Tick(m);
        m.BotExclusions.RegisterLayer(reentrant,()=> { m.AddAgent(reentrant);OrbitBotControl.ExcludeBot(reentrant); });
        OrbitBotControl.EnableBot(reentrant);Tick(m);
        check(OrbitBotControl.IsBotExcluded(reentrant)&&!m.Roster.GetAgent(reentrant).IsActive,"reentrant exclusion wins during attachment");
        Tick(m);check(m.Roster.GetAgent(reentrant)==null,"reentrant partial registration cleaned next tick");
        var obsolete=new BotOwner();OrbitBotControl.ExcludeBot(obsolete);Tick(m);
        m.BotExclusions.RegisterLayer(obsolete,()=> { m.BotExclusions.Forget(obsolete);OrbitBotControl.ExcludeBot(obsolete); });
        OrbitBotControl.EnableBot(obsolete);Tick(m);
        check(OrbitBotControl.IsBotExcluded(obsolete),"old enable never removes a newly replaced exclusion");
        check(OrbitBotControl.EnableBot(obsolete,"PBT\r\nsource"),"sanitized enable accepted");
        check(!Orbit.Log.Messages.Last().Contains('\n'),"enable source cannot inject log lines");
        m.BotExclusions.Dispose();
        check(!OrbitBotControl.EnableBot(peer)&&!peerLayer.IsActive(),"disposed runtime rejects enable and stale layer");
    }
}
