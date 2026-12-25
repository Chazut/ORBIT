#if SPT5
using System.Collections.Generic;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Orbit.Helpers;

// SPT 5.0 port: the game's collection parameters are IL2CPP interfaces. These copy managed sequences into
// IL2CPP lists (and back) so the 4.1 call sites keep their shape.
internal static class Il2Cpp
{
    // An IL2CPP IEnumerable<T> holding the items (4.1: a T[] or List<T> passed straight in).
    internal static Il2CppSystem.Collections.Generic.IEnumerable<T> Enumerable<T>(IEnumerable<T> items)
    {
        var list = new Il2CppSystem.Collections.Generic.List<T>();
        if (items != null)
        {
            foreach (var item in items) list.Add(item);
        }
        return list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<T>>();
    }

    // An IL2CPP IEnumerable<CompoundItem> from items of a derived type (4.1: array covariance).
    internal static Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem> Compounds<T>(IEnumerable<T> items) where T : CompoundItem
    {
        var list = new Il2CppSystem.Collections.Generic.List<CompoundItem>();
        if (items != null)
        {
            foreach (var item in items) list.Add(item);
        }
        return list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem>>();
    }

    // An IL2CPP IEnumerable as a C# one. Its generic enumerator has Current, but MoveNext sits on the
    // non-generic one.
    internal static IEnumerable<T> Items<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source) where T : Il2CppObjectBase
    {
        if (source == null) yield break;
        var enumerator = source.GetEnumerator();
        var plain = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (plain.MoveNext()) yield return enumerator.Current;
    }

    // InventoryController.GetAcceptableItemsNonAlloc fills only IL2CPP lists; copy into the managed list.
    // Appends, like EFT (callers clear first).
    internal static void AcceptableItems<T>(InventoryController controller, Il2CppStructArray<EquipmentSlot> slots, IList<T> into) where T : Item
    {
        var native = NativeItems<T>.List;
        native.Clear();
        try
        {
            controller.GetAcceptableItemsNonAlloc<T>(slots, native.Cast<Il2CppSystem.Collections.Generic.IList<T>>(), null, null);
            for (int i = 0; i < native.Count; i++) into.Add(native[i]);
        }
        finally
        {
            native.Clear();
        }
    }

    private static class NativeItems<T> where T : Item
    {
        internal static readonly Il2CppSystem.Collections.Generic.List<T> List = new();
    }

    // Component.GetComponentsInChildren(bool, List<T>) wants an IL2CPP list; fill the managed scratch list.
    internal static void ComponentsInChildren<T>(UnityEngine.Component root, bool includeInactive, List<T> into) where T : UnityEngine.Component
    {
        into.Clear();
        var found = root.GetComponentsInChildren<T>(includeInactive);
        if (found == null) return;
        foreach (var c in found) into.Add(c);
    }

    // StandartBotBrain.LastDecision is an IL2CPP Nullable on 5.0 (4.1: BotLogicDecision?).
    internal static BotLogicDecision? Decision(EFT.BotOwner bot)
    {
        var last = bot?.Brain?.LastDecision;
        return last != null && last.HasValue ? last.Value : null;
    }

    // An empty IL2CPP Nullable (4.1: null) for patched methods that return one.
    internal static Il2CppSystem.Nullable<T> None<T>() where T : new() => new Il2CppSystem.Nullable<T>();

    // 4.1's GameWorld.GetAlivePlayerBridgeByProfileID is gone: find the player, then its bridge by raid id.
    internal static EFT.IObserverToPlayerBridge AliveBridge(EFT.GameWorld world, string profileId)
    {
        if (world == null || string.IsNullOrEmpty(profileId)) return null;
        var player = world.GetAlivePlayerByProfileID(profileId);
        return player == null ? null : world.GetAlivePlayerBridgeByRaidID(player.PlayerId);
    }

    // 4.1's BotsGroup.IsPlayerEnemy(player) rolled the group's hostility rules for one player. In 1.3.5 the
    // group's BotGroupHostility evaluates every player itself and keeps the outcome: the Enemies, Warns,
    // Neutrals and Allies collections and LastHostilityStatus (by raid id). Read what the game decided.
    // null: the game has not judged this player yet.
    internal static bool? GroupHostile(BotsGroup group, EFT.IPlayer player)
    {
        var hostility = group?.BotGroupHostility;
        if (hostility == null || player == null) return null;
        if (hostility.Enemies?.ContainsKey(player) == true) return true;
        if (hostility.Allies?.ContainsKey(player) == true || hostility.Neutrals?.ContainsKey(player) == true
            || hostility.Warns?.ContainsKey(player) == true) return false;
        var last = hostility.LastHostilityStatus;
        if (last != null && last.TryGetValue(player.Id, out var status))
        {
            if (status == BotHostilityStatus.Enemy) return true;
            if (status is BotHostilityStatus.Ally or BotHostilityStatus.Neutral or BotHostilityStatus.Warn) return false;
        }
        return null;
    }

    // 4.1's BotsGroup.Member(i) returned _members[i]; on 5.0 it returns the IBotOwner interface.
    internal static EFT.BotOwner Member(BotsGroup group, int i)
    {
        var members = group?._members;
        return members == null || i < 0 || i >= members.Count ? null : members[i];
    }
}
#endif
