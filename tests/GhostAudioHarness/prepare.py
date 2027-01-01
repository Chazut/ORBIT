from pathlib import Path


def extract(source, marker):
    start = source.index(marker)
    end = source.index('{', start) + 1
    depth = 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]


root = Path(__file__).resolve().parents[2]
host = (root / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8')
helper = (root / 'Orbit/Helpers/Il2Cpp.cs').read_text(encoding='utf-8')
parts = [
    'using Random=UnityEngine.Random; using System.Collections.Generic; using UnityEngine; using Orbit.Helpers; using Comfort.Common;',
    'namespace Orbit.Systems { public partial class DormancySystem {',
    extract(host, 'private struct PendingShot'),
    extract(host, 'private void QueueShooterShots('),
    extract(host, 'private void PumpGhostFightShots()'),
    extract(host, 'private WeaponSoundPlayer WeaponSoundFromProfile('),
    '}}',
    '#if SPT5',
    'namespace Orbit.Helpers { internal static class Il2Cpp {',
    extract(helper, 'internal static EFT.IObserverToPlayerBridge AliveBridge('),
    '}}',
    '#endif',
]
Path(__file__).with_name('Host.Generated.cs').write_text('\n'.join(parts) + '\n', encoding='utf-8')
