using System;
using System.Threading;
using EFT;
using EFT.AssetsManager;
using EFT.Interactive;
using UnityEngine;

namespace Orbit.Looting;

public partial class OrbitLootHandler
{
    private Player _player;
    private readonly Orbit.Navigation.LootAccessGuard _access = new();
    internal float CorpseLootReachSqr;
    private bool _retired;

    internal bool HasLiveOwner => !_retired && LootActorGuard.IsCurrent(_bot, _player);

#if SPT5
    // SPT 5.0: GameObject.GetComponents<OrbitLootHandler>() (native generic over an injected type) crashed the game
    // with an access violation. ORBIT tracks its own components per GameObject instead.
    private static readonly System.Collections.Generic.Dictionary<IntPtr, System.Collections.Generic.List<OrbitLootHandler>> ByObject = new();

    /// <summary>The live, unretired handler on this GameObject, if any (replaces GetComponent&lt;OrbitLootHandler&gt;).</summary>
    internal static OrbitLootHandler On(GameObject go)
    {
        if (go == null || !ByObject.TryGetValue(go.Pointer, out var list)) return null;
        foreach (var h in list)
            if (h != null && !h._retired) return h;
        return null;
    }

#endif
    internal static OrbitLootHandler ForBot(BotOwner bot)
    {
        var player = bot.GetPlayer;
        var go = player.gameObject;
#if SPT5
        if (ByObject.TryGetValue(go.Pointer, out var list))
        {
            foreach (var existing in list.ToArray())
            {
                if (existing == null) { list.Remove(existing); continue; } // destroyed (Unity null)
                if (!existing._retired && Orbit.Helpers.Same.Ref(existing._bot, bot)
                    && Orbit.Helpers.Same.Ref(existing._player, player)) return existing;
#else
        foreach (var existing in go.GetComponents<OrbitLootHandler>())
        {
            if (!existing._retired && ReferenceEquals(existing._bot, bot)
                && ReferenceEquals(existing._player, player)) return existing;
#endif
                if (!existing._retired)
                    Log.Debug($"OrbitLootHandler.Lifecycle({existing.Nick}): discarded handler from previous spawn");
                existing.Retire();
#if SPT5
                list.Remove(existing);
#endif
                Destroy(existing);
            }
#if SPT5
        }
        // Non-generic AddComponent: the native generic instantiation over an injected type is what crashed GetComponents.
        var handler = go.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<OrbitLootHandler>()).TryCast<OrbitLootHandler>();
        if (handler == null) throw new InvalidOperationException("OrbitLootHandler could not be added");
        handler._gameObjectPointer = go.Pointer;
        if (!ByObject.TryGetValue(go.Pointer, out list)) ByObject[go.Pointer] = list = new();
        list.Add(handler);
#else
        var handler = go.AddComponent<OrbitLootHandler>();
#endif
        handler.Init(bot);
        // Player.Create registers its Player component here too. ReturnToPool must remove our
        // component with that spawn, even if ORBIT receives no bot-removal event.
        go.GetComponent<PlayerPoolObject>()?.RegisteredComponentsToClean.Add(handler);
        return handler;
#if SPT5
    }

    private IntPtr _gameObjectPointer;

    private void Untrack()
    {
        if (_gameObjectPointer == IntPtr.Zero || !ByObject.TryGetValue(_gameObjectPointer, out var list)) return;
        list.Remove(this);
        if (list.Count == 0) ByObject.Remove(_gameObjectPointer);
#endif
    }

    internal void Retire()
    {
        if (_retired) return;
        _retired = true;
        if (LootTaskRunning) Log.Debug($"OrbitLootHandler.Lifecycle({Nick}): retired active session");
        StopLooting();
        CurrentTarget = null;
        CurrentTargetKind = LootKind.None;
        ForceEnabled = false;
    }

    // Do not cancel in OnDisable: Ghost keeps inventory-only looting on an inactive body.
#if SPT5
    private void OnDestroy() { Retire(); Untrack(); }
#else
    private void OnDestroy() => Retire();
#endif

    private bool OwnsSession(CancellationToken ct) => _cts != null && ct == _cts.Token;

    private void CheckSession(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!OwnsSession(ct) || !HasLiveOwner) throw new OperationCanceledException(ct);
        if (_openSafeAccess != null && (CurrentTarget is not LootableContainer safe
            || safe.DoorState != EDoorState.Open || !_openSafeAccess()))
            throw new LootAccessBlockedException("cottage-safe-unavailable", 0f);
        if (CurrentTargetKind == LootKind.Corpse)
        {
            if (CurrentTarget == null) throw new LootAccessBlockedException("missing-target", 0f);
            var feet = _player.PlayerBones.BodyTransform.position;
            float distanceSqr = (Orbit.Navigation.LootVisibility.BodyPosition(CurrentTarget) - feet).sqrMagnitude;
            if (!Orbit.Navigation.CorpseApproach.WithinLootReach(distanceSqr, CorpseLootReachSqr))
            {
                LastSessionCorpseOutOfReach = true;
                throw new LootAccessBlockedException("corpse-out-of-reach", Mathf.Sqrt(distanceSqr));
            }
        }
        var origin = !DormantMode && _bot.LookSensor != null
            ? _bot.LookSensor.HeadPoint : _player.PlayerBones.BodyTransform.position + Vector3.up;
        if (!_access.Check(Time.frameCount, DormantMode, origin, CurrentTarget, out var hit))
            throw new LootAccessBlockedException(hit.collider?.name ?? "missing-target", hit.distance, wall: hit.collider != null);
    }

    private bool FinishSession(CancellationToken ct)
    {
        // An earlier cancelled task can complete after a new session has started on this bot.
        if (!OwnsSession(ct)) return false;
        if (HasLiveOwner && !DormantMode)
        {
            if (_swappedWeaponIds.Count > 0) SyncBotWeaponStateAtSessionEnd();
            UnfreezeBotAfterLootSession();
        }
        LootTaskRunning = false;
        _cts = null;
        return true;
    }
}
