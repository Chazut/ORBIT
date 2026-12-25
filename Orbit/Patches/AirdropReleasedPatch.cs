using System;
using System.Reflection;
using EFT;
using EFT.Airdrop;
using EFT.Interactive;
using UnityEngine;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

/// <summary>Announces the host's actual release, with a ground estimate instead of the airborne crate height.</summary>
public class AirdropReleasedPatch : ModulePatch
{
    internal static event Action<LootableContainer, Vector3> OnAirdropReleased;

#if SPT5
    // SPT 5.0: AirdropReached is inlined into ProcessFlyToAirdrop on 1.3.5 (PatchCheck), so a patch on it never
    // fires. ProcessFlyToAirdrop runs every frame of the approach and sets _flyToExit when the plane reaches the
    // drop point (where 4.1 called AirdropReached): report once per plane on that change.
    private static readonly System.Collections.Generic.HashSet<IntPtr> Released = new();

    protected override MethodBase GetTargetMethod() => typeof(ServerPlane).GetMethod(nameof(ServerPlane.ProcessFlyToAirdrop));

    internal static void Clear() => Released.Clear();
#else
    protected override MethodBase GetTargetMethod() => typeof(ServerPlane).GetMethod(nameof(ServerPlane.AirdropReached));
#endif

    [PatchPostfix]
    private static void Postfix(ServerPlane __instance)
    {
#if SPT5
        if (__instance == null || !__instance._flyToExit || !Released.Add(__instance.Pointer)) return;
        if (OnAirdropReleased == null || __instance._airdrop == null) return;
#else
        if (OnAirdropReleased == null || __instance?._airdrop == null) return;
#endif
        try
        {
            var container = __instance._airdrop.GetComponentInChildren<LootableContainer>();
            if (container == null) return;
            // One ground ray per drop. Landing later replaces this estimate with the actual position.
            var origin = __instance._airdrop.transform.position + Vector3.down * 5f;
            if (!Physics.Raycast(origin, Vector3.down, out var hit, 2000f,
                    LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore))
            {
                Log.Warning("AMBUSH: airdrop release has no ground estimate; waiting for landing");
                return;
            }
            OnAirdropReleased?.Invoke(container, hit.point);
        }
        catch (Exception ex) { Log.Warning($"AMBUSH: airdrop release notification failed: {ex.Message}"); }
    }
}
