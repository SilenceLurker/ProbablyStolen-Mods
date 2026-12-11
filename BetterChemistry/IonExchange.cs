using System;
using HarmonyLib;

namespace BetterChemistry
{
    internal static class IonExchange
    {
        internal const string ResinId = Equipment.Prefix + "cation_resin_bead";
        private const string FilterId = Equipment.Prefix + "cation_filter";
        private const string Metal = "heavy_metal";
        private const string LoadedMetalTag = "BC_RESIN_METAL_UL";
        private const int Durability = 20;
        private const int UlPerDurability = 250;
        private const int CapacityUl = Durability * UlPerDurability;

        internal static GameItem CreateResin()
        {
            GameItem item = Equipment.Make("cation_resin_bead", "阳离子树脂珠",
                "Items/items_amenities", "water_tablet", 1, 1, 25);
            item.flavorText = "选中后可吸附样品中的重金属，也可装入阳离子吸附过滤器。每枚最多吸附 5 mL，三枚饱和珠可在熔炉回收。";
            item.SetGameItemType("HOUSEHOLD_GOOD");
            DurabilityHelper.InitItemWithDurabilityPricingMode2(item, Durability, 1);
            item.mayStackItemFunc = (_, __) => false;
            item.maySelectSlotItemFunc = (_, __, ___) => true;
            item.canSelectSlotItemFunc = (bead, _, __) => GeneralHelper.IsItemOwned(bead) && Remaining(bead) > 0;
            item.mayThisTargetItemFunc = (_, target) => Chemistry.IsContainer(target);
            item.canThisTargetItemFunc = CanTreat;
            item.onThisTargetItemFunc = Treat;
            return item;
        }

        internal static GameItem CreateFilter()
        {
            GameItem item = Equipment.Make("cation_filter", "阳离子吸附过滤器",
                "Items/items_amenities", "water_filter_adv", 1, 1, 180);
            item.flavorText = "装入一枚阳离子树脂珠，再把过滤器放进原版过滤容器。倒液体时自动捕获重金属，取出饱和珠即可回收。";
            item.SetGameItemType("HOUSEHOLD_GOOD");
            item.EnableTag("WATER_FILTER", true);
            item.EnableTag("CONTAINER_TAG", false);
            var resin = new GameSlotInventory();
            resin.mayInventoryAddItemFunc = (bead, _) => bead.identifier == ResinId && GeneralHelper.IsItemOwned(bead);
            resin.maxSlotAmountItemFunc = (_, __, ___) => 1;
            item.SetContentWindow(MachineHelper.CreateMachineryWindow(true,
                MachineHelper.Panel("阳离子树脂珠", resin, "resin")));
            return item;
        }

        private static bool CanTreat(GameItem bead, GameItem target) =>
            Remaining(bead) > 0 && Chemistry.IsContainer(target) && GeneralHelper.IsItemOwned(bead) &&
            GeneralHelper.IsItemOwned(target) && Chemistry.AmountUl(target, "water") > 0 &&
            Chemistry.AmountUl(target, Metal) > 0;

        private static void Treat(GameItem bead, GameItem target)
        {
            if (!CanTreat(bead, target))
                return;
            BathRefrigeration cooling = BathRefrigeration.BeforeFluidChange(target);
            try
            {
                int before = Chemistry.AmountUl(target, Metal);
                int removed = Capture(bead, before);
                if (removed == 0)
                    return;
                ChemicalHelper.SetChemContentUL(target, Metal, before - removed);
                Chemistry.Refresh(target);
            }
            finally
            {
                cooling?.AfterFluidChange();
            }
        }

        private static int Loaded(GameItem bead) =>
            Math.Clamp(bead.GetTagReadonly(LoadedMetalTag).GetInt(), 0, CapacityUl);

        private static int Remaining(GameItem bead) =>
            bead?.identifier == ResinId && DurabilityHelper.GetRealDurability(bead) > 0 ? CapacityUl - Loaded(bead) : 0;

        internal static bool IsSaturated(GameItem bead) =>
            bead?.identifier == ResinId && DurabilityHelper.GetRealDurability(bead) == 0 && Loaded(bead) == CapacityUl;

        internal static (int RemovedUl, int LoadedUl, int Durability) Plan(int loadedUl, int offeredUl)
        {
            int removed = Math.Min(Math.Max(0, offeredUl), CapacityUl - loadedUl);
            int loaded = loadedUl + removed;
            return (removed, loaded, (CapacityUl - loaded + UlPerDurability - 1) / UlPerDurability);
        }

        private static int Capture(GameItem bead, int offeredUl)
        {
            if (Remaining(bead) <= 0)
                return 0;
            var plan = Plan(Loaded(bead), offeredUl);
            if (plan.RemovedUl == 0)
                return 0;
            bead.ModifyTag(LoadedMetalTag, tag => tag.Enable().SetInt(plan.LoadedUl), true);
            DurabilityHelper.SetCurrentDurability(bead, plan.Durability);
            return plan.RemovedUl;
        }

        [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.HandleFilter))]
        private static class CaptureWhilePouringPatch
        {
            private static bool Prefix(string identifier, int amount, GameItem filter, ref int __result)
            {
                if (filter?.identifier != FilterId)
                    return true;

                __result = amount;
                if (amount > 0 && identifier == Metal &&
                    MachineHelper.GetBodyStorage(filter, 0) is GameSlotInventory resin)
                    __result -= Capture(resin.childItem, amount);
                return false;
            }
        }
    }
}
