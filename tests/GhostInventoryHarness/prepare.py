from pathlib import Path
root = Path(__file__).resolve().parents[2]
def method(path, signature):
    s = (root / path).read_text(encoding='utf-8-sig')
    start = s.index(signature)
    opening = s.index('{', start)
    depth, end = 1, opening + 1
    while depth:
        depth += (s[end] == '{') - (s[end] == '}')
        end += 1
    return s[start:end]
body = '\n'.join(method(path, sig) for path, sig in [
    ('Orbit/Looting/OrbitLootHandler.Inventory.cs', '    internal void CheckInventoryForSession('),
    ('Orbit/Looting/OrbitLootHandler.Inventory.cs', '    private string InventoryBusyReason('),
    ('Orbit/Looting/OrbitLootHandler.Inventory.cs', '    internal void EnsureInventoryAvailable('),
    ('Orbit/Looting/OrbitLootHandler.cs', '    internal void ReportInventoryFailure('),
])
Path(__file__).with_name('Inventory.Generated.cs').write_text('using Orbit.Helpers; namespace Orbit.Looting; public partial class OrbitLootHandler {\n' + body + '\n}', encoding='utf-8')
