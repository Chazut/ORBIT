from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = Path(__file__).resolve().parent
baseline = '--baseline' in sys.argv

def read(path):
    if baseline:
        return subprocess.check_output(['git', 'show', 'HEAD:' + path], cwd=root).decode('utf-8-sig')
    return (root / path).read_text(encoding='utf-8-sig')

def method(source, signature):
    start = source.index(signature)
    opening = source.index('{', start)
    depth, end = 1, opening + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]

handler = read('Orbit/Looting/OrbitLootHandler.cs')
swapper = read('Orbit/Looting/WeaponSwap/WeaponSwapper.cs')
progress = (method(handler, '    internal void ReportInventoryProgress(')
            if 'internal void ReportInventoryProgress(' in handler else '')
watchdog = method(handler, '    private void Update()')
failure = method(handler, '    internal void ReportInventoryFailure(') if 'internal void ReportInventoryFailure(' in handler else ''
stop = method(handler, '    public void StopLooting()')
bump = next(line for line in handler.splitlines() if 'private void BumpLootActivity()' in line)
timeout = next(line for line in handler.splitlines() if 'private const float LootSessionInactivityTimeoutSeconds' in line)
transaction = method(swapper, '    internal static async Task<bool> RunGuardedTransactionAsync<T>(')
# Only replace the real 2.5-second settle delay with a virtual clock advance. The transaction
# race, completion notification and the handler watchdog are compiled from production source.
assert transaction.count('await Task.Delay(PostTransactionSettleMs, ct);') == 1
transaction = transaction.replace('await Task.Delay(PostTransactionSettleMs, ct);',
                                  'await TestClock.SettleAsync(PostTransactionSettleMs, ct);')
constants = '\n'.join(line for line in swapper.splitlines() if any(
    name in line for name in ['const int NetworkTransactionTimeoutMs', 'const int PostTransactionSettleMs']))
(out / 'Production.Generated.cs').write_text('''using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
#if SPT5
using Orbit.Helpers;
using IResult = Orbit.Looting.WeaponSwap.NetworkResult;
#endif
namespace Orbit.Looting {
public partial class OrbitLootHandler {
''' + timeout + '\n' + bump + '\n' + progress + '\n' + watchdog + '\n' + stop + '\n' + failure + '''
}
}
namespace Orbit.Looting.WeaponSwap {
public partial class WeaponSwapper {
''' + constants + '\n' + transaction + '\n}\n}\n', encoding='utf-8')
print('Prepared real watchdog and guarded inventory transaction:', 'HEAD baseline' if baseline else 'working tree')
