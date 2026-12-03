namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a, Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    public static class Mathf
    {
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
    }
}
namespace EFT
{
    public enum WildSpawnType { marksman, assault }
    public class BotOwner { public Profile Profile=new(); public Player GetPlayer=new(); }
    public class Player { public UnityEngine.Vector3 Position; }
    public class Profile { public Info Info=new(); }
    public class Info { public Settings Settings=new(); }
    public class Settings { public WildSpawnType Role=WildSpawnType.assault; }
}
namespace Orbit.Entities
{
    public class Agent { public EFT.BotOwner Bot=new(); public UnityEngine.Vector3 Position=>Bot.GetPlayer.Position; }
    public class Squad { }
}
