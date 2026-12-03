from pathlib import Path

root = Path(__file__).resolve().parents[2]
# Compile the actual pre-transfer corpse queue and recursive traversal with inventory doubles.
# Extraction avoids changing production visibility merely to make its private helpers testable.
code = (root / 'Orbit/Looting/OrbitLootHandler.cs').read_text(encoding='utf-8-sig')
def block(signature):
    start = code.index(signature)
    brace = code.index('{', start)
    depth = 1
    i = brace + 1
    while depth:
        depth += (code[i] == '{') - (code[i] == '}')
        i += 1
    return code[start:i]

folder = Path(__file__).resolve().parent
arrays = code[code.index('    private static readonly EquipmentSlot[] CorpseLootableSlotsPmc'):code.index('    private BotOwner _bot;')]
queue = code[code.index('        var isPmc = corpse.Side'):code.index('        queue.Sort((a, b) => a.revealMs')]
helpers = '\n'.join(block(s) for s in ['private static async Task EnumerateItemsForDrainAsync(', 'private static List<Item> CollectImmediateChildren(', 'private static bool IsDescendantOfWeaponSet(', 'public readonly struct DrainEntry'])
(folder / 'Queue.Generated.cs').write_text('''using EFT.InventoryLogic;
using Orbit.Helpers;
using Random=UnityEngine.Random;
namespace Orbit.Looting;
public class QueueBuilder {
 const int InstantGrabDelayMs=800, InitialSearchMs=1500, PerItemRevealMs=400, MaxRevealCapMs=8000;
 static void CheckSession(CancellationToken token) => token.ThrowIfCancellationRequested();
 Item _currentSourceRoot; string Nick="tester";
 static HashSet<string> _cycleWarningSeen=new();
''' + arrays + '''
 public async Task<(List<(int revealMs, EquipmentSlot slot, DrainEntry entry)> queue,List<(string path, Weapon weapon)> weapons)> Build(Corpse corpse) {
 var ct=CancellationToken.None;
 var inventoryEquipment=corpse.Item;
''' + queue + '\nreturn(queue,corpseWeapons);\n}\n' + helpers + '\n}\n', encoding='utf-8')
