using EFT;
using Orbit.Systems;
using Orbit.Api;
using UnityEngine;
using System.Text.Json;
using Orbit.Server.Config;
using Orbit.Helpers;

partial class Program {
 static void NativeTests() {
  (Hearing H, object Key, BotOwner[] Bots) Native(GhostHearingCategory category=GhostHearingCategory.Goons) {
   var h=Start(); var key=new object(); var bots=new[]{new BotOwner{Category=category,Id=42},new BotOwner{Category=category,Id=43}};
   h._vanillaGroups.Add(key,bots.ToList()); foreach(var b in bots)h._vanillaDormant.Add(b); return(h,key,bots);
  }
  foreach(var category in Enum.GetValues<GhostHearingCategory>().Where(c=>c!=GhostHearingCategory.None && c!=GhostHearingCategory.OtherVanilla)) {
   var (h,key,bots)=Native(category);
   h._cfg.GhostHearingBossesPct=h._cfg.GhostHearingCultistsPct=50;
   h.Noise(new(0),350,false,4); h.Tick();
   var events=OrbitTelemetry.DrainGhostHearing();
   Check(h._nativeGhosts.Started==1 && bots.All(b=>b.Investigating),"native dispatch "+category);
   Check(events.Count==1 && events[0].Personality==category.ToString() && events[0].SquadId==-43,"native telemetry category and identity "+category);
   Check(h.GetNativeGhostHearingState(bots[0].ProfileId).State=="Investigating","native leader circle "+category);
   Check(h.GetNativeGhostHearingState(bots[1].ProfileId).Range==0,"no duplicate follower circle");
   h._vanillaGroups[key].Clear();
   Check(events[0].MemberProfileIds.Length==2 && events[0].MemberProfileIds[1]==bots[1].ProfileId,"membership copied before pooled group mutation");
  }
  foreach(var mode in new[]{"off","movement-off","native-off","awake","fighting","busy","investigating","guard","zero","other-vanilla","budget","own","short","near","far"}) {
   var(h,key,bots)=Native();
   switch(mode) {
    case "off":h._hearingEnabled=false;break;case "movement-off":h.GhostMovementEnabled=false;break;
    case "native-off":h._cfg.NativeGhostMovement=false;break;case "awake":bots[1].Asleep=false;break;
    case "fighting":bots[1].Fighting=true;break;case "busy":bots[1].Busy=true;break;
    case "investigating":bots[1].Investigating=true;break;case "guard":bots[1].Category=GhostHearingCategory.None;break;
    case "zero":h._cfg.GhostHearingGoonsPct=0;break;case "budget":NativeGhostNavigation.QueryAvailable=false;break;
    case "other-vanilla":foreach(var b in bots)b.Category=GhostHearingCategory.OtherVanilla;break;
    case "near":bots[0].Position=new(39);break;case "far":bots[0].Position=new(351);break;
   }
   h.Noise(new(0),350,false,mode=="short"?3:4,profile:mode=="own"?bots[1].ProfileId:null); h.Tick();
   Check(h._nativeGhosts.Started==0 && UnityEngine.Random.Calls==0 && OrbitTelemetry.DrainGhostHearing()==null,"native gated "+mode);
   if(mode=="budget") {NativeGhostNavigation.QueryAvailable=true;Time.time+=2;h.Tick();Check(h._nativeGhosts.Started==1,"budget postpones roll without losing it");}
  }
  {
   var(h,key,bots)=Native(); h.Noise(new(0),350,true);h.Tick();
   foreach(var b in bots)b.Investigating=false;
   h.Noise(new(-100),350,true);Time.time+=2;h.Tick();
   Check(h._nativeGhosts.Started==1 && h.GetNativeGhostHearingState(bots[0].ProfileId).State=="Cooldown","native cooldown across sounds");
   Time.time+=151;h.Noise(new(0),350,true);h.Tick();
   Check(h._nativeGhosts.Started==2,"native cooldown expires");
  }
  {
   var(h,key,bots)=Native(); h._nativeGhosts.Reachable=false;h.Noise(new(0),350,true);h.Tick();
   Check(!OrbitTelemetry.DrainGhostHearing()[0].Investigate && !bots[0].Investigating,"unreachable source preserves original route");
   Time.time+=2;h.Tick();Check(UnityEngine.Random.Calls==1,"failed source not retried every poll");
  }
  {
   var(h,key,bots)=Native(); var other=new BotOwner{Id=44,Category=GhostHearingCategory.Scav};
   h._cfg.GhostHearingGoonsPct=0; h._cfg.GhostHearingScavPct=100; h._vanillaGroups.Add(new object(),new(){other});h._vanillaDormant.Add(other);
   h.Noise(new(0),350,true);h.Tick();
   Check(!bots[0].Investigating && other.Investigating,"distinct category settings in same raid");
   var data=RAID_REVIEW.Orbit_Integration.GetGhostHearing("native-session",5000);
   Check(data.Count==1 && data[0].profileId==other.ProfileId && data[0].squadId==-45 && data[0].investigate==1,"RR accepts native telemetry identity");
  }
  {
   var(h,key,bots)=Native(GhostHearingCategory.UntarHunters);
   var ruaf=new BotOwner{Id=44,Category=GhostHearingCategory.RuafHunters};
   h._vanillaGroups.Add(new object(),new(){ruaf});h._vanillaDormant.Add(ruaf);
   h._cfg.GhostHearingUntarRuafHuntersPct=0;h.Noise(new(0),350,true);h.Tick();
   Check(!bots[0].Investigating && !ruaf.Investigating && UnityEngine.Random.Calls==0,"combined hunter setting disables UNTAR and RUAF");
   h._cfg.GhostHearingUntarRuafHuntersPct=50;Time.time+=2;h.Tick();
   var events=OrbitTelemetry.DrainGhostHearing();
   Check(bots.All(b=>b.Investigating) && ruaf.Investigating && h._nativeGhosts.Started==2,"combined hunter setting enables both factions");
   Check(events.Count==2 && events[0].Chance==events[1].Chance,"both hunter factions use the same probability");
   Check(events.Select(e=>e.Personality).ToHashSet().SetEquals(new[]{"UntarHunters","RuafHunters"}),"combined setting retains distinct telemetry identities");
  }
  {
   var h=Start();var s=new Squad();s.Members[0].Bot.Category=GhostHearingCategory.Isb;s.Members[1].Bot.Category=GhostHearingCategory.Isb;
   h._cfg.GhostHearingIsbPct=0;h.Noise(new(0),350,true);h.Tick(s);Check(UnityEngine.Random.Calls==0,"ISB takeover respects ISB slider rather than PMC personality");
   h._cfg.GhostHearingIsbPct=100;Time.time+=2;h.Tick(s);Check(s.InvestigateNoisePosition.HasValue,"ISB takeover can investigate");
  }
  CheckFactionHearing();
  var opts = OrbitJson.With(JsonNamingPolicy.SnakeCaseLower);
  var defaults = JsonSerializer.Deserialize<GhostModeConfig>("{}", opts);
  var json = JsonSerializer.Serialize(defaults, opts);
  var restored = JsonSerializer.Deserialize<GhostModeConfig>(json, opts);
  var client = OrbitJson.Deserialize<ServerConfig.GhostModeSection>(json, opts);
  var expected = new Dictionary<string, int>
  {
   ["Scav"]=30, ["Goons"]=75, ["Bosses"]=30, ["Cultists"]=0, ["Raiders"]=50, ["Rogues"]=50,
   ["Bloodhounds"]=50, ["Ruaf"]=50, ["BlackDivision"]=75, ["UntarRuafHunters"]=50,
   ["RoguesVsRaiders"]=50, ["ArmyOfTwo"]=75, ["Isb"]=75
  };
  var legacy = new HashSet<string> { "UntarRuafHunters", "RoguesVsRaiders", "ArmyOfTwo", "Isb" };
  foreach (var (group, value) in expected)
  {
   var name = "GhostHearing" + group + "Pct";
   var field = typeof(ServerConfig.GhostModeSection).GetField(name);
   Check(field != null && (int)field.GetValue(client) == value, "client default or server value " + name);
   var property = typeof(GhostModeConfig).GetProperty(name);
   if (legacy.Contains(group))
    Check(property == null, "legacy field is client-only " + name);
   else
    Check(property != null && (int)property.GetValue(defaults) == value && (int)property.GetValue(restored) == value,
        "server defaults and save/load " + name);
  }
 }

 static void CheckFactionHearing()
 {
  foreach (var (role, expected) in new[]
  {
   (WildSpawnType.vsRF, GhostHearingCategory.Ruaf),
   (WildSpawnType.vsRFFight, GhostHearingCategory.Ruaf),
   (WildSpawnType.vsRFSniper, GhostHearingCategory.Ruaf),
   (WildSpawnType.blackDivision, GhostHearingCategory.BlackDivision),
   (WildSpawnType.pmcBotBlackDiv, GhostHearingCategory.BlackDivision),
   (WildSpawnType.pmcBotBlackDivSeason, GhostHearingCategory.BlackDivision),
   (WildSpawnType.bossBullyBlackDiv, GhostHearingCategory.BlackDivision),
   (WildSpawnType.followerBullyBlackDiv, GhostHearingCategory.BlackDivision)
  })
  {
   var bot = new BotOwner();
   bot.Profile.Info = new();
   bot.Profile.Info.Settings.Role = role;
   Check(GhostHearingPolicy.Category(bot) == expected, "native role classified by hearing policy " + role);
  }

  foreach (var enabled in new[] { GhostHearingCategory.Ruaf, GhostHearingCategory.BlackDivision, GhostHearingCategory.RuafHunters })
  foreach (bool suppressed in new[] { false, true })
  {
   var h = Start();
   var server = new GhostModeConfig
   {
    GhostHearingRuafPct = enabled == GhostHearingCategory.Ruaf ? 100 : 0,
    GhostHearingBlackDivisionPct = enabled == GhostHearingCategory.BlackDivision ? 100 : 0,
    GhostHearingVanillaRange = 240, GhostHearingVanillaSuppressedRange = 110
   };
   var opts = OrbitJson.With(JsonNamingPolicy.SnakeCaseLower);
   var wire = JsonSerializer.SerializeToNode(server, opts);
   wire["ghost_hearing_untar_ruaf_hunters_pct"] = enabled == GhostHearingCategory.RuafHunters ? 100 : 0;
   wire["ghost_hearing_factions_range"] = 480;
   wire["ghost_hearing_factions_suppressed_range"] = 160;
   h._cfg = OrbitJson.Deserialize<ServerConfig.GhostModeSection>(wire.ToJsonString(), opts);
   void Add(int id, WildSpawnType role, string spawn = null)
   {
    var bot = new BotOwner { Id = id };
    bot.Profile.Info = new();
    bot.Profile.Info.Settings.Role = role;
    bot.SpawnProfileData.SpawnParams.Id_spawn = spawn;
    h._vanillaGroups.Add(new object(), new() { bot });
    h._vanillaDormant.Add(bot);
   }
   Add(40, WildSpawnType.vsRF);
   Add(41, WildSpawnType.pmcBotBlackDiv);
   Add(42, WildSpawnType.pmcBot, "ruaf_hunt");
   h.Noise(new(0), suppressed ? 120 : 350, false, 4);
   h.Tick();
   var heard = OrbitTelemetry.DrainGhostHearing();
   var range = enabled == GhostHearingCategory.RuafHunters ? (suppressed ? 160 : 480) : (suppressed ? 110 : 240);
   Check(heard?.Count == 1 && heard[0].Personality == enabled.ToString() && h._nativeGhosts.Started == 1,
       "independent native and legacy settings " + enabled);
   Check(heard[0].Range == range, "native and legacy listener ranges " + enabled);
  }
 }
}
