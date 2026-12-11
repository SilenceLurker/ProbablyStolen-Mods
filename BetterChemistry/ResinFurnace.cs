using System.Linq;
using HarmonyLib;

namespace BetterChemistry
{
    [HarmonyPatch(typeof(MachineFurnace), nameof(MachineFurnace.Furnace))]
    internal static class ResinFurnace
    {
        private const int BeadsPerIngot = 3;

        private static void Postfix(GameItem __result)
        {
            GameItem furnace = __result;
            GameSlotInventory battery = MachineHelper.GetBatterySlot(furnace);
            if (battery == null || !(MachineHelper.GetBodyStorage(furnace, 1) is GameInventory modules) ||
                !(MachineHelper.GetBodyStorage(furnace, 2) is GameInventory input) ||
                !(MachineHelper.GetBodyStorage(furnace, 3) is GameInventory output))
                return;

            var vanillaAccepts = input.mayInventoryAddItemFunc;
            input.mayInventoryAddItemFunc = (item, inventory) =>
                item.identifier == IonExchange.ResinId
                    ? IonExchange.IsSaturated(item) && GeneralHelper.IsItemOwned(item)
                    : vanillaAccepts?.Invoke(item, inventory) ?? true;

            var vanillaCycle = furnace.onCycleEndSlotItemFunc;
            furnace.onCycleEndSlotItemFunc = (item, inventory, slot) =>
            {
                if (!TrySmelt(item, battery.childItem, input, output, modules))
                    vanillaCycle?.Invoke(item, inventory, slot);
            };
        }

        private static bool TrySmelt(GameItem furnace, GameItem battery, GameInventory input,
            GameInventory output, GameInventory modules)
        {
            if (battery == null)
                return false;
            GameItem[] beads = input.childItems.Where(IonExchange.IsSaturated).Take(BeadsPerIngot).ToArray();
            if (beads.Length != BeadsPerIngot)
                return false;

            GameItem ingot = DirectoryMaster.Item("metal_ingot", true);
            IngotPurityHelper.SetPurity(ingot, "INGOT_PURITY_LOW");
            var vanillaAccepts = output.mayInventoryAddItemFunc;
            bool placed = false;
            try
            {
                // Match the original furnace's output-only slot behavior during machine insertion.
                output.mayInventoryAddItemFunc = (item, _) => ReferenceEquals(item, ingot);
                if (!GraphUtils.CanAccept(output, ingot) ||
                    !PowerHelper.DrawPowerSource(battery, MachineryHelper.GetMachinePowerUsage(furnace)))
                    return false;

                placed = GraphUtils.TryAcceptAll(output, ingot, 1) == 0;
                if (!placed)
                    return true;
                foreach (GameItem bead in beads)
                    bead.Destroy();
                MachineHelper.OnMachineActioned(furnace, modules);
                return true;
            }
            finally
            {
                output.mayInventoryAddItemFunc = vanillaAccepts;
                if (!placed && ingot.parentInventory == null)
                    ingot.Destroy();
            }
        }
    }
}
