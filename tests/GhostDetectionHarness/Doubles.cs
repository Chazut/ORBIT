namespace UnityEngine
{
    public static class Random { public static float value; }
    public static class Time { public static float time; }
    public struct Vector3(float x, float y, float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);
        public static Vector3 operator -(Vector3 a, Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    public static class Mathf
    {
        public static float Clamp01(float v)=>Math.Clamp(v,0f,1f);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Sqrt(float v)=>MathF.Sqrt(v);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
    }
}
namespace EFT
{
    public enum WildSpawnType { marksman, assault, shooterBTR }
    public class BotOwner { public bool IsDead,NightVision; public object BotsGroup; public Profile Profile=new(); public Player GetPlayer=new(); }
    public enum EPlayerSide { Savage, Usec }
    public class Player
    {
        public float WeaponRange=60;
        public UnityEngine.Vector3 Position;
        public Profile Profile=new();
        public EPlayerSide Side=>Profile.Side;
        public string ProfileId;
        public Health HealthController=new();
        public bool Active=true;
    }
    public class Health { public bool IsAlive=true; }
    public class Profile { public Info Info=new(); public string Nickname; public EPlayerSide Side; }
    public class Info { public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role=WildSpawnType.assault; }
}
namespace Orbit.Entities
{
    public class Agent { public bool IsDormant=true, Scoped=true; public EFT.BotOwner Bot=new(); public EFT.Player Player=>Bot.GetPlayer; public UnityEngine.Vector3 Position=>Player.Position; }
    public class Squad { public readonly List<Agent> Members=new(); public Orbit.Systems.RushPlan Rush; }
}

namespace Orbit.Helpers
{
    internal static class ServerConfig { public static RushSettings Rush=new(); }
    internal class RushSettings { public bool Enabled=true; public float SniperMinZoom=4f; }
    internal static class BotTypeUtils { public static bool IsScavSide(EFT.Profile profile)=>profile.Side==EFT.EPlayerSide.Savage; }
}

namespace Orbit
{
    internal static class Log { public static void Debug(string message) { } public static void Info(string message) { } }
}

namespace Orbit.Systems {
    public class RushPlan { public SniperPlan Sniper=new(); }
    public class SniperPlan { public Orbit.Entities.Agent ContactObserver; }
    internal static class SniperEquipment { internal static bool Eligible(Orbit.Entities.Agent a,float minimumZoom)=>a.Scoped; }
    // Clear daytime weather; the production model still applies darkness and NV limits.
    internal class GhostVisibility {
        internal GhostVisibilityModel.Result Read(EFT.BotOwner observer, EFT.BotOwner target, float raw,
            float darkness, bool nightVision) => GhostVisibilityModel.Calculate(raw, darkness, nightVision, 0, 1, 1, 0, 1);
    }
}
