using Orbit.Systems;
using UnityEngine;
namespace EFT {
 public enum WildSpawnType
 {
  marksman, pmcBot, exUsec, pmcUSEC, pmcBEAR, assault, assaultGroup, bossKnight, followerBigPipe,
  followerBirdEye, sectantPriest, sectantWarrior, cursedAssault, arenaFighter, arenaFighterEvent,
  crazyAssaultEvent, blackDivision, pmcBotBlackDiv, pmcBotBlackDivSeason, bossBullyBlackDiv,
  followerBullyBlackDiv, vsRF, vsRFFight, vsRFSniper, bossBully, bossGluhar, bossKilla,
  bossKojaniy, bossSanitar, bossTagilla, bossTest, bossZryachiy, bossBoar, bossKolontay, bossPartisan
 }
 public class BotInfo { public BotSettings Settings = new(); }
 public class BotSettings { public WildSpawnType Role; }
 public class SpawnData { public SpawnParams SpawnParams = new(); }
 public class SpawnParams { public string Id_spawn; }
 public class BotOwner : Bot {
  public SpawnData SpawnProfileData = new();
  public int Id; public string ProfileId=Guid.NewGuid().ToString(); public Vector3 Position=new(100);
  public GhostHearingCategory Category=GhostHearingCategory.Pmc;
  public bool Asleep=true, Busy, Fighting, Investigating;
 }
}
namespace Orbit.Systems {
 internal static class OrbitBrainLayer { internal const bool LegacyUntarHunts = false; }
 internal static class NativeGhostAdapters { internal static bool IsWarbandMember(EFT.BotOwner bot) => false; }
 public static partial class GhostHearingPolicy
 {
  private sealed class ComponentFlag
  {
   public ComponentFlag(string type, string member, bool defaultValue, bool unknown) { }
   public bool Get(EFT.BotOwner bot) => false;
  }
  private static ComponentFlag _hunt, _untarGuard, _ruafGuard;
  private static readonly Dictionary<EFT.WildSpawnType, string> RoleNames = new();
  public static GhostHearingCategory Category(EFT.BotOwner bot) => bot.Profile.Info != null
      ? ReadCategory(bot) : bot.Profile.PlayerScav ? GhostHearingCategory.PlayerScav : bot.Category;
 }
 public static class NativeGhostNavigation {public static bool QueryAvailable=true;}
 public class NativeGhostSystem {
  public bool Reachable=true; public int Started;
  public static bool OwnsInactiveMovement(EFT.BotOwner b)=>b.Asleep;
  public bool CanInvestigate(EFT.BotOwner b)=>b.Asleep&&!b.Busy&&!b.Fighting&&!b.Investigating;
  public bool InFight(EFT.BotOwner b)=>b.Fighting;
  public bool IsInvestigating(EFT.BotOwner b)=>b.Investigating;
  public bool Investigate(IReadOnlyList<EFT.BotOwner> group,Vector3 source) {if(!Reachable)return false;Started++;foreach(var b in group)b.Investigating=true;return true;}
 }
}
