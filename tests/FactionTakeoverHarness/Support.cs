namespace EFT
{
    public enum WildSpawnType {pmcBot,exUsec,bossGluhar,followerGluharScout,bossKilla,assault,assaultGroup,pmcUSEC,pmcBEAR,bossKnight,followerBigPipe,followerBirdEye,sectantPriest,sectantWarrior,cursedAssault,arenaFighter,arenaFighterEvent,crazyAssaultEvent,ruafTrooper}
    public class BotOwner { public Profile Profile=new(); public SpawnProfileData SpawnProfileData=new(); public BotBrain Brain=new(); }
    public class BotBrain { public BaseBrain BaseBrain=new(); }
    public class BaseBrain { public string Name="PMC"; public string ShortName()=>Name; }
    public class Profile { public Info Info=new(); public string Nickname="fixture"; public bool PlayerScav; public bool WillBeAPlayerScav()=>PlayerScav; }
    public class Info { public Settings Settings=new(); public string MainProfileNickname, Nickname; }
    public class Settings { public WildSpawnType Role; }
    public class SpawnProfileData { public SpawnParams SpawnParams=new(); }
    public class SpawnParams { public string Id_spawn; }
}
namespace Orbit { public static class Log { public static void Info(string text) {} } }
namespace Orbit.Brain
{
    public partial class OrbitBrainLayer
    {
        public static bool Excluded(EFT.BotOwner bot)=>IsExcludedRole(bot);
        public static void Reset() { _excludedRoleSubstrings.Clear();LegacyUntarHunts=false;SetVanillaScavExclusion(false);SetVanillaGoonExclusion(false);SetVanillaCultistExclusion(false);SetVanillaBloodhoundExclusion(false); }
    }
}
