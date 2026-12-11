using System;
using System.Collections.Generic;
using HarmonyLib;

namespace BetterChemistry
{
    internal static class IceTrays
    {
        private const string WorkTag = "BC_FREEZE_WORK_UL";
        private const string TrayTag = "BC_ICE_TRAY_CUBES";
        private static readonly HashSet<GameSlotInventory> OutputsWriting = new HashSet<GameSlotInventory>();

        internal static GameItem Create(string id, string name, int width, int height, int cubes, int value)
        {
            GameItem tray = Equipment.Make(id, name, "Items/items_amenities", "water_tablet", width, height, value);
            tray.flavorText = $"装水后放入通电冰箱的冷冻区。最多冻出 {cubes} 块，杂质会拖慢结冰并留在格内。";
            WaterHelper.InitLiquidContainerItem(tray, cubes * 8, value, false, false, false, false, 0);
            tray.ModifyTag(TrayTag, tag => tag.Enable().SetInt(cubes), false);
            var output = new GameSlotInventory();
            output.mayInventoryAddItemFunc = (candidate, _) =>
                candidate.identifier == Equipment.IceId && OutputsWriting.Contains(output);
            output.maxSlotAmountItemFunc = (item, inventory, slot) => cubes;
            tray.SetContentWindow(MachineHelper.CreateMachineryWindow(true, MachineHelper.Panel("冰块 · 取出", output, "ice")));
            return tray;
        }

        internal static (int Cubes, int WorkUl) Plan(int water, int total, int previousWork, int availableSlots)
        {
            if (water < Equipment.IceUl || total < water || availableSlots <= 0)
                return (0, 0);
            double efficiency = Math.Max(0.1, 2.0 * water / total - 1);
            int work = (int)Math.Min(water, (long)previousWork + Math.Max(1, (int)(efficiency * water)));
            int cubes = Math.Min(availableSlots, work / Equipment.IceUl);
            return (cubes, Math.Min(Equipment.IceUl - 1, work - cubes * Equipment.IceUl));
        }

        private static void Freeze(GameItem tray)
        {
            int capacity = tray.GetTagReadonly(TrayTag).GetInt();
            if (capacity <= 0 || !(MachineHelper.GetBodyStorage(tray, 0) is GameSlotInventory slot))
                return;
            GameItem current = slot.childItem;
            if (current != null && current.identifier != Equipment.IceId)
                return;
            int water = Chemistry.AmountUl(tray, "water");
            var plan = Plan(water, WaterHelper.GetTotalVolume(tray), tray.GetTagReadonly(WorkTag).GetInt(),
                capacity - (current?.unitCount ?? 0));
            int produced = 0;
            if (plan.Cubes > 0)
            {
                if (current != null)
                {
                    current.SetUnitCount(current.unitCount + plan.Cubes);
                    produced = plan.Cubes;
                }
                else
                {
                    GameItem ice = DirectoryMaster.Item(Equipment.IceId, true);
                    ice.SetUnitCount(plan.Cubes);
                    OutputsWriting.Add(slot);
                    try
                    {
                        int left = GraphUtils.TryAcceptAll(slot, ice, plan.Cubes);
                        produced = plan.Cubes - left;
                        if (left > 0 && ice.parentInventory == null)
                            ice.Destroy();
                    }
                    finally
                    {
                        OutputsWriting.Remove(slot);
                    }
                }
            }
            int work = produced == plan.Cubes ? plan.WorkUl : 0;
            if (work != tray.GetTagReadonly(WorkTag).GetInt())
                tray.ModifyTag(WorkTag, tag => tag.Enable().SetInt(work), produced > 0);
            if (produced > 0)
            {
                ChemicalHelper.SetChemContentUL(tray, "water", water - produced * Equipment.IceUl);
                Chemistry.Refresh(tray);
            }
        }

        [HarmonyPatch(typeof(MachineHelper), nameof(MachineHelper.TryDrawCyclePower))]
        private static class FridgePowerPatch
        {
            private static void Postfix(GameItem machine, bool __result)
            {
                if (!__result || machine?.identifier != "fridge")
                    return;
                GameGridInventory freezer = MachineFridge.GetFreezeZone(machine);
                if (freezer == null)
                    return;
                foreach (GameItem item in freezer.childItems)
                    if (item != null && item.GetTagReadonly(TrayTag).GetInt() > 0)
                        Freeze(item);
            }
        }
    }
}
