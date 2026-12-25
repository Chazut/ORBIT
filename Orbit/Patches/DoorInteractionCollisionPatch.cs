using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit.Core;
using UnityEngine;
#if SPT5
using System.Collections.Generic;
using SPTushonka.Reflection.Patching;
#else
using System;
using System.Collections;
using HarmonyLib;
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

// Issue #22, reported and investigated by Kaanori. DoorSystem owns registered
// bot/door pairs; native cleanup still owns all other interaction colliders.
internal static class DoorCollisionCleanup
{
#if SPT5
    // UnignoreCollision waits 0.5 s, then restores collision with every collider in _coroutineColliders.
    private const float NativeDelay = 0.5f;

    private struct Pending
    {
        internal MovementContext Context;
        internal float Due;
        internal int Passes;
    }

    private static readonly List<Pending> Queue = new();

    // SPT 5.0: _coroutineColliders is an interop property holding an IL2CPP array; copy it out.
    internal static Collider[] Colliders(MovementContext context)
    {
        var native = context?._coroutineColliders;
        if (native == null) return null;
        var copy = new Collider[native.Length];
        for (var i = 0; i < copy.Length; i++) copy[i] = native[i];
        return copy;
    }
#else
    internal static readonly AccessTools.FieldRef<MovementContext, Collider[]> Colliders =
        AccessTools.FieldRefAccess<MovementContext, Collider[]>("_coroutineColliders");
#endif

    internal static void Restore(MovementContext context, Collider[] colliders)
#if SPT5
        => OrbitSingleton<OrbitManager>.Instance?.DoorSystem?.ReconcileInteraction(
#else
        => Singleton<OrbitManager>.Instance?.DoorSystem?.ReconcileInteraction(
#endif
            context.CharacterController?.GetCollider(), colliders, "native-cleanup");

#if SPT5
    // SPT 5.0: 4.1 wrapped the native coroutine so each step was followed by a reconcile. The coroutine is an
    // IL2CPP IEnumerator now and a managed wrapper can't be handed back to the game, so the reconcile runs on
    // ORBIT's frame tick instead: just after the native step (0.5 s) and once more a little later.
    internal static void Schedule(MovementContext context)
    {
        if (context == null) return;
        Queue.Add(new Pending { Context = context, Due = Time.time + NativeDelay + 0.05f });
    }

    internal static void Tick()
    {
        if (Queue.Count == 0) return;
        var now = Time.time;
        for (var i = Queue.Count - 1; i >= 0; i--)
        {
            var item = Queue[i];
            if (now < item.Due) continue;
#else
    internal static IEnumerator Wrap(MovementContext context, IEnumerator original)
    {
#endif
            try
            {
#if SPT5
                if (item.Context != null) Restore(item.Context, Colliders(item.Context));
            }
            catch (System.Exception e)
            {
                Log.Debug($"DOOR COLLISION: native cleanup reconcile failed: {e.Message}");
            }
            if (++item.Passes >= 2) Queue.RemoveAt(i);
            else
            {
                item.Due = now + 0.25f;
                Queue[i] = item;
            }
        }
    }

    internal static void Clear() => Queue.Clear();
#else
            while (true)
            {
                // Read at MoveNext, not when the coroutine is created: another
                // interaction may have replaced the native array during its wait.
                var affected = Colliders(context);
                bool more;
                try { more = original.MoveNext(); }
                finally { Restore(context, affected); }
                if (!more) yield break;
                yield return original.Current;
            }
        }
        finally { (original as IDisposable)?.Dispose(); }
    }
#endif
}

public sealed class DoorInteractionCollisionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(MovementContext).GetMethod(nameof(MovementContext.IgnoreInteractionCollision));

    [PatchPrefix]
    public static void Before(MovementContext __instance, bool ignore, out Collider[] __state)
        => __state = ignore ? null : DoorCollisionCleanup.Colliders(__instance);

    [PatchPostfix]
#if SPT5
    public static void After(MovementContext __instance, bool ignore, Collider[] __state)
#else
    public static void After(MovementContext __instance, Collider[] __state)
#endif
    {
        // The native method also restores the PREVIOUS array synchronously.
        if (__state != null) DoorCollisionCleanup.Restore(__instance, __state);
#if SPT5
        // SPT 5.0: UnignoreCollision is inlined into this method (PatchCheck), so a patch on it never fires.
        // Its coroutine starts here when ignore is false; reconcile after its 0.5 s step.
        if (!ignore && OrbitSingleton<OrbitManager>.Instance?.DoorSystem != null) DoorCollisionCleanup.Schedule(__instance);
    }
}
#else
    }
}

public sealed class DoorInteractionCollisionEndPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(MovementContext).GetMethod(nameof(MovementContext.UnignoreCollision));

    [PatchPostfix]
    public static void After(MovementContext __instance, ref IEnumerator __result)
    {
        if (__result != null && Singleton<OrbitManager>.Instance?.DoorSystem != null)
            __result = DoorCollisionCleanup.Wrap(__instance, __result);
    }
}
#endif
