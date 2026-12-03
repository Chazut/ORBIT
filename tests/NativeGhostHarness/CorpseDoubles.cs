using EFT;using EFT.InventoryLogic;using UnityEngine;using UnityEngine.AI;
public enum EDeadBodyWorkWay {SimpleLook,UseSurgicalKit,LootBody}
public enum EPlayerSide {Usec,Bear,Savage}public enum EPhraseTrigger {EnemyDown,OnFriendlyDown,StartHeal}public enum ETagStatus {None}
public class CorpseData {public EPlayerSide Side;public Player Player=new();public Vector3 Position,BodyPosition;public bool IsOnNavMesh=true;public BotOwner Claimed;public bool IsFreeFor(BotOwner b)=>Claimed==null||Claimed==b;public void SetUnderWork(BotOwner b)=>Claimed=b;}
public class CorpseController {public List<CorpseData> Bodies=new();public int Removed;public List<CorpseData> BodiesByGroup(BotsGroup group)=>Bodies;public void RemoveBody(CorpseData body){Removed++;Bodies.Remove(body);}}
public static class CorpseRandom {public static float Random(float a,float b)=>a;public static int RandomInclude(int a,int b)=>b;public static bool IsTrue100(float p)=>p>=100;}
public static class CorpseMath {public static float SDistHorizontal(Vector3 v)=>v.x*v.x+v.z*v.z;public static Vector3 NormalizeFastSelf(Vector3 v)=>v.normalized;public static ETagStatus GetPhraseTagFromRole(WildSpawnType r)=>0;public static int GetNearEntity(Vector3 p,List<CorpseData> b)=>0;public static bool IsPointInsideDangerZone(BotOwner b,Vector3 p)=>false;}
public static class CorpsePath {public static bool FindPath(Vector3 a,Vector3 b,out object path){path=null;return NavMesh.Passable;}}
public class CorpseTalk {public int Calls;public void Say(EPhraseTrigger p,bool sayImmediately=false,ETagStatus tag=0){Calls++;}}
public class CorpseTasks {public void RegisterDelayedTask(BotOwner b,float delay,Action a){}}
public static class CorpsePortExtensions {public static void SetDirty(this BotGrenadeController g){}public static void LookToMovingDirection(this TestSteering s){}public static void SetRandomPartToHeal(this TestFirstAid a){}public static void ApplyToCurrentPart(this TestFirstAid a,Action callback=null){}}
public partial class BotDeadBodyWork {
 public Task Pending=>_moveItemTask;public int CurrentState=>(int)_curLookState;public bool IsStaying=>_isStay;public bool IsLooking=>_lookInProgress;public int ItemIndex=>_curItemIndex;
 public void Seed(CorpseData body){_activeBody=body;ShallUse=body!=null;_nextCheckClose=-1;}
 public void Stage(int state,params Item[] items){_isStay=true;_lookInProgress=true;_curLookState=(ELookState)state;_itemsCache=new(items);_curItemIndex=0;_takeItemsLeft=items.Length;_containersCache=[new CompoundItem()];}
 public void PendingTask(Task<IResult> task)=>_moveItemTask=task;
}
namespace EFT {
 public partial class BotOwner {
  public BotDeadBodyWork DeadBodyWork;public CorpseTalk BotTalk=new();public CorpseTasks AITaskManager=new();
  public bool HasPathAndNotComplete=>Mover.ActualPathController.HavePath;public void SetTargetMoveSpeed(float v){}
  public NavMeshPathStatus GoToPoint(Vector3 p,bool slowAtTheEnd,float reachDist,bool getUpWithCheck,bool mustHaveWay)=>Mover.GoToPoint(p,slowAtTheEnd,.5f);
 }
}
namespace EFT.InventoryLogic {public class ItemSize {public int X,Y;}public class ItemTemplate {public int CreditsPrice=100;}public class ExcludedItem:Item {}}
