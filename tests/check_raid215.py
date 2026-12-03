from pathlib import Path
import importlib.util
import sys

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / 'dashboard'))
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)
samples = {
    'Rush: route estimate': 'RUSH ROUTE: Squad(id: 1) kind=Boss site=Sanatorium cost=558.1m source=partial path estimate origin=(0,0,0)',
    'Rush: sector selected': 'RUSH SELECT: Squad(id: 1) kind=Boss site=Sanatorium cost=558.1m source=partial path estimate origin=(0,0,0)',
    'Loot: Pack n Strap belt searched': 'BELT LOOT: bot corpse=dead entries=4',
    'Ambush: airdrop decision': 'AIRDROP DECISION: Squad(id: 2) source=release reason=roll rejected leader=Skulltag members=4 style=Aggressive chance=0.250 roll=0.803 distance=161.0m radius=500m target=(0,0,0)',
}
for label, message in samples.items():
    result = {v['name']: v for v in parser.process_raid([('Info', 1, message)])['validations.json']}
    assert result[label]['status'] == 'green', label
empty = {v['name']: v for v in parser.process_raid([])['validations.json']}
assert all(empty[label]['status'] == 'grey' for label in samples)
print('PASS 8 raid215 dashboard checks')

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

folder = root / 'tests/BeltHarness'
folder.mkdir(exist_ok=True)
(folder / 'BeltHarness.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup><ItemGroup><Compile Include="../../Orbit/Looting/PackNStrapCompat.cs" /><Compile Include="../../Orbit/Looting/LootWorkBudget.cs" /></ItemGroup></Project>''')
arrays = code[code.index('    private static readonly EquipmentSlot[] CorpseLootableSlotsPmc'):code.index('    private BotOwner _bot;')]
queue = code[code.index('        var isPmc = corpse.Side'):code.index('        queue.Sort((a, b) => a.revealMs')]
helpers = '\n'.join(block(s) for s in ['private static async Task EnumerateItemsForDrainAsync(', 'private static List<Item> CollectImmediateChildren(', 'private static bool IsDescendantOfWeaponSet(', 'public readonly struct DrainEntry'])
(folder / 'Queue.cs').write_text('''using EFT.InventoryLogic;
using Orbit.Helpers;
using Random=UnityEngine.Random;
namespace Orbit.Looting;
public class QueueBuilder {
 const int InstantGrabDelayMs=800, InitialSearchMs=1500, PerItemRevealMs=400, MaxRevealCapMs=8000;
 Item _currentSourceRoot; string Nick="tester";
 static HashSet<string> _cycleWarningSeen=new();
''' + arrays + '''
 public async Task<(List<(int revealMs, EquipmentSlot slot, DrainEntry entry)> queue,List<(string path, Weapon weapon)> weapons)> Build(Corpse corpse) {
 var ct=CancellationToken.None;
 var inventoryEquipment=corpse.Item;
''' + queue + '\nreturn(queue,corpseWeapons);\n}\n' + helpers + '\n}\n', encoding='utf-8')
