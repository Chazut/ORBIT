using EFT;
using UnityEngine;

namespace Orbit
{
    public static class Log
    {
        public static readonly List<string> Lines = new();
        public static void Info(string value) => Lines.Add(value);
        public static void Warning(string value) => Lines.Add(value);
    }
}

namespace EFT
{
    public enum WildSpawnType { bossSanitar, followerSanitar, assault, bossKilla, pmcUSEC }
    public enum PatrolStatus { stay, go }
    public sealed class BotOwner
    {
        public Profile Profile = new();
        public string ProfileId => Profile.Id;
        public Medical Medecine;
        public ItemDropper ItemDropper = new();
        public PatrollingData PatrollingData = new();
        public BotSettings Settings = new();
        public float Pose = 1, Health = 440;
        public BotOwner(WildSpawnType role) { Profile.Info.Settings.Role = role; Medecine = new Medical(this); }
        public void SetPose(float pose) => Pose = pose;
    }
    public sealed class Profile { public string Id = Guid.NewGuid().ToString(); public string Nickname = "Sanitar"; public Info Info = new(); }
    public sealed class Info { public ProfileSettings Settings = new(); }
    public sealed class ProfileSettings { public WildSpawnType Role; }
    public sealed class BotSettings { public FileSettings FileSettings = new(); }
    public sealed class FileSettings { public PatrolSettings Patrol = new(); }
    public sealed class PatrolSettings { public bool RESERV_CAN_USE_MEDS = true; public float RESERVE_USE_SURGE_TIME_STAY = 35; }
    public sealed class PatrollingData { public PatrolStatus Status = PatrolStatus.stay; }
    public sealed class ItemDropper
    {
        public int RefreshCalls, DropCalls;
        public void RefreshItemToDrop() => RefreshCalls++;
        public void TryDoDrop() => DropCalls++;
    }
    public sealed class Medical
    {
        public bool Using;
        public BotSurgicalKit SurgicalKit;
        public BotFirstAid FirstAid;
        public BotStimulators Stimulators;
        public Medical(BotOwner owner) { SurgicalKit = new(owner); FirstAid = new(owner); Stimulators = new(owner); }
    }
}

public class BotSurgicalKit(BotOwner bot)
{
    public int PrepareCalls, ApplyCalls;
    public bool HaveSmth2Use = true;
    public Action Callback;
    public void SetRandomPartToHeal() { PrepareCalls++; bot.Health--; }
    public void ApplyToCurrentPart(Action callbackEndUse = null) { ApplyCalls++; bot.Medecine.Using = true; Callback = callbackEndUse; }
}
public class BotFirstAid(BotOwner bot)
{
    public int PrepareCalls, ApplyCalls;
    public bool HaveSmth2Use = true;
    public Action Callback;
    public int? Animation;
    public virtual void SetRandomPartToHeal() { PrepareCalls++; bot.Health--; }
    public void TryApplyToCurrentPart(int? varianAnim = null, Action callback = null) { ApplyCalls++; bot.Medecine.Using = true; Animation = varianAnim; Callback = callback; }
}
public class BotStimulators(BotOwner bot)
{
    public int ApplyCalls;
    public bool HaveSmt = true;
    public bool NoDelay;
    public int? Animation;
    public Action<bool> Callback;
    public void TryApply(bool noCheckDelay = false, int? animVarian = null, Action<bool> callback = null) { ApplyCalls++; bot.Medecine.Using = true; NoDelay = noCheckDelay; Animation = animVarian; Callback = callback; }
}
public enum EMedsType { surgialKit, firstAidKit, stimulator }
public enum ReserveWayResult { stay, move, drop }
public abstract class AReserveWayAction
{
    public Transform transform = new();
    protected ReserveWayResult _cuResult;
    public abstract Vector3 GoTo { get; }
    public abstract Vector3 LookShootTo { get; }
    public abstract ReserveWayResult ManualUpdate(BotOwner bot);
    public abstract void RefreshData();
    public abstract void RefreshBot();
    public abstract float TimeToUse(BotOwner owner);
    public abstract void ComeTo(BotOwner bot);
    public abstract void AutoFix();
    public abstract void DrawGizmos();
    protected void CheckWayFromParent(string name, Vector3 point) { }
    protected void CheckPoint(Vector3 point, string name) { }
}
public static class MyExtensions
{
    public static bool IsTrue100(float probability) => probability >= 100;
    public static T RandomElement<T>(this List<T> values) => values[0];
}
namespace UnityEngine
{
    public static class Time { public static float time; }
    public sealed class Transform { public Vector3 position, localPosition; }
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 zero => default;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator *(Vector3 a, float scale) => new(a.x * scale, a.y * scale, a.z * scale);
    }
    public struct Color { public Color(float r, float g, float b, float a) { } }
    public static class Gizmos { public static Color color; public static void DrawCube(Vector3 p, Vector3 s) { } public static void DrawLine(Vector3 a, Vector3 b) { } }
}
namespace UnityEngine.AI
{
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh { public static bool SamplePosition(Vector3 p, out NavMeshHit hit, float d, int mask) { hit = new() { position = p }; return true; } }
}
