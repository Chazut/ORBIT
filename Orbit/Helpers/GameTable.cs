#if SPT5
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime.InteropTypes;

namespace Orbit.Helpers;

// SPT 5.0: stands in for ConditionalWeakTable where the key is a game object. A ConditionalWeakTable keys by wrapper
// identity, and one native object can get a new C# wrapper (see Same.cs), so the entry and the state on it would be
// lost. This table keys by native pointer and holds the key, which keeps the native object (and its address) alive,
// so a freed address can't be reused by a new object that would inherit stale state. Every table is emptied at raid
// end (GameTables.ClearAll from Lifecycle), so nothing is held across raids.
internal sealed class GameTable<TKey, TValue>
    where TKey : class
    where TValue : class
{
    private readonly Dictionary<object, TValue> _entries = new(GameKeyComparer.Instance);

    internal GameTable() => GameTables.Register(Clear);

    internal bool TryGetValue(TKey key, out TValue value) => _entries.TryGetValue(key, out value);

    internal void Add(TKey key, TValue value) => _entries.Add(key, value);

    internal void Set(TKey key, TValue value) => _entries[key] = value;

    internal int Count => _entries.Count;

    internal bool Remove(TKey key) => _entries.Remove(key);

    internal void Clear() => _entries.Clear();

    internal TValue GetValue(TKey key, Func<TKey, TValue> create)
    {
        if (!_entries.TryGetValue(key, out var value))
        {
            value = create(key);
            _entries[key] = value;
        }
        return value;
    }

    internal TValue GetOrCreateValue(TKey key) => GetValue(key, static _ => Activator.CreateInstance<TValue>());
}

internal sealed class GameKeyComparer : IEqualityComparer<object>
{
    internal static readonly GameKeyComparer Instance = new();

    public new bool Equals(object a, object b) => Same.Ref(a, b);

    public int GetHashCode(object o) =>
        o is Il2CppObjectBase g ? g.Pointer.GetHashCode() : RuntimeHelpers.GetHashCode(o);
}

internal static class GameTables
{
    private static readonly List<Action> Clears = new();

    internal static void Register(Action clear)
    {
        lock (Clears) Clears.Add(clear);
    }

    internal static void ClearAll()
    {
        lock (Clears)
            foreach (var clear in Clears)
                clear();
    }
}
#endif
