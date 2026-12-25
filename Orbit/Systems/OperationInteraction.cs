using System;
using System.Collections;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using Orbit.Api;
using UnityEngine;

namespace Orbit.Systems;

// A door animation can outlive the synchronous call. Retain its actor until it finishes,
// and recover only the transition still owned by this operation.
internal sealed class OperationInteraction
{
    internal enum Result { Ready, Waiting, Failed }

    // Doors an operation holds between Begin and Release. Its SetUser(actor) is the only mark that the door is held
    // while it is Locked or Shut (the unlock coroutine runs on a Locked door), and the game never clears InteractingPlayer,
    // so the door's own fields cannot tell a live operation from a stale user. Main thread only.
    private static readonly Dictionary<int, float> OwnedDoorIds = new();
    private const float OwnedDoorMaxSeconds = 14f; // Poll times an owned interaction out at 12 s; a leaked entry must not protect a door longer than this

    /// <summary>True while a multistep operation holds <paramref name="target"/> (between <see cref="Begin"/> and release, at most <see cref="OwnedDoorMaxSeconds"/>: an older entry is dropped).</summary>
    internal static bool IsOwned(WorldInteractiveObject target)
    {
        if (target == null || !OwnedDoorIds.TryGetValue(target.GetInstanceID(), out var began)) return false;
        if (Time.time - began <= OwnedDoorMaxSeconds) return true;
        OwnedDoorIds.Remove(target.GetInstanceID());
        return false;
    }

    /// <summary>Forgets every owned door (raid end).</summary>
    internal static void Clear() => OwnedDoorIds.Clear();

    private WorldInteractiveObject _target;
    private Player _actor;
    private EDoorState _before;
    private float _angle, _started, _retryAt, _busySince = -1;
    private ulong _revision;
    private Coroutine _unlock;
    private bool _unlockRunning, _cleanupFailed;
    internal int Attempts { get; private set; }
    internal string Detail { get; private set; }
    internal bool RecoveryFailed => _cleanupFailed;

#if SPT5
    private bool Owns => _target != null && Orbit.Helpers.Same.Ref(_target.InteractingPlayer, _actor)
#else
    private bool Owns => _target != null && ReferenceEquals(_target.InteractingPlayer, _actor)
#endif
        && (_target is not Door door || OrbitDoorEvents.Revision(door) == _revision);

    // Poll independently of reach: a displaced operator must still release its native context.
    internal void Poll()
    {
        if (_target == null) return;
        var now = Time.time;
        if (!Owns)
        {
            // Stop only our unlock coroutine. Leave the new actor's state and context intact.
            Log.Info($"MULTISTEP INTERACTION: target={_target.Id} result=superseded attempts={Attempts}");
            Release(true);
            Detail = "interaction ownership changed";
            return;
        }
        var settled = !_unlockRunning && _target.DoorState != EDoorState.Interacting;
        if (_target is Door door && door.DoorState == EDoorState.Open)
        {
            settled &= OpenPoseSettled(door);
            if (settled)
                Log.Info($"MULTISTEP INTERACTION: target={door.Id} result=opened attempts={Attempts} state=Open angle={door.CurrentAngle:F1} configured={door.GetAngle(EDoorState.Open):F1}");
        }
        if (settled)
        {
            Release(false);
            _retryAt = Mathf.Max(_retryAt, _started + 5f);
        }
        else if (now - _started >= 12f)
        {
            Detail = "owned interaction timed out";
            var expected = _target is Door opening ? OrbitDoorPose.TargetAngle(opening) : float.NaN;
            Log.Warning($"MULTISTEP INTERACTION: target={_target.Id} result=timeout attempts={Attempts} state={_target.DoorState} angle={_target.CurrentAngle:F1} expected={expected:F1}");
            Release(true);
            _retryAt = now + 2f;
        }
    }

    internal Result Check(WorldInteractiveObject target)
    {
        Poll();
        if (_cleanupFailed) return Result.Failed;
        if (_target != null) return Result.Waiting;
        var now = Time.time;
        if (Attempts >= 3)
        { Detail ??= "interaction attempts exhausted"; return Result.Failed; }
        if (now < _retryAt) return Result.Waiting;
        if (target.DoorState == EDoorState.Interacting || IsOwned(target) || !target.Operatable)
        {
            if (_busySince < 0) _busySince = now;
            if (now - _busySince < 15f) return Result.Waiting;
            Detail = "external or unavailable interaction timed out";
            return Result.Failed;
        }
        _busySince = -1;
        return Result.Ready;
    }

    internal void Begin(WorldInteractiveObject target, Player actor)
    {
        _target = target; _actor = actor;
        _before = target.DoorState;
        _angle = target.CurrentAngle;
        _started = Time.time;
        _revision = target is Door door ? OrbitDoorEvents.Revision(door) : 0;
        Attempts++;
        Detail = null;
        // Native trigger callbacks may dereference InteractingPlayer.ProfileId, including
        // during the unlock coroutine. Ghost movement does not supply this context itself.
        target.SetUser(actor);
        OwnedDoorIds[target.GetInstanceID()] = Time.time;
    }

    internal void Unlock(Door door)
    {
        _unlockRunning = true;
        _unlock = door.StartCoroutine(RunUnlock(door.UnlockCoroutine()));
    }

    private IEnumerator RunUnlock(IEnumerator routine)
    {
        while (true)
        {
            bool next;
            try { next = routine.MoveNext(); }
            catch (Exception error)
            {
                _unlockRunning = false;
                Log.Warning($"MULTISTEP INTERACTION: target={_target?.Id} result=unlock-exception attempts={Attempts} error={error}");
                Fault();
                yield break;
            }
            if (!next) break;
            yield return routine.Current;
        }
        _unlockRunning = false;
    }

    internal void Fault()
    {
        Detail = "native interaction exception";
        Release(true);
        _retryAt = Time.time + 2f;
    }

    internal void Reset()
    {
        Release(true);
        Attempts = 0; _busySince = -1; _retryAt = 0; Detail = null; _cleanupFailed = false;
    }

    internal static bool OpenPoseSettled(Door door) => OrbitDoorPose.OpenPoseError(door) < 5f;

    private void Release(bool cancel)
    {
        var target = _target;
        try
        {
            if (target != null && _unlock != null) target.StopCoroutine(_unlock);
            if (Owns)
            {
                // Switch animations can own delayed chains. Let those native effects finish;
                // only a door transition can be restored here.
                if (cancel && target is Door ownedDoor && (target.DoorState == EDoorState.Interacting || _unlockRunning
                    || target.DoorState == EDoorState.Open && !OpenPoseSettled(ownedDoor)))
                {
                    // Stop our animation before restoring its pre-interaction state. Never
                    // force Open, reset another actor's transition or consume a credential.
                    var state = OrbitDoorPose.Interaction(ownedDoor)
                        ?? throw new InvalidOperationException("Native interaction recovery fields unavailable");
                    state.Break = true;
                    state.ResultState = _before;
                    target.CurrentAngle = _angle;
                    target.DoorState = _before;
                    Log.Info($"MULTISTEP INTERACTION: target={target.Id} result=restored attempts={Attempts} state={target.DoorState} reason={Detail ?? "cancelled"}");
                }
            }
        }
        catch (Exception error)
        {
            _cleanupFailed = true;
            Detail = "interaction recovery failed";
            Log.Warning($"MULTISTEP INTERACTION: target={target?.Id} result=recovery-failed error={error}");
        }
        finally
        {
#if SPT5
            if (!Orbit.Helpers.Same.Ref(target, null)) OwnedDoorIds.Remove(target.GetInstanceID());
#else
            if (!ReferenceEquals(target, null)) OwnedDoorIds.Remove(target.GetInstanceID());
#endif
            try { if (Owns) target.SetUser(null); }
            catch (Exception error)
            {
                _cleanupFailed = true;
                Detail = "interaction actor release failed";
                Log.Warning($"MULTISTEP INTERACTION: target={target?.Id} result=release-failed error={error}");
            }
            _target = null; _actor = null; _unlock = null; _unlockRunning = false;
        }
    }
}
