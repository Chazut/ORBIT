using System;
using EFT;
using UnityEngine;

namespace Orbit.Looting;

// Pickup on MovePlayerState is a no-op. Wait for the native Idle transition,
// then for its animation callback before allowing an inventory transaction.
internal sealed class NativeLootPickup : IDisposable
{
    private readonly Player _player;
    private object _requestedFrom;
    private Action _callback;
    private int _generation;
    private bool _disposed;
    internal bool Started { get; private set; }
    internal bool Ready { get; private set; }

    internal NativeLootPickup(Player player) { _player = player; }

    internal void Tick()
    {
        if (_disposed || Ready) return;
        var movement = _player.MovementContext;
#if SPT5
        if (Started && !Orbit.Helpers.Same.Ref(movement.OverridenState, movement.PickUpState))
#else
        if (Started && !ReferenceEquals(movement.OverridenState, movement.PickUpState))
#endif
        {
            Started = false;
            _requestedFrom = null;
            _generation++;
        }
        if (Started) return;
        _player.Move(Vector2.zero);
        var current = _player.CurrentManagedState;
#if SPT5
        if (movement.OverridenState != null || Orbit.Helpers.Same.Ref(current, _requestedFrom)) return;
#else
        if (movement.OverridenState != null || ReferenceEquals(current, _requestedFrom)) return;
#endif
        _requestedFrom = current;
        int generation = ++_generation;
        _callback = () => { if (!_disposed && generation == _generation) Ready = true; };
        current.Pickup(true, _callback);
#if SPT5
        Started = Orbit.Helpers.Same.Ref(movement.OverridenState, movement.PickUpState);
#else
        Started = ReferenceEquals(movement.OverridenState, movement.PickUpState);
#endif
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _generation++;
        var movement = _player.MovementContext;
#if SPT5
        bool ownsCallback = _callback != null && Orbit.Helpers.Same.Ref(movement.PickupAction, _callback);
        if (Started && Orbit.Helpers.Same.Ref(movement.OverridenState, movement.PickUpState)
#else
        bool ownsCallback = _callback != null && ReferenceEquals(movement.PickupAction, _callback);
        if (Started && ReferenceEquals(movement.OverridenState, movement.PickUpState)
#endif
            && (ownsCallback || Ready && movement.PickupAction == null))
        {
            _player.CurrentManagedState.Pickup(false, null);
            _player.UpdateInteractionCast();
        }
        if (ownsCallback) movement.PickupAction = null;
    }
}
