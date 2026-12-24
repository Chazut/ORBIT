global using Il2CppSystem = global::System;
using System.Runtime.CompilerServices;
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
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetRandomPartToHeal() { PrepareCalls++; bot.Health--; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyToCurrentPart(Action callbackEndUse = null) { ApplyCalls++; bot.Medecine.Using = true; Callback = callbackEndUse; }
}
public class BotFirstAid(BotOwner bot)
{
    public int PrepareCalls, ApplyCalls;
    public bool HaveSmth2Use = true;
    public Action Callback;
    public int? Animation;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void SetRandomPartToHeal() { PrepareCalls++; bot.Health--; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TryApplyToCurrentPart(int? varianAnim = null, Action callback = null) { ApplyCalls++; bot.Medecine.Using = true; Animation = varianAnim; Callback = callback; }
}
public class BotStimulators(BotOwner bot)
{
    public int ApplyCalls;
    public bool HaveSmt = true;
    public bool NoDelay;
    public int? Animation;
    public Action<bool> Callback;
    [MethodImpl(MethodImplOptions.NoInlining)]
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

// IL2CPP exposes only the signatures. The doubles recreate the sequence of
// ambient animation requests and leave the medicine policy to the real patches.
namespace Orbit.Helpers
{
    internal static class NativeShare { internal static int SharedWith(System.Reflection.MethodInfo method) => 0; }
}
public abstract class PatrolPoint : AReserveWayAction
{
    protected bool _shallStartInteract;
    protected float At;
    public Action OnUpdate;
    public override float TimeToUse(BotOwner owner) => owner.Settings.FileSettings.Patrol.RESERVE_USE_SURGE_TIME_STAY;
    public override void ComeTo(BotOwner bot) { _shallStartInteract = true; At = Time.time + .3f; }
    public override Vector3 GoTo => default;
    public override Vector3 LookShootTo => default;
    public override void RefreshData() { }
    public override void RefreshBot() { }
    public override void AutoFix() { }
    public override void DrawGizmos() { }
    protected static ReserveWayResult Result(BotOwner bot) =>
        bot.PatrollingData.Status == PatrolStatus.stay ? ReserveWayResult.stay : ReserveWayResult.move;
    protected static void Surgery(BotOwner bot)
    {
        bot.Medecine.SurgicalKit.SetRandomPartToHeal();
        bot.Medecine.SurgicalKit.ApplyToCurrentPart();
    }
}

public sealed class DropItemAndHealReservWay : PatrolPoint
{
    private bool dropped;
    public override void ComeTo(BotOwner bot) { base.ComeTo(bot); dropped = false; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override ReserveWayResult ManualUpdate(BotOwner bot)
    {
        OnUpdate?.Invoke();
        if (_shallStartInteract && Time.time >= At)
        {
            if (!dropped)
            {
                bot.ItemDropper.RefreshItemToDrop();
                bot.ItemDropper.TryDoDrop();
                dropped = true;
                At = Time.time + 3;
            }
            else { _shallStartInteract = false; Surgery(bot); }
        }
        return Result(bot);
    }
}

public sealed class UseSurgeKitReservWay : PatrolPoint
{
    public float ChaceToUse100, ChaceToSit100;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override ReserveWayResult ManualUpdate(BotOwner bot)
    {
        OnUpdate?.Invoke();
        if (_shallStartInteract && Time.time >= At)
        {
            _shallStartInteract = false;
            if (MyExtensions.IsTrue100(ChaceToSit100)) bot.SetPose(0);
            if (MyExtensions.IsTrue100(ChaceToUse100))
            {
                if (bot.Medecine.SurgicalKit.HaveSmth2Use) Surgery(bot);
                else if (bot.Medecine.FirstAid.HaveSmth2Use)
                {
                    bot.Medecine.FirstAid.SetRandomPartToHeal();
                    bot.Medecine.FirstAid.TryApplyToCurrentPart();
                }
                else if (bot.Medecine.Stimulators.HaveSmt) bot.Medecine.Stimulators.TryApply();
            }
        }
        return Result(bot);
    }
}
