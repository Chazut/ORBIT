using Comfort.Common;
using EFT;
using EFT.InventoryLogic;

namespace Orbit.Looting;

public static class ItemPriceLookup
{
    private static readonly System.Collections.Generic.Dictionary<string, float> Prices = new();
    private static object _source;
    internal static void Reset() { Prices.Clear(); _source = null; }

    public static float GetPrice(Item item)
    {
        if (item?.Template == null) return 0f;
        // Normal clients: read EFT's handbook directly (unchanged). On a FIKA headless client this Instance
        // is never created (issue #5), so fall back to the server-fetched price cache populated at init.
        var handbook = Singleton<EFT.HandBook.Handbook>.Instance;
#if SPT5
        if (!Orbit.Helpers.Same.Ref(_source, handbook)) { Prices.Clear(); _source = handbook; }
#else
        if (!ReferenceEquals(_source, handbook)) { Prices.Clear(); _source = handbook; }
#endif
        // MongoID is a value type. Comparing it with null converts null to MongoID and throws.
        string id = item.Template._id;
        if (string.IsNullOrEmpty(id)) return 0f;
        if (Prices.TryGetValue(id, out var cached)) return cached;
#if SPT5
        // SPT 5.0 port: items with no handbook node (equipment root, pockets, special containers) make the native
        // GetBasePrice log "node for item id: <id> is null" [game]. The server handbook cache holds the same items,
        // so an id it lacks is priced 0 without asking the game.
        if (HandbookPriceCache.Loaded && !HandbookPriceCache.TryGet(id, out _)) return Prices[id] = 0f;
#endif
        if (handbook != null)
        {
            try
            {
                if (handbook.StructuredItems[id]?.Data is { } data) return Prices[id] = (float)data.Price;
            }
            catch { /* fall through to the cache */ }
        }
        if (HandbookPriceCache.TryGet(id, out var price)) return Prices[id] = price;
        return 0f;
    }

    /// <summary>
    /// SPT 5.0 [2026-12-08]: what an item is worth to pick up, per cell: the whole stack and everything inside or
    /// attached to it (the rounds in an ammo box, every round of a loose ammo stack, the mods on a weapon). The
    /// 4.1 lookup priced the template alone, so a 120-round ammo box counted as an empty box (500 roubles a cell)
    /// and a 60-round stack as one round, and bots left both as junk.
    /// </summary>
    public static float GetPricePerSlot(Item item)
    {
#if SPT5
        var price = item == null ? 0f : GetContentsPrice(item);
#else
        var price = GetPrice(item);
#endif
        if (price <= 0f || item == null) return 0f;
        var slots = item.Width * item.Height;
        if (slots <= 0) slots = 1;
        return price / slots;
#if SPT5
    }

    /// <summary>The item, every stacked unit and everything inside or attached to it (GetAllItems includes the item).</summary>
    public static float GetContentsPrice(Item item)
    {
        double value = 0;
        foreach (var part in item.GetAllItems())
            if (part != null) value += GetPrice(part) * (double)System.Math.Max(1, part.StackObjectsCount);
        return (float)value;
#endif
    }

    public static float SumInventoryWorth(BotOwner bot)
    {
        var equipment = bot?.GetPlayer?.Profile?.Inventory?.Equipment;
        if (equipment == null) return 0f;
        var sum = 0f;
        foreach (var item in equipment.GetAllItems())
        {
            sum += GetPrice(item);
        }
        return sum;
    }
}
