namespace EFT
{
    public enum WildSpawnType {pmcBot,exUsec,bossGluhar,followerGluharScout,assault,assaultGroup,pmcUSEC,pmcBEAR,bossKnight,followerBigPipe,followerBirdEye,sectantPriest,sectantWarrior,cursedAssault,arenaFighter,arenaFighterEvent,crazyAssaultEvent,ruafTrooper,
        bossKilla, blackDivision, pmcBotBlackDiv, pmcBotBlackDivSeason, bossBullyBlackDiv, followerBullyBlackDiv,
        vsRF, vsRFFight, vsRFSniper}
    public class Brain { public Brain BaseBrain => this; public string Name; public string ShortName() => Name; }
    public class BotOwner { public Brain Brain=new(); public Profile Profile=new(); public SpawnProfileData SpawnProfileData=new(); }
    public class Profile { public Info Info=new(); public string Nickname="fixture"; public bool PlayerScav; public bool WillBeAPlayerScav()=>PlayerScav; }
    public class Info { public string MainProfileNickname, Nickname; public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role; }
    public class SpawnProfileData { public SpawnParams SpawnParams=new(); }
    public class SpawnParams { public string Id_spawn; }
}
namespace Orbit.Interop { public enum BsgBrain { Killa } }
namespace Orbit { public static class Log { public static void Info(string text) {} } }
namespace Orbit.Brain
{
    public partial class OrbitBrainLayer
    {
        public static bool Excluded(EFT.BotOwner bot)=>IsExcludedRole(bot);
        public static void Reset() { _excludedRoleSubstrings.Clear();LegacyUntarHunts=false;
#if SPT5
            SetVanillaBlackDivisionExclusion(false);SetVanillaRuafExclusion(false);
#endif
            SetVanillaScavExclusion(false);SetVanillaGoonExclusion(false);SetVanillaCultistExclusion(false);SetVanillaBloodhoundExclusion(false); }
    }
}
