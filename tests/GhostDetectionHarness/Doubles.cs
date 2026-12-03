namespace UnityEngine
{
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
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
    }
}
namespace EFT
{
    public enum WildSpawnType { marksman, assault }
    public class BotOwner { public bool IsDead,NightVision; public Profile Profile=new(); public Player GetPlayer=new(); }
    public class Player { public float WeaponRange=60; public UnityEngine.Vector3 Position; }
    public class Profile { public Info Info=new(); }
    public class Info { public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role=WildSpawnType.assault; }
}
namespace Orbit.Entities
{
    public class Agent { public bool IsDormant=true; public EFT.BotOwner Bot=new(); public UnityEngine.Vector3 Position=>Bot.GetPlayer.Position; }
    public class Squad { }
}

namespace Orbit.Systems {
    // Clear daytime weather; the production model still applies darkness and NV limits.
    internal class GhostVisibility {
        internal GhostVisibilityModel.Result Read(EFT.BotOwner observer, EFT.BotOwner target, float raw,
            float darkness, bool nightVision) => GhostVisibilityModel.Calculate(raw, darkness, nightVision, 0, 1, 1, 0, 1);
    }
}
