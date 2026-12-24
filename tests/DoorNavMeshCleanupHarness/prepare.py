from pathlib import Path

work = Path(__file__).resolve().parent
source = (work.parent.parent / 'Orbit/Patches/Lifecycle.cs').read_text(encoding='utf-8-sig')
start = source.index('public class OrbitDisposePatch')
(work / 'Dispose.Generated.cs').write_text('''using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit.Core;
using Orbit.Helpers;
using Orbit.Navigation;
using SPT.Reflection.Patching;
namespace Orbit.Patches;
''' + source[start:], encoding='utf-8')
