using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit.Core;
using Orbit.Helpers;
using Orbit.Navigation;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

/// <summary>
/// Hooks BSG's BotsController.Init — when the raid hands us a BotsController we carve the danger-zone navmesh
/// obstacles and bring up the singletons (OrbitManager + BotRoster) that the brain layer and patches depend
/// on.
/// </summary>
public class OrbitInitPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return typeof(BotsController).GetMethod(nameof(BotsController.Init));
    }

    [PatchPostfix]
    public static void Postfix(BotsController __instance)
    {
        Log.Debug("Initializing ORBIT runtime");
#if SPT5
        // SPT 5.0: scripted maps (Icebreaker, Terminal, the tutorial) keep the game's AI. No runtime is made, so the
        // tick, the brain layer and the bypass patches all see "ORBIT not initialised" and leave every bot native.
        var mapId = Singleton<GameWorld>.Instance?.LocationId;
        if (ScriptedMaps.IsScripted(mapId))
        {
            OrbitTickPatch.Controller = null;
            Log.Always($"ORBIT is off on {mapId}: scripted map, every bot keeps the game's AI");
            return;
        }
        OrbitTickPatch.Controller = __instance;
#endif
        BotHealingFixesCompat.Enable();

        // Re-fetch the server config before anything reads it this raid, so a Save in the server
        // web UI applies on the next raid without restarting the game.
        ServerConfig.Fetch();

        // Border zones (minefields) must be known before the waypoint gatherer runs below.
        DangerZones.Refresh();

        DangerZoneCarver.AddNavmeshCutter();

        var botRoster = new BotRoster();
        var orbit = new OrbitManager(__instance, botRoster);

#if SPT5
        OrbitSingleton<OrbitManager>.Create(orbit);
        Orbit.Helpers.NativeShare.Audit("raid-start");
        Orbit.Helpers.PatchHitLogger.Install("raid-start");
        OrbitSingleton<BotRoster>.Create(botRoster);
#else
        Singleton<OrbitManager>.Create(orbit);
        Singleton<BotRoster>.Create(botRoster);
#endif
    }
}

/// <summary>
/// Per-frame driver. AICoreController.Update is where BSG ticks the bot layer + action machinery, which
/// is the right moment to evaluate dispatch state. Runs as a POSTFIX — running a prefix or replacing the
/// method nulls the in-flight ActualPath inside BSG's own code, causing path jobs to be resubmitted
/// needlessly when the brain layer gets deactivated mid-tick.
/// </summary>
#if SPT5
// SPT 5.0: no longer a patch. AICoreController.Update is inlined into BotsController.Update on 1.3.5, and
// BotsController.UpdateByUnity has no direct native caller (PatchCheck), so a postfix there may never fire.
// OrbitRunner.Update (an injected MonoBehaviour, every frame) calls Tick with the controller BotsController.Init
// handed over (OrbitInitPatch).
public static class OrbitTickPatch
{
    internal static BotsController Controller;

    internal static void Tick()
    {
        var controller = Controller;
        if (controller == null) return;
        AICoreController core;
        try { core = controller.AICoreController; }
        catch { Controller = null; return; } // destroyed with its world
#else
public class OrbitTickPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return typeof(AICoreController).GetMethod(nameof(AICoreController.Update));
    }

    [PatchPostfix]
    public static void Postfix(AICoreController __instance)
    {
#endif
        // _enable is BSG's IsActive flag — skip the tick when their controller hasn't enabled itself.
#if SPT5
        if (core == null || !core._enable)
#else
        if (!__instance._enable)
#endif
            return;

        // The singleton can be absent here: released at raid end while a queued AICoreController tick
        // still fires, or a raid where ORBIT never initialised (FIKA host/client timing). Skip instead
        // of NRE-ing every frame.
#if SPT5
        var orbit = OrbitSingleton<OrbitManager>.Instance;
#else
        var orbit = Singleton<OrbitManager>.Instance;
#endif
        if (orbit == null)
            return;

        try
        {
            orbit.Update();
        }
        catch (System.Exception e)
        {
            // One bad reference must never freeze every bot for the rest of the raid: drop whatever body
            // vanished under us and keep ticking. Reported once per 10s with the top of the stack so the
            // player's log names the ORBIT frame instead of a wall of raw NullReferenceExceptions.
            _tickErrorsSinceReport++;
            var purged = orbit.PurgeDestroyedAgents();
            if (UnityEngine.Time.time - _lastTickErrorReportAt > 10f)
            {
                _lastTickErrorReportAt = UnityEngine.Time.time;
                var stack = e.StackTrace ?? "";
                var top = string.Join(" | ", stack.Split('\n').Take(4).Select(l => l.Trim()));
                Log.Warning($"ORBIT tick threw {_tickErrorsSinceReport} time(s) in the last 10s (purged {purged} dead agent(s)): {e.GetType().Name}: {e.Message} @ {top}");
                _tickErrorsSinceReport = 0;
            }
        }
    }

    private static float _lastTickErrorReportAt = -999f;
    private static int _tickErrorsSinceReport;
}

/// <summary>
/// Releases the OrbitManager + BotRoster singletons when GameWorld disposes (raid end / map unload). Without
/// this, a second raid in the same client session would see stale state from the previous one.
/// </summary>
public class OrbitDisposePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return typeof(GameWorld).GetMethod(nameof(GameWorld.Dispose));
    }

    [PatchPostfix]
    public static void Postfix()
    {
        // This runs from GameWorld.Dispose at raid end and MUST NOT throw. Under FIKA, an exception
        // escaping here aborts the host's lobby/raid teardown and leaves FIKA in an undefined state
        // (issue #6: "ORBIT is unable to complete its dispose operation... Object reference not set").
        // The singletons may already be gone — a raid where ORBIT never initialised, a double dispose,
        // or FIKA timing — so null-guard each release and swallow anything that still slips through.
        // A failed cleanup is harmless (the next raid re-creates the singletons); a thrown one is not.
#if SPT5
        Orbit.Helpers.PatchHitLogger.LogMissing("raid-end");
        Orbit.Helpers.GameTables.ClearAll(); // SPT 5.0: pointer-keyed tables hold their game keys; empty them per raid
        OrbitTickPatch.Controller = null;
        Orbit.Patches.DoorCollisionCleanup.Clear();
        AirdropReleasedPatch.Clear();
#endif
        try
        {
            Plugin.LogSource.LogInfo("Disposing ORBIT static + long-lived state");

#if SPT5
            var orbit = OrbitSingleton<OrbitManager>.Instance;
#else
            var orbit = Singleton<OrbitManager>.Instance;
#endif
            if (orbit != null)
            {
                orbit.Dispose();
#if SPT5
                OrbitSingleton<OrbitManager>.Release(orbit);
            }

            var roster = OrbitSingleton<BotRoster>.Instance;
            if (roster != null) OrbitSingleton<BotRoster>.Release(roster);
#else
                Singleton<OrbitManager>.Release(orbit);
            }

            var roster = Singleton<BotRoster>.Instance;
            if (roster != null) Singleton<BotRoster>.Release(roster);
#endif

            // Stale dormant profile ids would hide next-raid bots from the vision patch's point of view.
            Orbit.Systems.DormancySystem.ClearStatics();

            Plugin.LogSource.LogInfo("Dispose complete");
        }
        catch (System.Exception e)
        {
            Plugin.LogSource.LogWarning($"ORBIT dispose hit an error (swallowed to protect raid/FIKA teardown): {e}");
        }
        finally
        {
            // These scene caches can outlive the manager, including after partial initialization.
            Sain.SainPersonality.ClearRaid();
            Systems.MultiStepAccess.Reset();
            OperationSwitchReach.Reset();
            CorpseApproach.ClearRaid();
            DoorRoutingDiag.Clear();
            DoorNavMesh.Clear();
            RotationDiagnostics.Clear();
            try { DebugExport.WorldEnded(); }
            catch (System.Exception e) { Plugin.LogSource.LogWarning("Debug snapshot cleanup failed: " + e.Message); }
        }
    }
}
