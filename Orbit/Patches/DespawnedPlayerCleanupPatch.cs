#if SPT5
using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Orbit.Patches;

/// <summary>
/// SPT 5.0 [game, proven 2026-12-03]: a bot despawned mid-raid (BotLeaveData.RemoveFromMap, used by ORBIT's extraction)
/// has its Player destroyed, but the game keeps it in LocalGame._bots and BaseLocalGame._players. At raid end
/// BaseLocalGame.CleanUp walks those dictionaries and throws NullReferenceException (Component.get_gameObject) once per
/// despawned bot. Drop a Player destroyed while the raid is still running from both dictionaries. SAIN carries the same
/// patch; running both is harmless (the second finds nothing to remove).
/// </summary>
public class DespawnedPlayerCleanupPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.OnDestroy));
    }

    [PatchPrefix]
    public static void Patch(Player __instance)
    {
        try
        {
            LocalGame game = Singleton<AbstractGame>.Instance?.TryCast<LocalGame>();
            if (game == null || game.Status is GameStatus.Stopping or GameStatus.Stopped)
            {
                return;
            }
            Remove(game._bots, __instance);
            Remove(game._players, __instance);
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"DespawnedPlayerCleanupPatch: {ex.Message}");
        }
    }

    private static void Remove(Il2CppSystem.Collections.Generic.Dictionary<string, Player> players, Player player)
    {
        if (players == null)
        {
            return;
        }
        string key = null;
        foreach (var kv in players)
        {
            if (kv.Value != null && kv.Value.Pointer == player.Pointer)
            {
                key = kv.Key;
                break;
            }
        }
        if (key != null)
        {
            players.Remove(key);
        }
    }
}
#endif
