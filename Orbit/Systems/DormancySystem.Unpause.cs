#if SPT5
using System;
using EFT;

namespace Orbit.Systems;

public partial class DormancySystem
{
    private static bool _unpauseFailureLogged;

    // SPT 5.0: PatrollingData.Unpause() throws a native NullReferenceException for some bots on 1.3.5 (66 times in one
    // Customs raid). It used to abort the whole wake recipe before PostActivate, leaving the bot inactive. A failed
    // unpause now only loses the patrol resume; the wake carries on.
    private static void UnpausePatrol(BotOwner bot)
    {
        try
        {
            var data = bot?.PatrollingData;
            if (data == null || data.Status != PatrolStatus.pause) return;
            // The native Unpause routes to PointControl.PatrolPoint when the restored status is `go`; with no point it
            // throws (the NRE above). Restore the status alone then, so the bot isn't left paused.
            if (data._prevStatus == PatrolStatus.go && data.PointControl?.PatrolPoint == null)
            {
                data.Status = data._prevStatus;
                return;
            }
            data.Unpause();
        }
        catch (Exception e)
        {
            if (_unpauseFailureLogged) return;
            _unpauseFailureLogged = true;
            Log.Warning($"PatrollingData.Unpause failed for {bot?.Profile?.Nickname} (role {bot?.Profile?.Info?.Settings?.Role}), wake continues; further failures not logged: {e.Message}");
        }
    }
}
#endif
