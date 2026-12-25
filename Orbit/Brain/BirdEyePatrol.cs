#if SPT5
using System;
using EFT;

namespace Orbit.Brain;

// BirdEyePatrolLayer.ShallUseNow is a shared constant-true native body. Suspend only
// this brain's fallback while ORBIT owns movement. The native API keeps both the
// priority list and the active layer index in sync.
internal sealed class BirdEyePatrol(FollowerBirdEyeLayersStrategy brain)
{
    private AICoreLayer<BotLogicDecision> _paused;

    internal void SetOrbitActive(bool active)
    {
        if (active == (_paused != null)) return;
        try
        {
            int slot = FollowerBirdEyeLayersStrategy.PATROL_LOGIC;
            if (active)
            {
                if (!brain._layers.TryGetValue(slot, out var layer) || layer?.TryCast<BirdEyePatrolLayer>() == null
                    || !brain.IsLayerActive(layer)) return;
                brain.DeactivateLayer(slot);
                _paused = layer;
            }
            else
            {
                // Another mod may have removed, replaced or resumed the layer during patrol.
                if (brain._layers.TryGetValue(slot, out var current) && Helpers.Same.Ref(current, _paused)
                    && !brain.IsLayerActive(current))
                    brain.ActivateLayer(slot);
                _paused = null;
            }
        }
        catch (Exception ex)
        {
            // Never interrupt the other layer-change subscribers.
            Log.Debug($"BirdEye patrol handoff failed: {ex.Message}");
        }
    }
}
#endif
