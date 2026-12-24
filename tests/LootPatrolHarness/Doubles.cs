using UnityEngine;
using UnityEngine.AI;
namespace UnityEngine { public struct Vector3(float x,float y,float z) { public float x=x,y=y,z=z; } }
namespace UnityEngine.AI { public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid } }
namespace EFT
{
    public class Memory { public bool HaveEnemy,IsUnderFire; }
    public class Mover { public bool Pause=true; }
    public class BotOwner
    {
        public string ProfileId="TechHappy";public bool IsDead; public Memory Memory=new();public Mover Mover=new();
        public PatrollingData PatrollingData; public int Moves,Teleports;public float Pose;public Vector3 Position;
        public object[] Arguments;
        public BotOwner(){PatrollingData=new(this);}
        public void SetPose(float p)=>Pose=p;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public NavMeshPathStatus GoToPoint(Vector3 position,bool slowAtTheEnd=true,float reachDist=-1f,bool getUpWithCheck=false,bool mustHaveWay=true,bool mustGetUp=true,bool onlyShortTrie=false,bool force=false)
        {
            Moves++;Arguments=new object[]{position,slowAtTheEnd,reachDist,getUpWithCheck,mustHaveWay,mustGetUp,onlyShortTrie,force};
            // Engine double models the documented mustHaveWay failed-route fallback.
            if(mustHaveWay){Teleports++;Position=position;}
            return NavMeshPathStatus.PathInvalid;
        }
    }
}
public enum PatrolStatus { pause,go,stay }
public partial class PatrollingData
{
    readonly EFT.BotOwner _E07F; public PatrolStatus _prevStatus=PatrolStatus.go,_status=PatrolStatus.pause;
    public PointControl PointControl=new(); public Action OnStatus;public int Restores;
    public PatrollingData(EFT.BotOwner bot){_E07F=bot;}
    public PatrolStatus Status { get=>_status;set{_status=value;Restores++;OnStatus?.Invoke();} }
    // Route issued by a normal patrol resumption. ORBIT restores only the status.
    public void Unpause()
    {
        if (Status != PatrolStatus.pause) return;
        Status = _prevStatus;
        if (Status == PatrolStatus.go) _E07F.GoToPoint(PointControl.PatrolPoint.Position);
    }
    public void Pause(PatrolStatus previous=PatrolStatus.go){_status=PatrolStatus.pause;_prevStatus=previous;}
}
public class PointControl { public Point PatrolPoint=new(); }
public class Point { public Vector3 Position=new(31.58f,36.61f,-134.58f); }
namespace Orbit { public static class Log { public static List<string> Lines=new();public static void Info(string s)=>Lines.Add(s); public static void Warning(string s)=>Lines.Add(s);public static void Debug(string s)=>Lines.Add(s); } }
namespace Orbit.Entities { public class Agent { public bool IsActive=true,IsDormant; } }
namespace Orbit.Core { public class BotRoster { public Orbit.Entities.Agent Agent=new();public Orbit.Entities.Agent GetAgent(EFT.BotOwner bot)=>Agent; } }
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace Orbit.Looting
{
    public partial class OrbitLootHandler(EFT.BotOwner bot)
    {
        EFT.BotOwner _bot=bot;public bool DormantMode;bool HasLiveOwner => _bot != null && !_bot.IsDead;
        public LootKind CurrentTargetKind { get; set; }
        string Nick=>_bot.ProfileId;
        public void Finish()=>UnfreezeBotAfterLootSession();
    }
}

public enum GameStatus { Started, Stopping, Stopped }
public class AbstractGame { public GameStatus Status; }
