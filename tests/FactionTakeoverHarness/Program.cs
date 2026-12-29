using EFT;
using Orbit.Brain;
using Orbit.Helpers;

var checks=0;
void Check(bool ok,string label) {if(!ok) throw new Exception(label);checks++;}
BotOwner Bot(WildSpawnType role,string spawn=null) {var bot=new BotOwner();bot.Profile.Info.Settings.Role=role;bot.SpawnProfileData.SpawnParams.Id_spawn=spawn;return bot;}
BotOwner KillaBrain(WildSpawnType role,bool playerScav) {var bot=Bot(role);bot.Brain.BaseBrain.Name="Killa";bot.Profile.PlayerScav=playerScav;return bot;}
foreach(var raiders in new[]{false,true})
foreach(var rogues in new[]{false,true})
{
    OrbitBrainLayer.Reset();
    var json=$"{{\"vanilla_raiders\":{raiders.ToString().ToLowerInvariant()},\"vanilla_rogues\":{rogues.ToString().ToLowerInvariant()}}}";
#if SPT5
    var cfg=OrbitJson.Deserialize<ServerConfig.FactionsSection>(json);
#else
    var cfg=Newtonsoft.Json.JsonConvert.DeserializeObject<ServerConfig.FactionsSection>(json);
#endif
    Check(cfg.VanillaRaiders==raiders && cfg.VanillaRogues==rogues,"Independent wire values");
    OrbitBrainLayer.SetVanillaRaiderExclusion(cfg.VanillaRaiders);
    OrbitBrainLayer.SetVanillaRogueExclusion(cfg.VanillaRogues);
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.pmcBot))==raiders,"Raider exclusion matrix");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.exUsec))==rogues,"Rogue exclusion matrix, no hard-coded override");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.bossGluhar)),"Gluhar remains native");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.followerGluharScout)),"Gluhar scout remains native");
    Check(OrbitBrainLayer.Excluded(KillaBrain(WildSpawnType.bossKilla,false)),"Killa remains native on the Killa brain ORBIT borrows for player scavs");
    Check(OrbitBrainLayer.Excluded(KillaBrain(WildSpawnType.assault,false)),"An AI scav on the Killa brain remains native");
    Check(!OrbitBrainLayer.Excluded(KillaBrain(WildSpawnType.assault,true)),"A player scav on the Killa brain remains controlled");
    Check(!OrbitBrainLayer.Excluded(Bot(WildSpawnType.pmcUSEC)),"PMCs remain controlled");
    Check(OrbitBrainLayer.Excluded(Bot((WildSpawnType)13702)),"White Tusk remains native");
    Check(!OrbitBrainLayer.Excluded(Bot(WildSpawnType.pmcBot,"untar_hunt")),"Owned faction hunt obeys faction toggle");
    OrbitBrainLayer.AddExcludedRoleSubstring("untar");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.pmcBot,"untar_hunt")),"Excluded faction hunt remains excluded");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.pmcBot,"unknown_hunt")),"Unknown hunt remains native");
    OrbitBrainLayer.AddExcludedRoleSubstring("ruaf");
    Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.ruafTrooper)),"Custom roles retain their own toggle");
    Check(WildSpawnType.pmcBot.IsRaider() && WildSpawnType.exUsec.IsRaider(),"Shared Ghost category remains intact");
}
#if SPT5
foreach(var old in new[]{"{}","{\"vanilla_raiders\":true}","{\"vanilla_raiders\":false}"})
{
    var cfg=OrbitJson.Deserialize<ServerConfig.FactionsSection>(old);
    Check(cfg.VanillaRogues,"Old client config retains previously native Rogues");
}
Check(new ServerConfig.FactionsSection().VanillaRaiders && new ServerConfig.FactionsSection().VanillaRogues,"Both defaults native");
foreach (bool blackDivision in new[] { false, true })
foreach (bool ruaf in new[] { false, true })
{
    OrbitBrainLayer.Reset();
    var cfg = OrbitJson.Deserialize<ServerConfig.FactionsSection>(OrbitJson.Serialize(new
        { vanilla_black_division = blackDivision, vanilla_ruaf = ruaf }));
    OrbitBrainLayer.SetVanillaBlackDivisionExclusion(cfg.VanillaBlackDivision);
    OrbitBrainLayer.SetVanillaRuafExclusion(cfg.VanillaRuaf);
    foreach (var role in new[] { WildSpawnType.blackDivision, WildSpawnType.pmcBotBlackDiv,
        WildSpawnType.pmcBotBlackDivSeason, WildSpawnType.bossBullyBlackDiv, WildSpawnType.followerBullyBlackDiv })
        Check(OrbitBrainLayer.Excluded(Bot(role)) == blackDivision, "Black Division native toggle " + role);
    foreach (var role in new[] { WildSpawnType.vsRF, WildSpawnType.vsRFFight, WildSpawnType.vsRFSniper })
        Check(OrbitBrainLayer.Excluded(Bot(role)) == ruaf, "RUAF native toggle " + role);
}
#endif
OrbitBrainLayer.Reset();
var scav = Bot(WildSpawnType.assault);
scav.Brain.Name = "Killa";
Check(OrbitBrainLayer.Excluded(scav), "Killa brain on ordinary Scav remains native");
scav.Profile.Info.MainProfileNickname = "player";
Check(!OrbitBrainLayer.Excluded(scav), "player Scav borrowing Killa brain stays eligible");
Check(OrbitBrainLayer.Excluded(Bot(WildSpawnType.bossKilla)), "native Killa remains native");
Console.WriteLine($"PASS: {checks} faction takeover checks (actual exclusion method, setters, role helpers and client config; engine doubles).");
