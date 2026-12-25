using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Orbit.Core;
using Orbit.Helpers;
using Orbit.Looting.WeaponSwap;
using UnityEngine;

namespace Orbit.Looting;

public partial class OrbitLootHandler : MonoBehaviour, ILootHandler
{
#if SPT5
    // SPT 5.0: injected into IL2CPP (registered in Plugin.Load).
    public OrbitLootHandler(System.IntPtr pointer) : base(pointer) { }
#endif
    // Fallback per-slot threshold for bots without an archetype-resolved value (PlayerScavs, or PMCs while
    // SAIN attach is pending).
    internal const float DefaultMinPickupPrice = 5000f;
    private MedicalLootReserve _medicalReserve;
    private const int ContainerOpenAnimMs = 2500;
    private const int InitialSearchMs = 1500;
    private const int PerItemRevealMs = 400;
    private const int MaxRevealCapMs = 8000;
    private const int InstantGrabDelayMs = 800;

    private static readonly EquipmentSlot[] CorpseLootableSlotsPmc =
    {
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
        EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear,
        EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack,
        EquipmentSlot.Pockets, EquipmentSlot.Dogtag,
    };

    // Non-PMC corpses keep Scabbard (melee) lootable. PMC melee is body-bound in live and excluded above.
    private static readonly EquipmentSlot[] CorpseLootableSlotsNonPmc =
    {
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
        EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear,
        EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack,
        EquipmentSlot.Pockets, EquipmentSlot.Scabbard, EquipmentSlot.Dogtag,
    };

    // Slots that require a search animation (contents hidden until inspected). Other slots are visible on the
    // body and grabbed without a reveal cycle.
    private static readonly HashSet<EquipmentSlot> SearchableCorpseSlots = new()
    {
        EquipmentSlot.TacticalVest, EquipmentSlot.ArmorVest,
        EquipmentSlot.Backpack, EquipmentSlot.Pockets,
    };

    private BotOwner _bot;
    private CancellationTokenSource _cts;

    /// <summary>
    /// Timestamp of the last observed activity in the current loot session — bumped on session start,
    /// on every successful pickup, on every drain-entry evaluation (TAKE / SKIP / SWAP), and on every
    /// async-tx completion. If the loot session is alive (<see cref="LootTaskRunning"/> true) and no
    /// activity has been observed for more than <see cref="LootSessionInactivityTimeoutSeconds"/>, the
    /// Unity Update loop cancels the session — covers the loose-loot hang pattern (observed when
    /// PickupLooseAsync hangs silently after a Task.Delay, leaving the bot pinned crouched for
    /// minutes). Container / corpse sessions can run for minutes legitimately as long as the drain
    /// loop keeps making forward progress; this watchdog ONLY fires when there's no progress at all.
    /// </summary>
    private float _lastLootActivityTime;

    private const float LootSessionInactivityTimeoutSeconds = 30f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void BumpLootActivity() => _lastLootActivityTime = Time.realtimeSinceStartup;

    internal void ReportInventoryProgress(CancellationToken sessionToken)
    {
        // Equipment swaps can transfer many items before returning to the main loot loop.
        // Only successful work for the current, still-running session resets its watchdog.
        if (!LootTaskRunning || !HasLiveOwner || !OwnsSession(sessionToken) || sessionToken.IsCancellationRequested)
            return;
        BumpLootActivity();
    }

    // Current loot source root (corpse equipment / container fixture / loose item). Set per LootXxxAsync
    // entry; used by the swap evaluator to size the candidate's reachable ammo pool.
    private Item _currentSourceRoot;
    // Ids of weapons consumed by a successful swap this session. Subsequent drain entries that descend from
    // them are skipped so the swapped weapon's mods aren't stripped off in the bot's inventory by a stray
    // QFAP transfer.
    private readonly HashSet<string> _swappedWeaponIds = new();

    // Ids of items this bot looted (any session of this spawn). The magazine reserve may only drop these to make room.
    private readonly HashSet<string> _lootedItemIds = new();

    // Gates the full swap path inside TransferItemAsync. Only the corpse phase 4 entry sets this true, so
    // weapons encountered during multi-item drains (container, corpse phase 1) cannot trigger a swap
    // mid-drain.
    private bool _allowWeaponSwapPath;

    // Phase 4 (mag compat) — the set of weapons the bot will have AFTER all swaps this session resolve.
    // Computed once at corpse / container session start (post weapon-hoist, pre phase 1 drain) and read by
    // ValidatePickup to bypass the value gate for mags / ammo that fit any of those weapons. Excludes
    // weapons that will be displaced into the source (so we don't keep grabbing mags for a gun we're about
    // to discard) and includes phase 2 candidate winners (so we DO grab mags for the gun we're about to
    // equip).
    private readonly List<Weapon> _postSwapWeapons = new();


    public LootStats Stats { get; } = new();
    public bool LootTaskRunning { get; private set; }

    /// <summary>True when the last session ended through a cancel (combat interrupt, watchdog hang
    /// cancel, external stop) rather than running to completion. BotLootState turns this into a FAILED
    /// loot so the squad blacklists the POI — without it a hang-cancelled loose item was re-picked
    /// forever (observed: 'doom' looping 6 times on the same sewing kit).</summary>
    public bool LastSessionCancelled { get; private set; }
    internal bool LastSessionWallBlocked { get; private set; }
    internal bool LastSessionCorpseOutOfReach { get; private set; }
    internal bool LastSessionNoPlacement { get; private set; }

    private bool RecordPlacementFailure(CancellationToken ct)
    {
        if (OwnsSession(ct) && LootTaskRunning) LastSessionNoPlacement = true;
        return false;
    }
    public bool LastSessionFailed { get; private set; }
    public bool LastSessionRetryable { get; private set; }

    internal void ReportInventoryFailure(CancellationToken ct, bool retryable)
    {
        if (!OwnsSession(ct) || !LootTaskRunning) return;
        LastSessionFailed = true;
        LastSessionRetryable |= retryable;
    }

    public InteractableObject CurrentTarget { get; set; }
    public LootKind CurrentTargetKind { get; set; } = LootKind.None;
    public Vector3 ApproachPosition { get; set; }
    public Vector3 TargetWorldPosition { get; set; }
    public bool ForceEnabled { get; set; }
    private System.Func<bool> _openSafeAccess;

    /// <summary>See <see cref="ILootHandler.DormantMode"/>. Set per session by BotLootState.</summary>
    public bool DormantMode { get; set; }

    private string _nickname = "(no-bot)";
    private string Nick => _nickname;

    public void Init(BotOwner bot)
    {
#if SPT5
        if (!Orbit.Helpers.Same.Ref(_bot, null))
        {
            if (!_retired && Orbit.Helpers.Same.Ref(_bot, bot) && Orbit.Helpers.Same.Ref(_player, bot.GetPlayer)) return;
#else
        if (!ReferenceEquals(_bot, null))
        {
            if (!_retired && ReferenceEquals(_bot, bot) && ReferenceEquals(_player, bot.GetPlayer)) return;
#endif
            throw new System.InvalidOperationException("A loot handler belongs to one bot spawn. Use ForBot for a recycled body.");
        }
        _bot = bot;
        _player = bot.GetPlayer;
        _nickname = _player.Profile?.Nickname ?? "(no-bot)";
        Stats.SpawnValue = ItemPriceLookup.SumInventoryWorth(bot);
        Stats.InventoryValue = Stats.SpawnValue;
        Stats.TotalGained = 0f;
        Log.Debug($"OrbitLootHandler.Init({Nick}): spawnValue={Stats.SpawnValue:N0}₽, minPickupFallback={DefaultMinPickupPrice:N0}₽");
    }

    /// <summary>
    /// Unity Update — runs the loot-session inactivity watchdog. If the session has been alive for more
    /// than <see cref="LootSessionInactivityTimeoutSeconds"/> without any activity (no pickup, no drain
    /// entry processed, no tx completion), assume the session is hung and cancel it. The activity-based
    /// gate is what lets corpse / container sessions legitimately run for minutes — they keep processing
    /// drain entries, each one bumps the timer.
    /// </summary>
    private void Update()
    {
        if (!HasLiveOwner) { Retire(); return; }
        if (!LootTaskRunning) return;
        var elapsedSinceActivity = Time.realtimeSinceStartup - _lastLootActivityTime;
        if (elapsedSinceActivity < LootSessionInactivityTimeoutSeconds) return;

        Log.Warning($"OrbitLootHandler.Watchdog({Nick}): loot session HUNG — no activity for {elapsedSinceActivity:F1}s on {CurrentTarget?.name} (kind={CurrentTargetKind}) → cancelling. Bot will unfreeze + re-dispatch.");
        // Push the activity timer forward so we don't re-fire the warning every frame while
        // RunAsync's finally block tears down the session (UnfreezeBot + log emit can take a couple
        // frames). The cancellation drives the actual cleanup; this just suppresses the spam.
        _lastLootActivityTime = Time.realtimeSinceStartup;
        LastSessionCancelled = true;
        _cts?.Cancel();
    }

    public void StartLooting() => StartLooting(null);

    internal void StartLooting(System.Func<bool> atCottageSafe)
    {
        if (!HasLiveOwner) { Retire(); return; }
        if (LootTaskRunning)
        {
            Log.Debug($"OrbitLootHandler.StartLooting({Nick}): IGNORED — already running");
            return;
        }
        if (_bot == null || CurrentTarget == null || CurrentTargetKind == LootKind.None)
        {
            Log.Warning($"OrbitLootHandler.StartLooting({Nick}): IGNORED — bot={_bot != null}, target={CurrentTarget?.name}, kind={CurrentTargetKind}");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _openSafeAccess = null;
        LootTaskRunning = true;
        _access.Reset();
        LastSessionCancelled = false;
        LastSessionFailed = false;
        LastSessionWallBlocked = false;
        LastSessionCorpseOutOfReach = false;
        LastSessionNoPlacement = false;
        LastSessionRetryable = false;
        Stats.LastItemsTaken = false;
        Stats.LastMaxPerSlotSeen = 0f;
        Stats.LastHadBypassItem = false;
        Stats.UncollectedMedicines = 0;
        _currentSourceRoot = null;
        _inspected.Clear();
        _eligibleFollowers.Clear();
        ReviewedCorpse = false;
        _swappedWeaponIds.Clear();
        _allowWeaponSwapPath = false;
        BumpLootActivity();

        Log.Debug($"OrbitLootHandler.StartLooting({Nick}): kind={CurrentTargetKind}, target={CurrentTarget.name}, minPrice={GetMinPickupPrice():N0}₽");

        var loot = CurrentTarget;
        var kind = CurrentTargetKind;
        var ct = _cts.Token;

        _ = RunAsync(loot, kind, ct, atCottageSafe);
    }

    private async Task RunAsync(InteractableObject loot, LootKind kind, CancellationToken ct, System.Func<bool> atCottageSafe)
    {
        var session = _cts;
        var targetName = loot != null ? loot.name : "(missing)";
        var sw = Time.realtimeSinceStartup;
        var takenBefore = Stats.LastItemsTaken;
        // Pin the bot stationary for the loot session. BSG's BotMover.SetPlayerToNavMesh ticks in LateUpdate
        // and can throw on a bot whose movement state is in flux while weapon slots are being mutated; pose=0
        // + Mover.Pause keeps it quiescent.
        try
        {
            CheckSession(ct);
#if SPT5
            await WaitInventoryAvailableAsync(ct);
#else
            EnsureInventoryAvailable(ct);
#endif
            if (!DormantMode)
            {
                FreezeBotForLootSession();
                if (kind != LootKind.Corpse) LookAtLootTarget(loot);
            }
            // A better weapon parked in primary2 while the bot slept is promoted here, at the start of any
            // awake session: the bot is pinned and calm. Hooking it on phase 4 missed every session that ends
            // early with nothing to take, which is most of them (Shoreline raid: a parked Benelli went through
            // an awake container session without ever being promoted).
            if (!DormantMode)
            {
                using var body = _bodyGate.Enter(true);
                await WeaponSwapper.PromotePendingAsync(_bot, ct);
                CheckSession(ct);
            }
            switch (kind)
            {
                case LootKind.Container:
                    if (loot is LootableContainer container)
                        await LootContainerAsync(container, ct, atCottageSafe);
                    else
                        Log.Warning($"OrbitLootHandler.RunAsync({Nick}): kind=Container but target is {loot?.GetType().Name}");
                    break;
                case LootKind.Corpse:
                    if (loot is Corpse corpse)
                    {
                        await LootCorpseAsync(corpse, ct);
                        CheckSession(ct);
                        try { await ReviewCorpseRemainder(ct); }
                        catch (System.OperationCanceledException) { throw; }
                        catch (System.Exception e)
                        {
                            // A failed preview must not invalidate committed loot transfers.
                            Log.Warning($"Corpse remainder review skipped for {Nick}: {e.Message}");
                        }
                    }
                    else
                        Log.Warning($"OrbitLootHandler.RunAsync({Nick}): kind=Corpse but target is {loot?.GetType().Name}");
                    break;
                case LootKind.Item:
                    if (loot is LootItem lootItem)
                        await LootLooseItemAsync(lootItem, ct);
                    else
                        Log.Warning($"OrbitLootHandler.RunAsync({Nick}): kind=Item but target is {loot?.GetType().Name}");
                    break;
            }
            CheckSession(ct);
        }
        catch (LootAccessBlockedException e)
        {
            if (OwnsSession(ct)) LastSessionWallBlocked = e.Wall;
            ReportInventoryFailure(ct, false);
            Log.Info($"LOOT ACCESS BLOCKED: {Nick} target={targetName} collider={e.Collider} hitDistance={e.Distance:F2} itemsTaken={Stats.LastItemsTaken}");
        }
        catch (LootInventoryBusyException busy)
        {
            ReportInventoryFailure(ct, true);
            Log.Info($"LOOT RETRY: {Nick} target={targetName} reason={busy.Message} itemsTaken={Stats.LastItemsTaken}");
        }
        catch (System.OperationCanceledException)
        {
            if (OwnsSession(ct)) LastSessionCancelled = true;
            Log.Debug($"OrbitLootHandler.RunAsync({Nick}): CANCELLED ({kind}, target={targetName})");
        }
        catch (System.Exception e)
        {
            ReportInventoryFailure(ct, false);
            Log.Warning($"OrbitLootHandler.RunAsync({Nick}, {kind}) THREW: {e}");
        }
        finally
        {
            // Session-end weapon-draw animation. Mid-drain we only refresh internal data; the animation-side
            // switch (SetSlotItem) is deferred here so it doesn't collide with the loot animation and stall
            // the main thread.
            if (FinishSession(ct))
            {
                _inspected.Clear();
                var elapsed = Time.realtimeSinceStartup - sw;
                Log.Debug($"OrbitLootHandler.RunAsync({Nick}): done in {elapsed:F1}s, kind={kind}, target={targetName}, ItemsTaken={Stats.LastItemsTaken} (was {takenBefore})");
            }
            session.Dispose();
        }
    }

    /// <summary>
    /// Orient the bot's head and steering toward the loot target so the crouched inspect / pickup animations
    /// read naturally instead of having the bot stare off in whatever direction the approach left it facing.
    /// </summary>
    private void LookAtLootTarget(InteractableObject loot)
    {
        if (!HasLiveOwner || loot == null) return;
        try
        {
#if SPT5
            LootLook.Face(_bot, loot.transform.position);
#else
            _bot.Steering?.LookToPoint(loot.transform.position);
#endif
        }
        catch (System.Exception e)
        {
            Log.Warning($"OrbitLootHandler.LookAtLootTarget({Nick}): THREW {e.Message}");
        }
    }

    private void FreezeBotForLootSession()
    {
        try
        {
            if (!HasLiveOwner) return;
            // PatrollingData ticks nav recalcs in LateUpdate; pausing it prevents them from racing with
            // weapon-slot mutations during the loot session.
            try { _bot.PatrollingData?.Pause(); } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.FreezeBotForLootSession({Nick}): PatrollingData.Pause THREW {e.Message}"); }
            try { _bot.Mover?.Stop(); } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.FreezeBotForLootSession({Nick}): Mover.Stop THREW {e.Message}"); }
            try { if (_bot.Mover != null) _bot.Mover.Pause = true; } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.FreezeBotForLootSession({Nick}): Mover.Pause THREW {e.Message}"); }
            try { _bot.SetPose(0f); } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.FreezeBotForLootSession({Nick}): SetPose THREW {e.Message}"); }
            Log.Debug($"OrbitLootHandler.FreezeBotForLootSession({Nick}): movement and patrol paused for loot session");
        }
        catch (System.Exception e)
        {
            Log.Warning($"OrbitLootHandler.FreezeBotForLootSession({Nick}) THREW: {e}");
        }
    }

    private void UnfreezeBotAfterLootSession()
    {
        try
        {
            if (!HasLiveOwner || DormantMode) return;
#if SPT5
            // SPT 5.0 [seen 2026-12-06, Interchange + Factory]: when the raid ends, the game cancels running loot
            // sessions while it tears the bots down, and the native BotOwner.SetPose then threw a
            // NullReferenceException (caught, logged as a warning). There is nothing to resume once the raid stops.
            var game = Singleton<AbstractGame>.Instance;
            if (game == null || game.Status is GameStatus.Stopping or GameStatus.Stopped) return;
            var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(_bot);
#else
            var agent = Singleton<BotRoster>.Instance?.GetAgent(_bot);
#endif
            // Cancellation can finish after combat or Ghost has taken ownership of the body.
            // The layer handoff already released our mover pause; leave the new owner's state alone.
            if (agent == null || !agent.IsActive || agent.IsDormant) return;
            if (_bot.Memory != null && (_bot.Memory.HaveEnemy || _bot.Memory.IsUnderFire)) return;
            try { Orbit.Patches.LootPatrolResumePatch.Resume(_bot); } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.UnfreezeBotAfterLootSession({Nick}): PatrollingData.Unpause THREW {e.Message}"); }
            try { if (_bot.Mover != null) _bot.Mover.Pause = false; } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.UnfreezeBotAfterLootSession({Nick}): Mover.Pause THREW {e.Message}"); }
            // The corpse action restores the pose it owned when this search started.
            try { if (CurrentTargetKind != LootKind.Corpse) _bot.SetPose(1f); } catch (System.Exception e) { Log.Warning($"OrbitLootHandler.UnfreezeBotAfterLootSession({Nick}): SetPose THREW {e.Message}"); }
            Log.Debug($"OrbitLootHandler.UnfreezeBotAfterLootSession({Nick}): movement and patrol resumed");
        }
        catch (System.Exception e)
        {
            Log.Warning($"OrbitLootHandler.UnfreezeBotAfterLootSession({Nick}) THREW: {e}");
        }
    }

    public void StopLooting()
    {
        if (LootTaskRunning) { Log.Debug($"OrbitLootHandler.StopLooting({Nick})"); LastSessionCancelled = true; }
        _cts?.Cancel();
        LootTaskRunning = false;
    }

    public void Cancel()
    {
        if (LootTaskRunning) { Log.Debug($"OrbitLootHandler.Cancel({Nick})"); LastSessionCancelled = true; }
        _cts?.Cancel();
        LootTaskRunning = false;
    }

    private float GetMinPickupPrice()
    {
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(_bot);
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(_bot);
#endif
        if (agent == null) return DefaultMinPickupPrice;
        if (agent.Squad?.Rush?.OwnsMarkedLoot(agent, agent.Objective.Location) == true) return 0f;
        var threshold = Orbit.Tasks.Actions.LootContainerAction.GetOrResolveAgentMiniLootThreshold(agent);
        return threshold > 0f ? threshold : DefaultMinPickupPrice;
    }

    private async Task<bool> OpenCottageSafeAsync(LootableContainer safe, System.Func<bool> atSafe, CancellationToken ct)
    {
        using var body = _bodyGate.Enter(!DormantMode);
        return await CottageSafeAccess.OpenAsync(safe, () =>
        {
            safe.Unlock();
            Orbit.Api.OrbitInteractionEvents.Raise(safe, EInteractionType.Unlock);
        }, () =>
        {
            if (DormantMode && !FikaDetection.FikaLoaded) safe.Open();
            else _bot.GetPlayer.ExecuteInteraction(safe, new InteractionResult(EInteractionType.Open));
        }, () =>
        {
            CheckSession(ct);
            if (!atSafe()) throw new LootAccessBlockedException("left-cottage-safe", 0f);
        }, ct);
    }

#if SPT5
    private async Task<bool> OpenPadlockedAsync(LootableContainer crate, CancellationToken ct)
    {
        using var body = _bodyGate.Enter(!DormantMode);
        return await CottageSafeAccess.OpenAsync(crate, () =>
        {
            crate.Unlock();
            Orbit.Api.OrbitInteractionEvents.Raise(crate, EInteractionType.Unlock);
        }, () =>
        {
            if (DormantMode && !FikaDetection.FikaLoaded) crate.Open();
            else _bot.GetPlayer.ExecuteInteraction(crate, new InteractionResult(EInteractionType.Open));
        }, () => CheckSession(ct), ct);
    }

#endif
    private async Task LootContainerAsync(LootableContainer container, CancellationToken ct, System.Func<bool> atCottageSafe)
    {
        CheckSession(ct);
        var initialState = container.DoorState;
        Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): door={initialState}, ItemOwner={(container.ItemOwner != null ? "yes" : "null")}");

#if SPT5
        // SPT 5.0: a container the loot spawner never filled has no ItemOwner. Leave before opening it: the open
        // animation's coroutine fails on its (often disabled) GameObject, and there is nothing to take.
        if (atCottageSafe == null && container.ItemOwner?.RootItem == null)
        {
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): no ItemOwner (not spawned this raid), skipped");
            ReportInventoryFailure(ct, false);
            return;
        }

#endif
        if (atCottageSafe != null)
        {
            bool opened = await OpenCottageSafeAsync(container, atCottageSafe, ct);
            Log.Info($"UNLOCK LOOT: {Nick} safe={container.Id} initial={initialState} state={container.DoorState} opened={opened}");
#if SPT5
            if (!opened)
            {
                ReportInventoryFailure(ct, false);
                return;
            }
        }
        else if (container.DoorState == EDoorState.Locked && PadlockBridge.IsPadlocked(container))
        {
            // SPT 5.0 port: a padlocked crate. Unlocking it lets Pathing Fixes remove the padlock (shot sound from the bot's gun).
            bool opened = await OpenPadlockedAsync(container, ct);
            Log.Info($"PADLOCK LOOT: {Nick} crate={container.Id} state={container.DoorState} opened={opened}");
#endif
            if (!opened)
            {
                ReportInventoryFailure(ct, false);
                return;
            }
        }
        else if (container.DoorState == EDoorState.Locked)
        {
            // It may have been relocked after the assignment.
            ReportInventoryFailure(ct, false);
            return;
        }
        else if (container.DoorState != EDoorState.Open)
        {
            using var body = _bodyGate.Enter(!DormantMode);
#if SPT5
            // An inactive (culled) container can't run the open coroutine; open it without the animation, as ghosts do.
            if (!DormantMode && container.gameObject.activeInHierarchy)
#else
            if (!DormantMode)
#endif
            {
                Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): Interact(Open), waiting {ContainerOpenAnimMs}ms anim");
                _bot.LootOpener.Interact(container, EInteractionType.Open);
            }
            // Ghosts pay the same opening time, just without the animation (disabled body). Without
            // this a ghost emptied a whole container in one continuation chain (raid 8 lesson).
            await Task.Delay(ContainerOpenAnimMs, ct);
            CheckSession(ct);
        }

        var rootItem = container.ItemOwner?.RootItem;
        _currentSourceRoot = rootItem;
        if (rootItem == null)
        {
            Log.Warning($"OrbitLootHandler.Container({Nick}, {container.name}): ItemOwner.RootItem is null — can't enumerate items");
        }
        else
        {
            _openSafeAccess = atCottageSafe;
            try
            {
                await LootContainerDrainAsync(container, rootItem, ct);
                CheckSession(ct);
            }
            finally
            {
                if (OwnsSession(ct)) _openSafeAccess = null;
            }
        }

        try
        {
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): calling LootOpener.Interact(Close), door={container.DoorState}");
            LootContainerInteraction.Close(_bot, container, DormantMode);
        }
        catch (System.Exception e)
        {
            Log.Warning($"OrbitLootHandler.Container({Nick}, {container.name}): close failed: {e.Message}");
        }
    }

    /// <summary>
    /// Four-phase drain for a container, mirroring the corpse pipeline so a weapon equip can never be
    /// followed by another pickup tx in the same session (the post-swap deferred-work freeze window).
    /// </summary>
    private async Task LootContainerDrainAsync(LootableContainer container, Item rootItem, CancellationToken ct)
    {
        CheckSession(ct);
        // Hoist every weapon, body armor and helmet found in the container out of the drain queue and into
        // their deferred phase 2/4 pipelines. Keeps every gear-affecting tx as the last op of the session.
        var drain = new List<DrainEntry>();
        var containerWeapons = new List<(Weapon weapon, string path)>();
        var containerArmors = new List<(Item item, string path)>();
        var containerHelmets = new List<(Item item, string path)>();
        var containerRigs = new List<(Item item, string path)>();
        var containerBackpacks = new List<(Item item, string path)>();
        var containerHeadsets = new List<(Item item, string path)>();
        foreach (var child in CollectImmediateChildren(rootItem))
        {
            var slotItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(child, "", slotItems, ct);
            CheckSession(ct);
            foreach (var entry in slotItems)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
#if SPT5
                if (entry.Item?.TryCast<Weapon>() is { } w)
#else
                if (entry.Item is Weapon w)
#endif
                {
                    containerWeapons.Add((w, entry.Path));
                    continue;
                }
#if SPT5
                if (entry.Item?.TryCast<Armor>() is { } armorItem)
#else
                if (entry.Item is Armor armorItem)
#endif
                {
                    containerArmors.Add((armorItem, entry.Path));
                    continue;
                }
#if SPT5
                if (entry.Item?.TryCast<Headwear>() is { } helmetItem)
#else
                if (entry.Item is Headwear helmetItem)
#endif
                {
                    containerHelmets.Add((helmetItem, entry.Path));
                    continue;
                }
#if SPT5
                if (entry.Item?.TryCast<Vest>() is { } rigItem)
#else
                if (entry.Item is Vest rigItem)
#endif
                {
                    containerRigs.Add((rigItem, entry.Path));
                    continue;
                }
#if SPT5
                if (entry.Item?.TryCast<Backpack>() is { } backpackItem)
#else
                if (entry.Item is Backpack backpackItem)
#endif
                {
                    containerBackpacks.Add((backpackItem, entry.Path));
                    continue;
                }
#if SPT5
                if (entry.Item?.TryCast<Headphones>() is { } headsetItem)
#else
                if (entry.Item is Headphones headsetItem)
#endif
                {
                    containerHeadsets.Add((headsetItem, entry.Path));
                    continue;
                }
                drain.Add(entry);
            }
        }
        if (containerWeapons.Count > 0)
        {
            var nestedWeaponIds = new HashSet<string>();
            foreach (var (w, _) in containerWeapons) nestedWeaponIds.Add(w.Id);
            drain.RemoveAll(e => IsDescendantOfWeaponSet(e.Item, nestedWeaponIds));
        }
        Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase1 drain queue size={drain.Count} non-gear entries, {containerWeapons.Count} weapon(s) + {containerArmors.Count} armor(s) + {containerHelmets.Count} helmet(s) + {containerRigs.Count} rig(s) + {containerBackpacks.Count} backpack(s) + {containerHeadsets.Count} headset(s) deferred to phase 2");

        // Resolve the post-swap weapon set so mag / ammo pickups during phase 1 can be gated against the
        // loadout the bot will end the session with (not the one it currently holds).
        await ResolvePostSwapWeaponsAsync(null, containerWeapons, ct);
        CheckSession(ct);

        // Phase 1: drain non-weapon items.
        await DrainProgressiveAsync(drain, ct);
        CheckSession(ct);

        if (containerWeapons.Count == 0 && containerArmors.Count == 0 && containerHelmets.Count == 0 && containerRigs.Count == 0 && containerBackpacks.Count == 0 && containerHeadsets.Count == 0) return;

        // Phase 2: pre-classify container weapons. Containers use equip-only semantics (no displacement) —
        // a candidate is only viable if it fits in one of the bot's currently empty weapon slots. The
        // highest-scoring viable candidate becomes the single phase 4 equip; all others get their mods
        // stripped in phase 3.
        (Weapon weapon, string path, float score)? bestWeapon = null;
        var toStrip = new List<(Weapon weapon, string path)>();
        foreach (var (w, path) in containerWeapons)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            if (!CanEquipWeaponIntoEmptySlot(w))
            {
                toStrip.Add((w, path));
                continue;
            }
#if SPT5
            var mapId = OrbitSingleton<OrbitManager>.Instance?.MapId;
#else
            var mapId = Singleton<OrbitManager>.Instance?.MapId;
#endif
            var weights = MapWeaponWeights.Resolve(mapId);
            var sourceItems = new List<Item>(WeaponScorer.Walk(_currentSourceRoot));
            var score = WeaponScorer.Score(w, sourceItems, weights);
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 pre-eval {path} → {w.LocalizedName()} fits-empty=True score={score:F1}");
            if (bestWeapon == null || score > bestWeapon.Value.score)
            {
                if (bestWeapon != null) toStrip.Add((bestWeapon.Value.weapon, bestWeapon.Value.path));
                bestWeapon = (w, path, score);
            }
            else
            {
                toStrip.Add((w, path));
            }
        }
        if (bestWeapon != null)
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 winner = {bestWeapon.Value.path} → {bestWeapon.Value.weapon.LocalizedName()} (score {bestWeapon.Value.score:F1}); stripping {toStrip.Count} other weapon(s)");

        // Phase 3: strip the mods of every weapon we won't equip. Pickup tx are safe here because no swap
        // has fired yet.
        foreach (var (w, path) in toStrip)
        {
            ct.ThrowIfCancellationRequested();
            var modItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(w, path, modItems, ct);
            CheckSession(ct);
            foreach (var modEntry in modItems)
            {
#if SPT5
                if (Orbit.Helpers.Same.Ref(modEntry.Item, w)) continue;
#else
                if (ReferenceEquals(modEntry.Item, w)) continue;
#endif
                ct.ThrowIfCancellationRequested();
                await TransferItemAsync(modEntry, ct);
                CheckSession(ct);
            }
        }

        // Phase 2b: pre-classify armor and helmet candidates. Container path is equip-only — a candidate
        // qualifies only if the bot's target slot is empty AND the candidate compatible. The highest-scoring
        // qualifying item per slot is kept; the others get nothing done to them (no mods to strip on armor).
        (Item item, string path, float score)? bestArmor = await ResolveBestGearForEmptySlotAsync(containerArmors, EquipmentSlot.ArmorVest, ct);
        CheckSession(ct);
        if (bestArmor != null)
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 armor winner = {bestArmor.Value.path} → {bestArmor.Value.item.LocalizedName()} (score {bestArmor.Value.score:F1})");
        (Item item, string path, float score)? bestHelmet = await ResolveBestGearForEmptySlotAsync(containerHelmets, EquipmentSlot.Headwear, ct);
        CheckSession(ct);
        if (bestHelmet != null)
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 helmet winner = {bestHelmet.Value.path} → {bestHelmet.Value.item.LocalizedName()} (score {bestHelmet.Value.score:F1})");
        // Rig candidates use a dedicated resolver because RigScorer is keyed off TacticalVest cells + armor
        // class instead of ArmorComponent alone.
        (Item item, string path, float score)? bestRig = null;
        if (containerRigs.Count > 0)
        {
            var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
            var rigSlot = equipment?.GetSlot(EquipmentSlot.TacticalVest);
            if (rigSlot != null && rigSlot.ContainedItem == null)
            {
                foreach (var (item, path) in containerRigs)
                {
                    await LootWorkBudget.Checkpoint(ct);
                    CheckSession(ct);
                    if (!rigSlot.CheckCompatibility(item)) continue;
                    float score;
                    using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate)) score = RigScorer.Score(item);
                    if (score <= 0f) continue;
                    if (bestRig == null || score > bestRig.Value.score) bestRig = (item, path, score);
                }
                if (bestRig != null)
                    Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 rig winner = {bestRig.Value.path} → {bestRig.Value.item.LocalizedName()} (score {bestRig.Value.score:F1})");
            }
        }
        (Item item, string path, float score)? bestBackpack = null;
        if (containerBackpacks.Count > 0)
        {
            var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
            var backpackSlot = equipment?.GetSlot(EquipmentSlot.Backpack);
            if (backpackSlot != null && backpackSlot.ContainedItem == null)
            {
                foreach (var (item, path) in containerBackpacks)
                {
                    await LootWorkBudget.Checkpoint(ct);
                    CheckSession(ct);
                    if (!backpackSlot.CheckCompatibility(item)) continue;
                    float score;
                    using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate)) score = BackpackScorer.Score(item);
                    if (score <= 0f) continue;
                    if (bestBackpack == null || score > bestBackpack.Value.score) bestBackpack = (item, path, score);
                }
                if (bestBackpack != null)
                    Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 backpack winner = {bestBackpack.Value.path} → {bestBackpack.Value.item.LocalizedName()} (score {bestBackpack.Value.score:F1})");
            }
        }
        (Item item, string path, float score)? bestHeadset = null;
        if (containerHeadsets.Count > 0)
        {
            var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
            var earpieceSlot = equipment?.GetSlot(EquipmentSlot.Earpiece);
            if (earpieceSlot != null && earpieceSlot.ContainedItem == null)
            {
                foreach (var (item, path) in containerHeadsets)
                {
                    await LootWorkBudget.Checkpoint(ct);
                    CheckSession(ct);
                    if (!earpieceSlot.CheckCompatibility(item)) continue;
                    float score;
                    using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate)) score = HeadsetScorer.Score(item);
                    if (score <= 0f) continue;
                    if (bestHeadset == null || score > bestHeadset.Value.score) bestHeadset = (item, path, score);
                }
                if (bestHeadset != null)
                    Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase2 headset winner = {bestHeadset.Value.path} → {bestHeadset.Value.item.LocalizedName()} (score {bestHeadset.Value.score:F1})");
            }
        }

        // A sleeper equips too. Every gear equip below is an inventory transaction, the same kind the ghost
        // pickups above already run on an inactive body. Only the weapon path touches the hands, and the
        // swapper's dormant variant leaves them alone (hands resync at wake, see WeaponSwapper).

        // Phase 4: perform up to four equips in sequence (weapon → armor → helmet → rig), each preceded by a
        // settle so the bot's BSG-side state is quiescent before the next op. These are the last BSG ops of
        // the session — no further pickup tx can collide with deferred work.
        if (bestWeapon != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — weapon");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            if (!CanEquipWeaponIntoEmptySlot(bestWeapon.Value.weapon))
            {
                Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 SKIP {bestWeapon.Value.path} → {bestWeapon.Value.weapon.LocalizedName()} — no longer fits any empty slot");
            }
            else
            {
                Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform equip {bestWeapon.Value.path} → {bestWeapon.Value.weapon.LocalizedName()}");
                await TransferItemAsync(new DrainEntry(bestWeapon.Value.weapon, bestWeapon.Value.path), ct);
                CheckSession(ct);
            }
        }
        if (bestArmor != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — armor");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform armor equip → {bestArmor.Value.item.LocalizedName()}");
            if (await ArmorSwapper.TryEquipOnlyAsync(_bot, bestArmor.Value.item, EquipmentSlot.ArmorVest, ct) == ArmorSwapper.Outcome.Swapped)
                RecordEquipmentTransfer(ct);
            CheckSession(ct);
            _bot.AIData?.CalcPower();
        }
        if (bestHelmet != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — helmet");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform helmet equip → {bestHelmet.Value.item.LocalizedName()}");
            if (await ArmorSwapper.TryEquipOnlyAsync(_bot, bestHelmet.Value.item, EquipmentSlot.Headwear, ct) == ArmorSwapper.Outcome.Swapped)
                RecordEquipmentTransfer(ct);
            CheckSession(ct);
            _bot.AIData?.CalcPower();
        }
        if (bestRig != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — rig");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform rig equip → {bestRig.Value.item.LocalizedName()}");
            if (await RigSwapper.TryEquipOnlyAsync(_bot, bestRig.Value.item, ct) == RigSwapper.Outcome.Swapped)
                RecordEquipmentTransfer(ct);
            CheckSession(ct);
            _bot.AIData?.CalcPower();
        }
        if (bestBackpack != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — backpack");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform backpack equip → {bestBackpack.Value.item.LocalizedName()}");
            if (await BackpackSwapper.TryEquipOnlyAsync(_bot, bestBackpack.Value.item, ct) == BackpackSwapper.Outcome.Swapped)
                RecordEquipmentTransfer(ct);
            CheckSession(ct);
        }
        if (bestHeadset != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 pre-equip settle (2500ms) — headset");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            Log.Info($"OrbitLootHandler.Container({Nick}, {container.name}): phase4 perform headset equip → {bestHeadset.Value.item.LocalizedName()}");
            if (await HeadsetSwapper.TryEquipOnlyAsync(_bot, bestHeadset.Value.item, ct) == HeadsetSwapper.Outcome.Swapped)
                RecordEquipmentTransfer(ct);
            CheckSession(ct);
        }
    }

    private async Task<(Item item, string path, float score)?> ResolveBestGearForEmptySlotAsync(List<(Item item, string path)> candidates, EquipmentSlot slotKind, CancellationToken ct)
    {
        CheckSession(ct);
        if (candidates.Count == 0) return null;
        var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
        var slot = equipment?.GetSlot(slotKind);
        if (slot == null || slot.ContainedItem != null) return null; // equip-only — slot must already be empty
        (Item item, string path, float score)? best = null;
        foreach (var (item, path) in candidates)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            if (!slot.CheckCompatibility(item)) continue;
            float score;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate)) score = ArmorScorer.Score(item);
            if (score <= 0f) continue;
            if (best == null || score > best.Value.score) best = (item, path, score);
        }
        return best;
    }

    private bool CanEquipWeaponIntoEmptySlot(Weapon weapon)
    {
        if (DormantMode) return false;
        // "Bots keep their spawn weapons": an empty slot stays empty — found weapons are bag loot only.
        if (ServerConfig.Loot.KeepSpawnWeapons) return false;
        var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
        if (equipment == null) return false;
        foreach (var slotKind in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
        {
            var slot = equipment.GetSlot(slotKind);
            if (slot == null || slot.ContainedItem != null) continue;
            if (slot.CheckCompatibility(weapon)) return true;
        }
        return false;
    }

    private async Task LootCorpseAsync(Corpse corpse, CancellationToken ct)
    {
        CheckSession(ct);
        await LootWorkBudget.Checkpoint(ct);
        CheckSession(ct);
        var equip = corpse.Item;
        if (equip == null)
        {
            Log.Warning($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): Item is null — nothing to drain");
            return;
        }

#if SPT5
        var inventoryEquipment = equip?.TryCast<InventoryEquipment>();
#else
        var inventoryEquipment = equip as InventoryEquipment;
#endif
        if (inventoryEquipment == null)
        {
            Log.Warning($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): Item is {equip.GetType().Name}, not InventoryEquipment — drain skipped");
            return;
        }

#if SPT5
        // SPT 5.0 [2026-12-08]: PMC bodies report Side Savage too; a PMC carries a dogtag, a scav does not.
        var isPmc = corpse.Side == EPlayerSide.Bear || corpse.Side == EPlayerSide.Usec
            || inventoryEquipment.GetSlot(EquipmentSlot.Dogtag)?.ContainedItem != null;
#else
        var isPmc = corpse.Side == EPlayerSide.Bear || corpse.Side == EPlayerSide.Usec;
#endif
        var lootableSlots = isPmc ? CorpseLootableSlotsPmc : CorpseLootableSlotsNonPmc;
        var corpseBelt = PackNStrapCompat.CorpseBelt(inventoryEquipment);
        _currentSourceRoot = inventoryEquipment;

        // Two interleaved timelines merged into one chronological queue: visible-track grabs are spaced by
        // InstantGrabDelayMs, search-track slots are sequential with progressive per-item reveal. Slot order
        // is randomised per track for natural variation.
        var visibleOrder = lootableSlots.Where(s => !SearchableCorpseSlots.Contains(s)).OrderBy(_ => Random.value).ToList();
        var searchSlots = lootableSlots.Where(s => SearchableCorpseSlots.Contains(s));
#if SPT5
        if (corpseBelt != null && PackNStrapCompat.CanSearchBelt(inventoryEquipment.Owner?.TryCast<CorpseItemController>()))
#else
        if (corpseBelt != null && PackNStrapCompat.CanSearchBelt(inventoryEquipment.Owner as CorpseItemController))
#endif
            searchSlots = searchSlots.Concat(new[] { EquipmentSlot.ArmBand });
        var searchOrder = searchSlots.OrderBy(_ => Random.value).ToList();
        Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): side={corpse.Side} pmc={isPmc} visibleOrder=[{string.Join(",", visibleOrder)}] searchOrder=[{string.Join(",", searchOrder)}]");

        // Loot session phases: 1 — drain non-weapon equipment + searchable grids; 2 — pre-classify every
        // corpse weapon (synchronous WouldSwap); 3 — strip mods of non-best weapons; 4 — fire the single best
        // swap, last BSG op of the session.
        bool IsWeaponSlot(EquipmentSlot s)
            => s == EquipmentSlot.FirstPrimaryWeapon || s == EquipmentSlot.SecondPrimaryWeapon || s == EquipmentSlot.Holster;
        bool IsGearSlot(EquipmentSlot s)
            => s == EquipmentSlot.ArmorVest || s == EquipmentSlot.Headwear || s == EquipmentSlot.Earpiece;

        // Hoist every weapon found on the corpse — slot-equipped or nested in a container — out of the drain
        // queue and into the phase 2/4 swap pipeline. Keeps swap dispatch separated from mid-drain pickup tx.
        var corpseWeapons = new List<(string sourcePath, Weapon weapon)>();
        foreach (var slotKind in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
        {
            var slot = inventoryEquipment.GetSlot(slotKind);
#if SPT5
            if (slot?.ContainedItem?.TryCast<Weapon>() is { } weaponInSlot)
#else
            if (slot?.ContainedItem is Weapon weaponInSlot)
#endif
                corpseWeapons.Add((slotKind.ToString(), weaponInSlot));
        }
        // Same hoisting for body armor, helmet and rig so they go through the gear swap paths instead of
        // being looted as loose items by the regular drain.
        Item corpseArmorItem = null;
        Item corpseHelmetItem = null;
        Item corpseRigItem = null;
        Item corpseBackpackItem = null;
        Item corpseHeadsetItem = null;
        var armorSlot = inventoryEquipment.GetSlot(EquipmentSlot.ArmorVest);
        if (armorSlot?.ContainedItem != null) corpseArmorItem = armorSlot.ContainedItem;
        var headwearSlot = inventoryEquipment.GetSlot(EquipmentSlot.Headwear);
        if (headwearSlot?.ContainedItem != null) corpseHelmetItem = headwearSlot.ContainedItem;
        var corpseRigSlot = inventoryEquipment.GetSlot(EquipmentSlot.TacticalVest);
        if (corpseRigSlot?.ContainedItem != null) corpseRigItem = corpseRigSlot.ContainedItem;
        var corpseBackpackSlot = inventoryEquipment.GetSlot(EquipmentSlot.Backpack);
        if (corpseBackpackSlot?.ContainedItem != null) corpseBackpackItem = corpseBackpackSlot.ContainedItem;
        var earpieceSlot = inventoryEquipment.GetSlot(EquipmentSlot.Earpiece);
        if (earpieceSlot?.ContainedItem != null) corpseHeadsetItem = earpieceSlot.ContainedItem;

        var queue = new List<(int revealMs, EquipmentSlot slot, DrainEntry entry)>();
        var visibleCursorMs = 0;
        foreach (var slotKind in visibleOrder)
        {
            if (IsWeaponSlot(slotKind) || IsGearSlot(slotKind)) continue;
            var slot = inventoryEquipment.GetSlot(slotKind);
            var root = slot?.ContainedItem;
            if (root == null) continue;
            var slotItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(root, slotKind.ToString(), slotItems, ct);
            CheckSession(ct);
            foreach (var entry in slotItems)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
#if SPT5
                if (entry.Item?.TryCast<Weapon>() is { } nestedWeapon)
#else
                if (entry.Item is Weapon nestedWeapon)
#endif
                {
                    corpseWeapons.Add((entry.Path, nestedWeapon));
                    continue;
                }
                // The rig (TacticalVest top-level item) is hoisted out for the phase 2/4 rig swap; its
                // contents (mags / grenades / etc.) stay in the drain queue and get looted normally.
#if SPT5
                if (slotKind == EquipmentSlot.TacticalVest && Orbit.Helpers.Same.Ref(entry.Item, corpseRigItem)) continue;
#else
                if (slotKind == EquipmentSlot.TacticalVest && ReferenceEquals(entry.Item, corpseRigItem)) continue;
#endif
                // Same for the backpack top-level item — contents drained, the bag itself goes through
                // the phase 2/4 backpack swap.
#if SPT5
                if (slotKind == EquipmentSlot.Backpack && Orbit.Helpers.Same.Ref(entry.Item, corpseBackpackItem)) continue;
#else
                if (slotKind == EquipmentSlot.Backpack && ReferenceEquals(entry.Item, corpseBackpackItem)) continue;
#endif
                queue.Add((visibleCursorMs, slotKind, entry));
                visibleCursorMs += InstantGrabDelayMs;
            }
        }

        var searchCursorMs = 0;
        foreach (var slotKind in searchOrder)
        {
            if (IsWeaponSlot(slotKind) || IsGearSlot(slotKind)) continue;
            var slot = inventoryEquipment.GetSlot(slotKind);
            var root = slot?.ContainedItem;
#if SPT5
            if (root == null || (slotKind == EquipmentSlot.ArmBand && !Orbit.Helpers.Same.Ref(root, corpseBelt))) continue;
#else
            if (root == null || (slotKind == EquipmentSlot.ArmBand && !ReferenceEquals(root, corpseBelt))) continue;
#endif
            var slotItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(root, slotKind == EquipmentSlot.ArmBand ? "Belt" : slotKind.ToString(), slotItems, ct);
            CheckSession(ct);
            // Search the contents and leave the equipped belt on the body.
            if (slotKind == EquipmentSlot.ArmBand)
            {
#if SPT5
                slotItems.RemoveAll(entry => Orbit.Helpers.Same.Ref(entry.Item, corpseBelt));
#else
                slotItems.RemoveAll(entry => ReferenceEquals(entry.Item, corpseBelt));
#endif
                Log.Info($"BELT LOOT: {Nick} corpse={corpse.name} entries={slotItems.Count}");
            }
            var lastRevealOffset = 0;
            for (var i = 0; i < slotItems.Count; i++)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
#if SPT5
                if (slotItems[i].Item?.TryCast<Weapon>() is { } nestedWeapon)
#else
                if (slotItems[i].Item is Weapon nestedWeapon)
#endif
                {
                    corpseWeapons.Add((slotItems[i].Path, nestedWeapon));
                    continue;
                }
#if SPT5
                if (slotKind == EquipmentSlot.TacticalVest && Orbit.Helpers.Same.Ref(slotItems[i].Item, corpseRigItem)) continue;
                if (slotKind == EquipmentSlot.Backpack && Orbit.Helpers.Same.Ref(slotItems[i].Item, corpseBackpackItem)) continue;
#else
                if (slotKind == EquipmentSlot.TacticalVest && ReferenceEquals(slotItems[i].Item, corpseRigItem)) continue;
                if (slotKind == EquipmentSlot.Backpack && ReferenceEquals(slotItems[i].Item, corpseBackpackItem)) continue;
#endif
                var offset = System.Math.Min(InitialSearchMs + i * PerItemRevealMs, MaxRevealCapMs);
                queue.Add((searchCursorMs + offset, slotKind, slotItems[i]));
                lastRevealOffset = offset;
            }
            searchCursorMs += lastRevealOffset;
        }

        // Drop any drain entries that descend from a nested weapon — those mods belong to a weapon being
        // evaluated for swap in phase 2 and would otherwise be stripped before the decision.
        var nestedWeaponIds = new HashSet<string>();
        foreach (var (_, w) in corpseWeapons) nestedWeaponIds.Add(w.Id);
        queue.RemoveAll(e => IsDescendantOfWeaponSet(e.entry.Item, nestedWeaponIds));

        queue.Sort((a, b) => a.revealMs.CompareTo(b.revealMs));
        var totalEstimatedMs = queue.Count > 0 ? queue[queue.Count - 1].revealMs : 0;
        Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase1 drain queue size={queue.Count} non-weapon entries, {corpseWeapons.Count} weapon(s) deferred to phase 2, last reveal at {totalEstimatedMs}ms");
        for (var i = 0; i < queue.Count; i++)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            var e = queue[i];
            Log.Debug($"  [{i}] T={e.revealMs}ms slot={e.slot} path={e.entry.Path} item={e.entry.Item.LocalizedName()} ({e.entry.Item.Width}x{e.entry.Item.Height}, price={ItemPriceLookup.GetPrice(e.entry.Item):N0}₽, perSlot={ItemPriceLookup.GetPricePerSlot(e.entry.Item):N0}₽)");
        }

        // Resolve the post-swap weapon set so mag / ammo pickups during phase 1 can be gated against the
        // loadout the bot will end the session with (not the one it currently holds).
        var corpseWeaponsForResolver = corpseWeapons.ConvertAll(t => (t.sourcePath, t.weapon));
        await ResolvePostSwapWeaponsAsync(corpseWeaponsForResolver, null, ct);
        CheckSession(ct);

        // Phase 1: drain everything that isn't a corpse weapon slot (rig / pockets / armor / bag, plus their
        // contents).
        var startTime = Time.realtimeSinceStartup;
        for (var i = 0; i < queue.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var entry = queue[i];
            var elapsedMs = (int)((Time.realtimeSinceStartup - startTime) * 1000);
            var waitMs = entry.revealMs - elapsedMs; // ghosts pay real reveal time too
            if (waitMs > 0)
            {
                Log.Debug($"OrbitLootHandler.Corpse({Nick}): waiting {waitMs}ms for queue[{i}] (T={entry.revealMs}ms, elapsed={elapsedMs}ms) — {entry.entry.Path}/{entry.entry.Item.LocalizedName()}");
                await Task.Delay(waitMs, ct);
                CheckSession(ct);
            }
            else
            {
                Log.Debug($"OrbitLootHandler.Corpse({Nick}): queue[{i}] already revealed (T={entry.revealMs}ms, elapsed={elapsedMs}ms) — immediate grab on {entry.entry.Path}/{entry.entry.Item.LocalizedName()}");
            }
            await TransferItemAsync(entry.entry, ct);
            CheckSession(ct);
        }

        if (corpseArmorItem != null) _inspected[corpseArmorItem] = EquipmentSlot.ArmorVest;
        if (corpseHelmetItem != null) _inspected[corpseHelmetItem] = EquipmentSlot.Headwear;
        if (corpseRigItem != null) _inspected[corpseRigItem] = EquipmentSlot.TacticalVest;
        if (corpseBackpackItem != null) _inspected[corpseBackpackItem] = EquipmentSlot.Backpack;
        if (corpseHeadsetItem != null) _inspected[corpseHeadsetItem] = EquipmentSlot.Earpiece;

        // Phase 2: synchronous WouldSwap pre-check on every corpse weapon. No BSG tx is fired. Keeps the
        // highest-scoring accepted weapon as the single swap candidate; all others (rejected or not-best) are
        // queued for mod-stripping.
        (string sourcePath, Weapon weapon, float score)? best = null;
        var toStrip = new List<(string sourcePath, Weapon weapon)>();
        foreach (var (sourcePath, weaponRoot) in corpseWeapons)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            WeaponSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = WeaponSwapper.WouldSwap(_bot, weaponRoot, _currentSourceRoot, _lootedItemIds, DormantMode);
            _inspected[weaponRoot] = null;
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval {sourcePath} → {weaponRoot.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (!verdict.WouldSwap)
            {
                toStrip.Add((sourcePath, weaponRoot));
                continue;
            }
            if (best == null || verdict.CandidateScore > best.Value.score)
            {
                if (best != null) toStrip.Add((best.Value.sourcePath, best.Value.weapon));
                best = (sourcePath, weaponRoot, verdict.CandidateScore);
            }
            else
            {
                toStrip.Add((sourcePath, weaponRoot));
            }
        }
        if (best != null)
            Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 winner = {best.Value.sourcePath} → {best.Value.weapon.LocalizedName()} (score {best.Value.score:F1}); stripping {toStrip.Count} other weapon(s)");

        // Same pre-classification for body armor and helmet. Each slot is independent — the bot can swap a
        // better armor and a better helmet in the same session.
        (EquipmentSlot slotKind, Item candidate, float score)? bestArmor = null;
        if (corpseArmorItem != null)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            ArmorSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = ArmorSwapper.WouldSwap(_bot, corpseArmorItem, EquipmentSlot.ArmorVest);
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval ArmorVest → {corpseArmorItem.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (verdict.WouldSwap) bestArmor = (EquipmentSlot.ArmorVest, corpseArmorItem, verdict.CandidateScore);
        }
        (EquipmentSlot slotKind, Item candidate, float score)? bestHelmet = null;
        if (corpseHelmetItem != null)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            ArmorSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = ArmorSwapper.WouldSwap(_bot, corpseHelmetItem, EquipmentSlot.Headwear);
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval Headwear → {corpseHelmetItem.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (verdict.WouldSwap) bestHelmet = (EquipmentSlot.Headwear, corpseHelmetItem, verdict.CandidateScore);
        }
        (Item candidate, float score)? bestRig = null;
        if (corpseRigItem != null)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            RigSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = RigSwapper.WouldSwap(_bot, corpseRigItem);
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval TacticalVest → {corpseRigItem.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (verdict.WouldSwap) bestRig = (corpseRigItem, verdict.CandidateScore);
        }
        (Item candidate, float score)? bestBackpack = null;
        if (corpseBackpackItem != null)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            BackpackSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = BackpackSwapper.WouldSwap(_bot, corpseBackpackItem);
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval Backpack → {corpseBackpackItem.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (verdict.WouldSwap) bestBackpack = (corpseBackpackItem, verdict.CandidateScore);
        }
        (Item candidate, float score)? bestHeadset = null;
        if (corpseHeadsetItem != null)
        {
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            HeadsetSwapper.WouldSwapResult verdict;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                verdict = HeadsetSwapper.WouldSwap(_bot, corpseHeadsetItem);
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase2 pre-eval Earpiece → {corpseHeadsetItem.LocalizedName()} would-swap={verdict.WouldSwap} score={verdict.CandidateScore:F1}");
            if (verdict.WouldSwap) bestHeadset = (corpseHeadsetItem, verdict.CandidateScore);
        }

        // Phase 3: strip the mods of every weapon we won't swap. Pickup tx are safe here because no swap has
        // fired yet.
        foreach (var (sourcePath, weaponToStrip) in toStrip)
        {
            ct.ThrowIfCancellationRequested();
            var modItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(weaponToStrip, sourcePath, modItems, ct);
            CheckSession(ct);
            foreach (var modEntry in modItems)
            {
#if SPT5
                if (Orbit.Helpers.Same.Ref(modEntry.Item, weaponToStrip)) continue;
#else
                if (ReferenceEquals(modEntry.Item, weaponToStrip)) continue;
#endif
                ct.ThrowIfCancellationRequested();
                Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase3 strip mod {modEntry.Path}/{modEntry.Item.LocalizedName()} from {weaponToStrip.LocalizedName()}");
                await TransferItemAsync(modEntry, ct);
                CheckSession(ct);
            }
        }

        // A sleeper swaps too: gear swaps are plain inventory transactions, and the weapon swapper's dormant
        // variant never moves the weapon in hands (promotion and redraw are deferred, see WeaponSwapper).

        // Phase 4: perform the single best swap — last BSG-affecting op of the session.
        if (best != null)
        {
            ct.ThrowIfCancellationRequested();
            // Pre-swap settle: let pickup tx fired in phases 1 and 3 quiesce. Mirrors the post-swap settle so
            // the bot is stable on both sides of the swap window.
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-swap settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            // Re-evaluate against the bot's updated loadout (phase 3 may have widened its ammo pool, shifting
            // the baseline). The recheck also surfaces the weapon that will be displaced so its mods can be
            // salvaged before the swap fires.
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            WeaponSwapper.WouldSwapResult recheck;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                recheck = WeaponSwapper.WouldSwap(_bot, best.Value.weapon, _currentSourceRoot, _lootedItemIds, DormantMode);
            if (!recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP {best.Value.sourcePath} → {best.Value.weapon.LocalizedName()} — no longer beats updated loadout");
                return;
            }
            if (DormantMode && recheck.DisplacedWeapon != null && WeaponSwapper.IsInHands(_bot, recheck.DisplacedWeapon))
            {
                // Checked BEFORE the pre-strip: the dormant swapper would refuse this swap, and stripping the
                // mods off a weapon the bot then keeps would only damage its own gun.
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP weapon swap, the weapon it would displace is in the sleeper's hands");
                recheck = WeaponSwapper.WouldSwapResult.No;
            }
            if (recheck.WouldSwap && recheck.DisplacedWeapon != null)
            {
                Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-strip mods of {recheck.DisplacedWeapon.LocalizedName()} (will be thrown to corpse by swap)");
                var displacedModItems = new List<DrainEntry>();
                await EnumerateItemsForDrainAsync(recheck.DisplacedWeapon, "BotDisplaced", displacedModItems, ct);
                CheckSession(ct);
                foreach (var modEntry in displacedModItems)
                {
#if SPT5
                    if (Orbit.Helpers.Same.Ref(modEntry.Item, recheck.DisplacedWeapon)) continue;
#else
                    if (ReferenceEquals(modEntry.Item, recheck.DisplacedWeapon)) continue;
#endif
                    ct.ThrowIfCancellationRequested();
                    Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 strip mod {modEntry.Path}/{modEntry.Item.LocalizedName()} from to-be-displaced {recheck.DisplacedWeapon.LocalizedName()}");
                    await TransferItemAsync(modEntry, ct);
                    CheckSession(ct);
                }
            }
            if (recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform weapon swap — candidate {best.Value.weapon.LocalizedName()} (from corpse {best.Value.sourcePath}); destination decided by WeaponSwapper");
                _allowWeaponSwapPath = true;
                try { await TransferItemAsync(new DrainEntry(best.Value.weapon, best.Value.sourcePath), ct); }
                finally { if (OwnsSession(ct)) _allowWeaponSwapPath = false; }
                // Only a swap that went through changes what the bot carries: tidy the magazines of a weapon that
                // left it, then take the reserve for the weapon that arrived (the swapper's dormant and hands
                // refusals have run by now, so nothing was moved for a swap that did not happen).
                if (_swappedWeaponIds.Contains(best.Value.weapon.Id))
                {
                    CheckSession(ct);
                    if (recheck.DisplacedWeapon != null)
                        await MagazineReserve.CleanMagazinesAsync(_bot, _currentSourceRoot, DormantMode, ct);
                    CheckSession(ct);
                    await MagazineReserve.TakeAsync(_bot, best.Value.weapon, _currentSourceRoot, _lootedItemIds, DormantMode, ct);
                    CheckSession(ct);
                }
            }
        }

        // Phase 4b: body armor swap. Independent of the weapon swap; if both fired, the bot's inventory
        // controller already had its post-weapon-swap settle window so we just pre-settle again and proceed.
        if (bestArmor != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-armor settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            ArmorSwapper.WouldSwapResult recheck;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                recheck = ArmorSwapper.WouldSwap(_bot, bestArmor.Value.candidate, bestArmor.Value.slotKind);
            if (!recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP armor → {bestArmor.Value.candidate.LocalizedName()} — no longer beats updated loadout");
            }
            else
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform armor swap → {bestArmor.Value.candidate.LocalizedName()}");
                if (await ArmorSwapper.TryHandleAsync(_bot, bestArmor.Value.candidate, bestArmor.Value.slotKind, ct) == ArmorSwapper.Outcome.Swapped)
                    RecordEquipmentTransfer(ct);
                CheckSession(ct);
                _bot.AIData?.CalcPower();
            }
        }

        // Phase 4c: helmet swap. Same pattern as armor.
        if (bestHelmet != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-helmet settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            ArmorSwapper.WouldSwapResult recheck;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                recheck = ArmorSwapper.WouldSwap(_bot, bestHelmet.Value.candidate, bestHelmet.Value.slotKind);
            if (!recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP helmet → {bestHelmet.Value.candidate.LocalizedName()} — no longer beats updated loadout");
            }
            else
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform helmet swap → {bestHelmet.Value.candidate.LocalizedName()}");
                if (await ArmorSwapper.TryHandleAsync(_bot, bestHelmet.Value.candidate, bestHelmet.Value.slotKind, ct) == ArmorSwapper.Outcome.Swapped)
                    RecordEquipmentTransfer(ct);
                CheckSession(ct);
                _bot.AIData?.CalcPower();
            }
        }

        // Phase 4d: rig swap. Same-type only (simple ↔ simple, armored ↔ armored). Item transfer from the
        // current rig to the candidate happens inside RigSwapper.TryHandleAsync before the atomic Swap so the
        // bot keeps their carry.
        if (bestRig != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-rig settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            var candidate = bestRig.Value.candidate;
            if (await ReadyForCorpseTransferAsync(candidate, ct, optionalRig: true)
#if SPT5
                && Same.Ref(inventoryEquipment.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem, candidate))
#else
                && ReferenceEquals(inventoryEquipment.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem, candidate))
#endif
            {
                RigSwapper.WouldSwapResult recheck;
                using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                    recheck = RigSwapper.WouldSwap(_bot, candidate);
                if (!recheck.WouldSwap)
                {
                    Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP rig → {candidate.LocalizedName()} — no longer beats updated loadout");
                }
                else
                {
                    Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform rig swap → {candidate.LocalizedName()}");
                    if (await RigSwapper.TryHandleAsync(_bot, candidate, ct) == RigSwapper.Outcome.Swapped)
                        RecordEquipmentTransfer(ct);
                    CheckSession(ct);
                    _bot.AIData?.CalcPower();
                }
            }
        }

        // Phase 4e: backpack swap. Pure capacity play, no type split. The bot's carry is transferred into
        // the candidate bag inside BackpackSwapper.TryHandleAsync before the atomic Swap; the corpse's
        // value-gated leftovers ride along into our inventory with the bag.
        if (bestBackpack != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-backpack settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            BackpackSwapper.WouldSwapResult recheck;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                recheck = BackpackSwapper.WouldSwap(_bot, bestBackpack.Value.candidate);
            if (!recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP backpack → {bestBackpack.Value.candidate.LocalizedName()} — no longer beats updated loadout");
            }
            else
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform backpack swap → {bestBackpack.Value.candidate.LocalizedName()}");
                if (await BackpackSwapper.TryHandleAsync(_bot, bestBackpack.Value.candidate, ct) == BackpackSwapper.Outcome.Swapped)
                    RecordEquipmentTransfer(ct);
                CheckSession(ct);
            }
        }

        // Phase 4f: headset swap. Simple atomic swap, no grids / contents / no AI-power impact.
        if (bestHeadset != null)
        {
            ct.ThrowIfCancellationRequested();
            Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 pre-headset settle (2500ms)");
            await Task.Delay(2500, ct);
            CheckSession(ct);
            await LootWorkBudget.Checkpoint(ct);
            CheckSession(ct);
            HeadsetSwapper.WouldSwapResult recheck;
            using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                recheck = HeadsetSwapper.WouldSwap(_bot, bestHeadset.Value.candidate);
            if (!recheck.WouldSwap)
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 SKIP headset → {bestHeadset.Value.candidate.LocalizedName()} — no longer beats updated loadout");
            }
            else
            {
                Log.Info($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): phase4 perform headset swap → {bestHeadset.Value.candidate.LocalizedName()}");
                if (await HeadsetSwapper.TryHandleAsync(_bot, bestHeadset.Value.candidate, ct) == HeadsetSwapper.Outcome.Swapped)
                    RecordEquipmentTransfer(ct);
                CheckSession(ct);
            }
        }
    }

    // Parent ids already reported for a self-referencing CurrentAddress (BSG's InventoryEquipment loops back
    // on itself as a root). De-dups the warning so it fires once per id per session.
    private static readonly HashSet<string> _cycleWarningSeen = new();

    private static bool IsDescendantOfWeaponSet(Item item, HashSet<string> weaponIds)
    {
        if (weaponIds.Count == 0 || item == null) return false;
        const int maxDepth = 32;
        HashSet<string> visited = null;
        var addr = item.CurrentAddress;
        var depth = 0;
        while (addr != null && depth < maxDepth)
        {
            var parent = addr.Container?.ParentItem;
            if (parent == null) return false;
            if (weaponIds.Contains(parent.Id)) return true;
            if (visited == null) visited = new HashSet<string>();
            if (!visited.Add(parent.Id))
            {
                if (_cycleWarningSeen.Add(parent.Id))
                    Log.Debug($"OrbitLootHandler.IsDescendantOfWeaponSet: cycle at parent id={parent.Id} after {depth} hops (BSG-side root self-reference, expected)");
                return false;
            }
            addr = parent.CurrentAddress;
            depth++;
        }
        if (depth >= maxDepth)
            Log.Warning($"OrbitLootHandler.IsDescendantOfWeaponSet: max depth {maxDepth} reached without root — bailing");
        return false;
    }

    // Progressive reveal: each item becomes discoverable at InitialSearchMs + i × PerItemRevealMs (capped).
    // Grabs fire as soon as the reveal time elapses; a fast grab waits for the next reveal, a slow grab
    // transitions straight to an already-visible item.
    private async Task DrainProgressiveAsync(List<DrainEntry> items, CancellationToken ct)
    {
        CheckSession(ct);
        if (items.Count == 0) return;
        for (var i = 0; i < items.Count; i++)
        {
            var revealMs = System.Math.Min(InitialSearchMs + i * PerItemRevealMs, MaxRevealCapMs);
            var entry = items[i];
            Log.Debug($"  [{i}] T={revealMs}ms path={entry.Path} item={entry.Item.LocalizedName()} ({entry.Item.Width}x{entry.Item.Height}, price={ItemPriceLookup.GetPrice(entry.Item):N0}₽, perSlot={ItemPriceLookup.GetPricePerSlot(entry.Item):N0}₽)");
        }
        var startTime = Time.realtimeSinceStartup;
        for (var i = 0; i < items.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            BumpLootActivity(); // each drain entry is forward progress, keeps the watchdog patient
            var revealMs = System.Math.Min(InitialSearchMs + i * PerItemRevealMs, MaxRevealCapMs);
            var elapsedMs = (int)((Time.realtimeSinceStartup - startTime) * 1000);
            var waitMs = revealMs - elapsedMs; // ghosts pay real reveal time too
            if (waitMs > 0)
            {
                Log.Debug($"OrbitLootHandler.Drain({Nick}): waiting {waitMs}ms for item[{i}] (T={revealMs}ms, elapsed={elapsedMs}ms) — {items[i].Path}/{items[i].Item.LocalizedName()}");
                await Task.Delay(waitMs, ct);
                CheckSession(ct);
            }
            else
            {
                Log.Debug($"OrbitLootHandler.Drain({Nick}): item[{i}] already revealed (T={revealMs}ms, elapsed={elapsedMs}ms) — immediate grab on {items[i].Path}/{items[i].Item.LocalizedName()}");
            }
            await TransferItemAsync(items[i], ct);
            CheckSession(ct);
        }
    }

    private async Task LootLooseItemAsync(LootItem lootItem, CancellationToken ct)
    {
        CheckSession(ct);
        if (lootItem.Item == null)
        {
            Log.Warning($"OrbitLootHandler.Loose({Nick}, {lootItem.name}): lootItem.Item is null");
            return;
        }
        Log.Debug($"OrbitLootHandler.Loose({Nick}, {lootItem.name}): awaiting 0.5s, item={lootItem.Item.LocalizedName()}");
        _currentSourceRoot = lootItem.Item;
        await Task.Delay(500, ct); // ghosts included — same approach time as an awake pickup
        CheckSession(ct);
        await PickupLooseAsync(lootItem.Item, ct);
        CheckSession(ct);
    }

    // Silent inventory→inventory transfer (container/corpse path). No per-item Pickup state — the
    // open/inspect animation already played once.
    private Task<bool> TransferItemAsync(Item item, CancellationToken ct)
        => TransferItemAsync(new DrainEntry(item, ""), ct);

    private async Task<bool> TransferItemAsync(DrainEntry entry, CancellationToken ct)
    {
        CheckSession(ct);
        // Bump the watchdog on every transfer attempt — each one is forward progress regardless of
        // outcome (TAKE / SKIP / SWAP all count).
        BumpLootActivity();
        // Skip entries that descend from a weapon already moved into the bot's slots by a swap — re-picking
        // them would detach mods from the freshly equipped weapon.
        if (entry.Item != null && IsDescendantOfSwappedWeapon(entry.Item))
        {
            Log.Debug($"OrbitLootHandler.Transfer({Nick}): SKIP {entry.Item.LocalizedName()} at {entry.Path} (descends from a swapped weapon)");
            return false;
        }

        // Weapons take the swap path. Only corpse loot (phase 4) can fire the displacement variant — that
        // path is sequenced to make the swap the last BSG op of the session. Container weapons go through
        // equip-only; if no empty slot fits, fall through to the default placement so the weapon lands in the
        // bot's bag instead of being left behind.
#if SPT5
        if (entry.Item?.TryCast<Weapon>() is { } candidateWeapon)
#else
        if (entry.Item is Weapon candidateWeapon)
#endif
        {
            using var body = _bodyGate.Enter(!DormantMode);
            WeaponSwapper.Outcome outcome;
            if (_allowWeaponSwapPath)
            {
                outcome = await WeaponSwapper.TryHandleAsync(_bot, candidateWeapon, _currentSourceRoot, ct, DormantMode, _lootedItemIds);
                CheckSession(ct);
            }
            else if (DormantMode)
            {
                // Dormant: an empty weapon slot can be filled without touching the hands; otherwise the weapon
                // goes to the bag through the default placement below.
                outcome = await WeaponSwapper.TryEquipOnlyAsync(_bot, candidateWeapon, ct, dormant: true);
                CheckSession(ct);
                if (outcome == WeaponSwapper.Outcome.Skipped) outcome = WeaponSwapper.Outcome.NotApplicable;
            }
            else
            {
                outcome = await WeaponSwapper.TryEquipOnlyAsync(_bot, candidateWeapon, ct);
                CheckSession(ct);
                // Skipped here just means "no empty slot fits" — fall through to default bag placement.
                if (outcome == WeaponSwapper.Outcome.Skipped) outcome = WeaponSwapper.Outcome.NotApplicable;
            }
            if (outcome == WeaponSwapper.Outcome.Swapped)
            {
                _swappedWeaponIds.Add(candidateWeapon.Id);
                var weaponName = candidateWeapon.LocalizedName();
                var weaponPrice = ItemPriceLookup.GetPrice(candidateWeapon);
                RecordPickup(candidateWeapon, weaponName, weaponPrice, entry.Path);
                // Refresh internal weapon-manager data, then wait for BSG's hands controller and deferred
                // slot observers to settle. IsChangingWeapon catches the animation path; the blind hold
                // covers the rest.
                SyncBotWeaponStateAfterSwap();
                await WaitForHandsControllerSettleAsync(ct);
                CheckSession(ct);
                Log.Debug($"OrbitLootHandler.Transfer({Nick}): post-swap blind hold (2500ms)");
                await Task.Delay(2500, ct);
                CheckSession(ct);
                return true;
            }
            if (outcome == WeaponSwapper.Outcome.Skipped)
                return false;
            // NotApplicable: fall through to default loot path.
        }

        if (!ValidatePickup(entry, out var name, out var price, out var pricePerSlot, out var inventoryController, out bool medicine)) return false;
        if (CurrentTargetKind == LootKind.Corpse && !await ReadyForCorpseTransferAsync(entry.Item, ct)) return false;
        var place = await FindCargoPlaceAsync(entry.Item, inventoryController, ct);
        if (!place.Succeeded) return RecordPlacementFailure(ct);

        Log.Debug($"OrbitLootHandler.Transfer({Nick}): TRY {name} at {entry.Path} (price={price:N0}₽, perSlot={pricePerSlot:N0}₽)");
        var success = await RunTransactionAsync(place, name, ct);
        CheckSession(ct);
        if (success) RecordPickup(entry.Item, name, price, entry.Path, medicine);
        return success;
    }

    /// <summary>
    /// Refresh the bot's weapon-manager weapons list and recompute its combat power rating after a swap.
    /// Intentionally skips FastForwardCurrentState and SetSlotItem — both queue hands-controller animations
    /// and must not run while the bot is still in the loot animation. The animation-side switch is deferred
    /// to <see cref="SyncBotWeaponStateAtSessionEnd"/>.
    /// </summary>
    private void SyncBotWeaponStateAfterSwap()
    {
        try
        {
            if (!HasLiveOwner) return;
            try { _bot.WeaponManager?.Selector?.UpdateWeaponsList(); }
            catch (System.Exception ulEx) { Log.Warning($"OrbitLootHandler.SyncBotWeaponStateAfterSwap({Nick}): UpdateWeaponsList THREW {ulEx.Message}"); }
            try { _bot.AIData?.CalcPower(); }
            catch (System.Exception cpEx) { Log.Warning($"OrbitLootHandler.SyncBotWeaponStateAfterSwap({Nick}): CalcPower THREW {cpEx.Message}"); }
            Log.Debug($"OrbitLootHandler.SyncBotWeaponStateAfterSwap({Nick}): refreshed WeaponManager list + AIData (animation deferred to session end)");
        }
        catch (System.Exception e)
        {
            Log.Warning($"OrbitLootHandler.SyncBotWeaponStateAfterSwap({Nick}) THREW: {e}");
        }
    }

    /// <summary>
    /// Poll the inventory controller's <c>IsChangingWeapon</c> flag until it clears, <paramref name="ct"/> is
    /// cancelled, or the cap is hit. A swap leaves BSG's hands controller mid weapon-draw; firing the next op
    /// during that window is liable to stall the main thread.
    /// </summary>
    private async Task WaitForHandsControllerSettleAsync(CancellationToken ct)
    {
        CheckSession(ct);
        const int maxWaitMs = 10000;
        const int pollIntervalMs = 100;
        var ic = _bot?.GetPlayer?.InventoryController;
        if (ic == null) return;
        var elapsed = 0;
        while (elapsed < maxWaitMs)
        {
            bool changing;
            try { changing = ic.IsChangingWeapon; }
            catch { changing = false; }
            if (!changing)
            {
                if (elapsed > 0)
                    Log.Debug($"OrbitLootHandler.WaitForHandsControllerSettleAsync({Nick}): hands controller idle after {elapsed}ms");
                return;
            }
            await Task.Delay(pollIntervalMs, ct);
            CheckSession(ct);
            elapsed += pollIntervalMs;
        }
        Log.Warning($"OrbitLootHandler.WaitForHandsControllerSettleAsync({Nick}): timed out after {maxWaitMs}ms — proceeding anyway");
    }

    // Reconcile after inventory completion, including cancellation into combat. Never fast-forward
    // the new owner's medical/reload operation or redraw from a cancelled loot continuation.
    private void SyncBotWeaponStateAtSessionEnd()
    {
        if (HasLiveOwner)
#if SPT5
            Orbit.Systems.LootHandsRecovery.Queue(OrbitSingleton<BotRoster>.Instance?.GetAgent(_bot));
#else
            Orbit.Systems.LootHandsRecovery.Queue(Singleton<BotRoster>.Instance?.GetAgent(_bot));
#endif
    }

    private bool IsDescendantOfSwappedWeapon(Item item)
    {
        if (_swappedWeaponIds.Count == 0) return false;
        var addr = item.CurrentAddress;
        while (addr != null)
        {
            var parent = addr.Container?.ParentItem;
            if (parent == null) return false;
            if (_swappedWeaponIds.Contains(parent.Id)) return true;
            addr = parent.CurrentAddress;
        }
        return false;
    }

    // Loose world item path: kneel animation per pickup via the player's managed Pickup state.
    private async Task<bool> PickupLooseAsync(Item item, CancellationToken ct)
    {
        CheckSession(ct);
        var entry = new DrainEntry(item, "");
        if (!ValidatePickup(entry, out var name, out var price, out var pricePerSlot, out var inventoryController, out bool medicine)) return false;
        var player = _bot.GetPlayer;
        // Dormant fast path: the kneel animation callback would never fire on a disabled body — run the
        // transaction directly (identical data op; the world item is consumed by the transaction).
        if (DormantMode)
        {
            await Task.Delay(500, ct); // kneel-time equivalent — the animation can't play on a disabled body
            CheckSession(ct);
            var place = await FindCargoPlaceAsync(item, inventoryController, ct);
            if (!place.Succeeded) return RecordPlacementFailure(ct);
            var taken = await RunTransactionAsync(place, name, ct);
            CheckSession(ct);
            if (taken) RecordPickup(item, name, price, entry.Path, medicine);
            return taken;
        }

        using var body = _bodyGate.Enter(true);
        var pickup = new NativeLootPickup(player);
        try
        {
            while (!pickup.Ready)
            {
                CheckSession(ct);
                pickup.Tick();
                if (!pickup.Ready) await Task.Delay(25, ct);
            }
            CheckSession(ct);

            var place = await FindCargoPlaceAsync(item, inventoryController, ct);
            if (!place.Succeeded) return RecordPlacementFailure(ct);
            Log.Debug($"OrbitLootHandler.Loose({Nick}): TRY {name} (price={price:N0}₽, perSlot={pricePerSlot:N0}₽, kneel done)");
            var success = await RunTransactionAsync(place, name, ct);
            CheckSession(ct);
            if (success) RecordPickup(item, name, price, entry.Path, medicine);
            return success;
        }
        catch (System.OperationCanceledException) { throw; }
        catch (System.Exception e)
        {
            CheckSession(ct);
            Log.Warning($"OrbitLootHandler.Loose({Nick}, {name}): Pickup THREW {e}");
            return false;
        }
        finally
        {
            // Dispose only touches the callback/state owned by this pickup, even
            // when cancellation handed the bot to another task in the meantime.
            try { pickup.Dispose(); } catch { }
        }
    }

    private bool ValidatePickup(DrainEntry entry, out string name, out float price, out float pricePerSlot,
        out InventoryController inventoryController, out bool medicine)
    {
        name = null; price = 0f; pricePerSlot = 0f;
        medicine = false;
        var item = entry.Item;
        inventoryController = _bot.GetPlayer?.InventoryController;
        if (inventoryController == null || item == null)
        {
            Log.Warning($"OrbitLootHandler.Pickup({Nick}): inventoryController={inventoryController != null}, item={item != null} — abort");
            return false;
        }
        if (CurrentTargetKind == LootKind.Corpse) _inspected[item] = null;
        name = item.LocalizedName();
        price = ItemPriceLookup.GetPrice(item);
        pricePerSlot = ItemPriceLookup.GetPricePerSlot(item);
#if SPT5
        if (item?.TryCast<Meds>() is { } med)
#else
        if (item is Meds med)
#endif
        {
            _medicalReserve ??= new MedicalLootReserve();
            string need = _medicalReserve.Needed(inventoryController, med, out medicine);
            if (medicine) Stats.UncollectedMedicines++;
            if (need != null)
            {
                Stats.LastHadBypassItem = true;
                Log.Debug($"OrbitLootHandler.Pickup({Nick}): {name} at {entry.Path} bypasses value gate (medical reserve: {need}, perSlot={pricePerSlot:N0}₽)");
                return true;
            }
        }
        // Currency / frag grenades / dogtags bypass the value gate and the scav random roll.
        if (IsValueGateBypass(item, out var bypassReason))
        {
            Stats.LastHadBypassItem = true;
            Log.Debug($"OrbitLootHandler.Pickup({Nick}): {name} at {entry.Path} bypasses value gate ({bypassReason}, perSlot={pricePerSlot:N0}₽)");
            return true;
        }
        // Phase 4 mag-compat bypass — mags / ammo that fit any weapon the bot will own post-swap are useful
        // even if their cash value is below threshold. See SWAP_PLAN.md for the post-swap caliber rationale.
        if (FitsPostSwapWeapon(item, out var fitReason))
        {
            Stats.LastHadBypassItem = true;
            Log.Debug($"OrbitLootHandler.Pickup({Nick}): {name} at {entry.Path} bypasses value gate ({fitReason}, perSlot={pricePerSlot:N0}₽)");
            return true;
        }
        // Bot scavs use a per-item random roll instead of a value threshold — mirrors vanilla opportunistic
        // looting. PlayerScavs and PMCs continue to the per-archetype gate below.
        if (IsBotScav(_bot))
        {
            var chance = (ServerConfig.Loot.ScavLootChancePct) / 100f;
            var roll = Random.value;
            if (roll < chance)
            {
                Log.Debug($"OrbitLootHandler.Pickup({Nick}): scav KEEP {name} at {entry.Path} (roll {roll:F2} < {chance:F2}, perSlot={pricePerSlot:N0}₽)");
                return true;
            }
            Log.Debug($"OrbitLootHandler.Pickup({Nick}): scav SKIP {name} at {entry.Path} (roll {roll:F2} ≥ {chance:F2}, perSlot={pricePerSlot:N0}₽)");
            return false;
        }
        // PMC / PlayerScav: per-archetype threshold gate. Tracks the highest non-bypass perSlot so the
        // post-loot blacklist can identify which squadmates would also reject this POI.
        var minPrice = GetMinPickupPrice();
        if (pricePerSlot > Stats.LastMaxPerSlotSeen)
            Stats.LastMaxPerSlotSeen = pricePerSlot;
        if (pricePerSlot < minPrice)
        {
            Log.Debug($"OrbitLootHandler.Pickup({Nick}): SKIP {name} at {entry.Path} ({item.Width}x{item.Height}, price={price:N0}₽, perSlot={pricePerSlot:N0}₽ < min={minPrice:N0}₽)");
            return false;
        }
        return true;
    }

    // True for AI scavs (Savage side, excluding PlayerScavs which are routed through the PMC-style threshold
    // path).
    private static bool IsBotScav(BotOwner bot)
    {
#if SPT5
        // SPT 5.0 [2026-12-08]: PMC bots report Side Savage, so the role decides (they rolled dice like scavs).
        return Orbit.Helpers.BotTypeUtils.IsBotScav(bot?.Profile);
#else
        var profile = bot?.Profile;
        if (profile == null) return false;
        if (profile.Side != EPlayerSide.Savage) return false;
        return !profile.WillBeAPlayerScav();
#endif
    }

    internal bool HasSpaceForLooseLoot(LootItem loot)
    {
        if (!HasLiveOwner) return false;
        var inventory = _bot.GetPlayer?.InventoryController;
        if (inventory == null || loot?.Item == null) return false;
        if (RaidLootPlacement.Find(loot.Item, inventory).Succeeded) return true;
        // Check the actual rearrangement at pickup, outside the spatial search.
#if SPT5
        return inventory.Inventory.Equipment.GetSlot(EquipmentSlot.Backpack)?.ContainedItem?.TryCast<CompoundItem>() is { } bag
#else
        return inventory.Inventory.Equipment.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is CompoundItem bag
#endif
            && bag.Grids.Any(g => CouldFit(g, loot.Item));
    }

    private async Task<bool> RunTransactionAsync(OperationResult<IItemOperationResult> place, string name, CancellationToken ct)
    {
        CheckSession(ct);
        EnsureInventoryAvailable(ct);
        var inventoryController = _bot.GetPlayer?.InventoryController;
        if (inventoryController == null || PackNStrapCompat.TakesProtectedItem(place.Value)
            || RaidLootPlacement.GoesIntoSecureSlot(place.Value, inventoryController)) return false;
        try
        {
            CheckSession(ct);
#if SPT5
            var transaction = LootActorGuard.TrackTransaction(_bot, MainThread.Await(inventoryController.TryRunNetworkTransaction(place, null)));
#else
            var transaction = LootActorGuard.TrackTransaction(_bot, inventoryController.TryRunNetworkTransaction(place, null));
#endif
            var result = await LootActorGuard.AwaitTransaction(transaction, ct);
            // The successful pickup can already have destroyed the loose world object.
            // Never mark a replaced/cancelled session or a container transfer as consumed.
            if (OwnsSession(ct) && !ct.IsCancellationRequested && CurrentTargetKind == LootKind.Item)
                _access.CompleteLoosePickup(result.Succeed);
            CheckSession(ct);
            if (!result.Succeed) Log.Warning($"OrbitLootHandler.Pickup({Nick}): TX FAILED on {name} (Error={result.Error})");
            if (!result.Succeed)
            {
                ReportInventoryFailure(ct, false);
                EnsureInventoryAvailable(ct);
            }
            if (!result.Succeed && result.Error == "Can not execute")
                Log.Warning($"OrbitLootHandler.Pickup({Nick}): refusal detail: {WeaponSwapper.DescribeRefusal(_bot, place.Value)}");
            return result.Succeed;
        }
        catch (LootInventoryBusyException) { throw; }
        catch (System.OperationCanceledException) { throw; }
        catch (System.Exception e)
        {
            CheckSession(ct);
            ReportInventoryFailure(ct, false);
            Log.Warning($"OrbitLootHandler.Pickup({Nick}, {name}): tx THREW {e}");
            return false;
        }
    }

    // Equipped gear replaces an existing item. The inventory refresh accounts for
    // the net value, while the session still needs a successful transfer result.
    private void RecordEquipmentTransfer(CancellationToken ct)
    {
        CheckSession(ct);
        Stats.LastItemsTaken = true;
        BumpLootActivity();
    }

    private void RecordPickup(Item item, string name, float price, string path, bool medicine = false)
    {
        if (medicine) Stats.UncollectedMedicines--;
        Stats.InventoryValue += price;
        Stats.TotalGained = Stats.InventoryValue - Stats.SpawnValue;
        Stats.LastItemsTaken = true;
        BumpLootActivity();
        if (item != null) _lootedItemIds.Add(item.Id);
        var pathSuffix = string.IsNullOrEmpty(path) ? "" : $" at {path}";
        Log.Debug($"OrbitLootHandler.Pickup({Nick}): ✓ PICKED {name}{pathSuffix} ({price:N0}₽), invValue={Stats.InventoryValue:N0}₽, gained={Stats.TotalGained:N0}₽");
    }

    // Recursive drain enumeration. Containers with grid contents (wallets, rigs, backpacks, pockets) emit
    // children before the wrapper so loose contents are extracted before the wrapper itself is moved. Slot
    // chains (weapon + mods, armor + plates) emit root-first. Non-RaidModdable weapon mods are skipped — they
    // can't be detached in raid.
    private static async Task EnumerateItemsForDrainAsync(Item item, string parentPath, List<DrainEntry> output, CancellationToken ct)
    {
        await LootWorkBudget.Checkpoint(ct);
        if (item == null) return;
#if SPT5
        if (item?.TryCast<Mod>() is { } mod && !mod.RaidModdable)
#else
        if (item is Mod mod && !mod.RaidModdable)
#endif
        {
            Log.Debug($"  drop non-RaidModdable mod {item.LocalizedName()} at {parentPath} (not detachable in-raid)");
            return;
        }

        List<Item> children;
        using (TransitionPerformance.Measure(TransitionPhase.LootPrepare)) children = CollectImmediateChildren(item);
#if SPT5
        var hasGridContents = item?.TryCast<CompoundItem>() is { } ci
#else
        var hasGridContents = item is CompoundItem ci
#endif
                              && ci.Grids != null
                              && ci.Grids.Length > 0
                              && ci.Grids.Any(g => g.Items != null && g.Items.Any());
        var nextPath = string.IsNullOrEmpty(parentPath) ? item.LocalizedName() : $"{parentPath}/{item.LocalizedName()}";

        if (hasGridContents)
        {
            foreach (var child in children)
                await EnumerateItemsForDrainAsync(child, nextPath, output, ct);
            output.Add(new DrainEntry(item, parentPath));
        }
        else
        {
            output.Add(new DrainEntry(item, parentPath));
            foreach (var child in children)
                await EnumerateItemsForDrainAsync(child, nextPath, output, ct);
        }
    }

    private static List<Item> CollectImmediateChildren(Item item)
    {
        var list = new List<Item>();
#if SPT5
        if (item?.TryCast<CompoundItem>() is { } compound)
#else
        if (item is CompoundItem compound)
#endif
        {
            if (compound.Slots != null)
                foreach (var slot in compound.Slots)
#if SPT5
                    // SPT 5.0 [2026-12-08]: a locked slot's item never comes out (soft armour inserts): the move
                    // failed and counted as "no room" (Customs: an Aramid insert with 34 cells free).
                    if (slot?.ContainedItem != null && !slot.Locked) list.Add(slot.ContainedItem);
#else
                    if (slot?.ContainedItem != null) list.Add(slot.ContainedItem);
#endif
            if (compound.Grids != null)
                foreach (var grid in compound.Grids)
                    if (grid?.Items != null)
                        foreach (var child in grid.Items)
                            if (child != null) list.Add(child);
        }
        return list;
    }

    // Items that always get picked regardless of per-slot value or scav roll: currency stacks, frag grenades
    // (tactical), and dogtags (quest hand-ins). Smokes / flashes / gas grenades stay on the normal gate.
    private static bool IsValueGateBypass(Item item, out string reason)
    {
#if SPT5
        if (item?.TryCast<Money>() != null) { reason = "currency"; return true; }
        if (item?.TryCast<ThrowWeap>() is { } throwable && throwable.ThrowType == ThrowWeapType.frag_grenade)
#else
        if (item is Money) { reason = "currency"; return true; }
        if (item is ThrowWeap throwable && throwable.ThrowType == ThrowWeapType.frag_grenade)
#endif
        {
            reason = "frag grenade";
            return true;
        }
        if (item.GetItemComponent<DogtagComponent>() != null)
        {
            reason = "dogtag";
            return true;
        }
        reason = null;
        return false;
    }

    /// <summary>
    /// Phase 4 mag-compat bypass. Mags and loose ammo whose caliber matches ANY weapon in
    /// <see cref="_postSwapWeapons"/> (the post-session loadout) bypass the value gate — they're useful
    /// even when below the per-archetype price threshold. Empty post-swap set falls through to the default
    /// value gate, so this is a no-op for non-corpse / non-container drains that haven't run the resolver.
    /// </summary>
    private bool FitsPostSwapWeapon(Item item, out string reason)
    {
        reason = null;
        if (_postSwapWeapons.Count == 0) return false;
        switch (item)
        {
            case Magazine mag:
                foreach (var w in _postSwapWeapons)
                {
                    var slot = w.GetMagazineSlot();
                    if (slot == null) continue;
                    try
                    {
                        if (MagazineCompatibility.Fits(w, mag))
                        {
                            reason = $"mag fits {w.LocalizedName()}";
                            return true;
                        }
                    }
                    catch { /* BSG can throw on filter probe — treat as no-fit */ }
                }
                return false;
            case Ammo ammo:
                foreach (var w in _postSwapWeapons)
                {
                    if (string.Equals(ammo.Caliber, w.AmmoCaliber, System.StringComparison.OrdinalIgnoreCase))
                    {
                        reason = $"ammo caliber matches {w.LocalizedName()}";
                        return true;
                    }
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Build <see cref="_postSwapWeapons"/> for the current session: walk the bot's slots, drop weapons
    /// that will be displaced by phase 4 swaps, add the phase 2 weapon winners (corpse) or empty-slot
    /// equips (container). Called once per session, before phase 1 drain runs.
    /// </summary>
    private async Task ResolvePostSwapWeaponsAsync(List<(string sourcePath, Weapon weapon)> corpseWeapons,
                                        List<(Weapon weapon, string path)> containerWeapons, CancellationToken ct)
    {
        CheckSession(ct);
        _postSwapWeapons.Clear();
        var displaced = new HashSet<string>();
        if (corpseWeapons != null)
        {
            foreach (var (_, w) in corpseWeapons)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
                WeaponSwapper.WouldSwapResult verdict;
                using (TransitionPerformance.Measure(TransitionPhase.LootEvaluate))
                    verdict = WeaponSwapper.WouldSwap(_bot, w, _currentSourceRoot, _lootedItemIds, DormantMode);
                if (!verdict.WouldSwap) continue;
                _postSwapWeapons.Add(w);
                if (verdict.DisplacedWeapon != null) displaced.Add(verdict.DisplacedWeapon.Id);
            }
        }
        if (containerWeapons != null)
        {
            foreach (var (w, _) in containerWeapons)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
                if (CanEquipWeaponIntoEmptySlot(w)) _postSwapWeapons.Add(w);
            }
        }
        var equipment = _bot?.GetPlayer?.Inventory?.Equipment;
        if (equipment != null)
        {
            foreach (var slotKind in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
            {
#if SPT5
                if (equipment.GetSlot(slotKind)?.ContainedItem?.TryCast<Weapon>() is { } w
#else
                if (equipment.GetSlot(slotKind)?.ContainedItem is Weapon w
#endif
                    && !displaced.Contains(w.Id)
                    && !_postSwapWeapons.Contains(w))
                {
                    _postSwapWeapons.Add(w);
                }
            }
        }
        Log.Debug($"OrbitLootHandler.ResolvePostSwapWeapons({Nick}): {_postSwapWeapons.Count} post-swap weapon(s) — [{string.Join(", ", _postSwapWeapons.ConvertAll(w => $"{w.LocalizedName()}({w.AmmoCaliber})"))}]");
    }

    // Compact "bp=X/Y free, vest=…, pockets=…" summary used in no-slot logs.
    private static string DescribeFreeSpace(InventoryController inventoryController)
    {
        var equipment = inventoryController?.Inventory?.Equipment;
        if (equipment == null) return "equipment=null";
        var sb = new StringBuilder();
        AppendSlotFreeSpace(equipment, EquipmentSlot.Backpack, "bp", sb);
        AppendSlotFreeSpace(equipment, EquipmentSlot.TacticalVest, "vest", sb);
        AppendSlotFreeSpace(equipment, EquipmentSlot.Pockets, "pockets", sb);
        return sb.Length == 0 ? "no grids" : sb.ToString();
    }

    private static void AppendSlotFreeSpace(InventoryEquipment equipment, EquipmentSlot slotKind, string label, StringBuilder sb)
    {
        var slot = equipment.GetSlot(slotKind);
        var root = slot?.ContainedItem;
#if SPT5
        if (root?.TryCast<CompoundItem>() is not { } compound || compound.Grids == null || compound.Grids.Length == 0)
#else
        if (root is not CompoundItem compound || compound.Grids == null || compound.Grids.Length == 0)
#endif
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append($"{label}=none");
            return;
        }
        var totalCells = 0;
        var usedCells = 0;
        foreach (var grid in compound.Grids)
        {
            if (grid == null) continue;
            totalCells += grid.GridWidth * grid.GridHeight;
            if (grid.Items != null)
                foreach (var i in grid.Items)
                    if (i != null) usedCells += i.Width * i.Height;
        }
        var free = totalCells - usedCells;
        if (sb.Length > 0) sb.Append(", ");
        sb.Append($"{label}={free}/{totalCells} free");
    }

    /// <summary>One drain unit: the item to pick and its breadcrumb path for logs.</summary>
    public readonly struct DrainEntry
    {
        public readonly Item Item;
        public readonly string Path;
        public DrainEntry(Item item, string path) { Item = item; Path = path ?? ""; }
    }
}
