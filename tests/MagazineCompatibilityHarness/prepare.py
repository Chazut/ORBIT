from pathlib import Path
root=Path(__file__).resolve().parent
source=(root/'../../Orbit/Looting/OrbitLootHandler.cs').read_text(encoding='utf-8')
start=source.index('    private bool FitsPostSwapWeapon(')
end=source.index('\n    ///',start)
(root/'obj').mkdir(exist_ok=True)
(root/'obj/Loot.Generated.cs').write_text('using EFT.InventoryLogic; using Orbit.Looting.WeaponSwap; partial class LootProbe {\n'+source[start:end]+'\n}',encoding='utf-8')

reserve = (root/'../../Orbit/Looting/WeaponSwap/MagazineReserve.cs').read_text(encoding='utf-8')
start = reserve.index('    internal static List<Item> WantedItems(')
end = reserve.index('\n    ///',start)
essentials = (root/'../../Orbit/Looting/WeaponSwap/MagazineReserve.Essentials.cs').read_text(encoding='utf-8')
helpers = essentials[essentials.index('    private static bool SameCaliber('):essentials.rindex('}')]
# The portable runner resolves #if SPT5 before extraction. Standalone runs keep both branches.
item_tests = reserve.index('\n', reserve.index('    #region Item tests'))
helpers += reserve[item_tests:reserve.index('    #endregion',item_tests)]
(root/'obj/Reserve.Generated.cs').write_text('using EFT.InventoryLogic; namespace Orbit.Looting.WeaponSwap; internal static class ReserveProbe { const int DefaultReserveRounds=30, MaxReserveRoundStacks=2;\n'+reserve[start:end]+helpers+'\n}',encoding='utf-8')
