using Comfort.Common;
using EFT.InventoryLogic;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Looting;

var first = new Agent(1, 10000);
var low = new Agent(2, 5000);
var high = new Agent(3, 10000);
var full = new Agent(4, 5000);
var dead = new Agent(5, 5000);
full.Bot.GetPlayer.InventoryController.Full = true;
dead.Bot.IsDead = true;
var squad = new Squad();
squad.Members.AddRange([first, low, high, full, dead]);
foreach (var agent in squad.Members) agent.Squad = squad;
Singleton<BotRoster>.Instance = new BotRoster(first);
var corpse = new Item { Owner = new object() };
var bandage = new Meds { Owner = corpse.Owner, Price = 2049 };
var cheap = new Item { Owner = corpse.Owner, Price = 5000 };
var taken = new Item { Owner = new object(), Price = 120000 };
int count = 0;
async Task Expect(Item item, int[] expected, EquipmentSlot? slot = null)
{
    var h = new OrbitLootHandler();
    await h.Run(corpse, item, slot);
    var actual = squad.Members.Where(h.HasCorpseRemainderFor).Select(a => a.Id);
    if (!h.ReviewedCorpse || !actual.SequenceEqual(expected))
        throw new Exception($"Review {count + 1} expected {string.Join(',',expected)}, got {string.Join(',',actual)}");
    count++;
}

await Expect(taken, []);
await Expect(cheap, [2]);
await Expect(bandage, []);
high.Bot.GetPlayer.InventoryController.NeedsMedicine = true;
await Expect(bandage, [3]);
await Expect(new Item { Owner = corpse.Owner, Price = 10000 }, [2,3]);
await Expect(new Item { Owner = corpse.Owner, Bypass = true }, [2,3]);
await Expect(new Item { Owner = corpse.Owner, Price = 20000, CurrentAddress = null }, []);
await Expect(new Item { Owner = corpse.Owner, Price = 100000 }, [], EquipmentSlot.Backpack);
low.Bot.Upgrade = true;
await Expect(new Item { Owner = corpse.Owner }, [2], EquipmentSlot.Backpack);
await Expect(new Weapon { Owner = corpse.Owner }, [2]);
var handler = new OrbitLootHandler();
try
{
    await handler.Run(corpse, cheap, null, new CancellationToken(true));
    throw new Exception("Stale review was not cancelled");
}
catch (OperationCanceledException) when (!handler.ReviewedCorpse) { count++; }
await handler.Run(new Item(), cheap, null);
if (handler.ReviewedCorpse) throw new Exception("Lost owner should keep the old fallback");
Console.WriteLine($"{count + 1} corpse remainder checks passed.");

namespace Orbit.Looting
{
    public partial class OrbitLootHandler
    {
        private readonly Bot _bot = new();
        private MedicalLootReserve _medicalReserve;
        private Item _currentSourceRoot;
        internal async Task Run(Item root, Item item, EquipmentSlot? slot, CancellationToken ct = default)
        {
            _currentSourceRoot = root;
            _inspected[item] = slot;
            await ReviewCorpseRemainder(ct);
        }
        private bool IsBotScav(Bot bot) => false;
        private void CheckSession(CancellationToken ct) => ct.ThrowIfCancellationRequested();
        private bool IsValueGateBypass(Item item, out string reason) { reason = null; return item.Bypass; }
    }
}
