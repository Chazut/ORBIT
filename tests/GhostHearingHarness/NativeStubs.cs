using Orbit.Systems;
using UnityEngine;
namespace EFT {
 public class BotOwner : Bot {
  public int Id; public string ProfileId=Guid.NewGuid().ToString(); public Vector3 Position=new(100);
  public GhostHearingCategory Category=GhostHearingCategory.Pmc;
  public bool Asleep=true, Busy, Fighting, Investigating;
 }
}
namespace Orbit.Systems {
 public enum GhostHearingCategory {None,Pmc,PlayerScav,Scav,Goons,Bosses,Cultists,Raiders,Bloodhounds,OtherVanilla,UntarHunters,RuafHunters,RoguesVsRaiders,ArmyOfTwo,Isb,BlackDivision,Rogues}
 public static class GhostHearingPolicy {public static GhostHearingCategory Category(EFT.BotOwner b)=>b.Profile.PlayerScav?GhostHearingCategory.PlayerScav:b.Category;}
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
