namespace BetterChemistry
{
    internal static class WaterBath
    {
        private const int BathCapacityMl = 500;

        internal static GameItem Create()
        {
            GameItem bath = Equipment.Make("water_bath", "水浴池", "Items/items_tool2", "heating_plate", 3, 2, 120);
            bath.flavorText = "外槽可投冰或冷却盐，也可加装半导体制冷片。内槽样品只交换热量。";
            WaterHelper.InitLiquidContainerItem(bath, BathCapacityMl, 120, false, false, false, false, 0);
            var sample = new GameSlotInventory(2, 2, false, false);
            sample.mayInventoryAddItemFunc = (item, _) => Chemistry.IsContainer(item) &&
                GeneralHelper.IsItemOwned(item) && WaterHelper.GetTotalCapacity(item) < BathCapacityMl * 1000;
            var plate = new GameSlotInventory();
            plate.mayInventoryAddItemFunc = (item, _) => GeneralHelper.IsItemOwned(item) && item.identifier == Equipment.CoolerId;
            plate.maxSlotAmountItemFunc = (_, __, ___) => 1;
            var battery = new GameSlotInventory();
            battery.mayInventoryAddItemFunc = (item, _) => BathRefrigeration.IsStoredBattery(item) && GeneralHelper.IsItemOwned(item);
            battery.SetBackgroundFadeSprite("Items/items_tool", "battery100", 0.5f, 0.5f);
            var modules = new GameSlotInventory[4];
            for (int i = 0; i < modules.Length; i++)
            {
                var slot = new GameSlotInventory();
                slot.mayInventoryAddItemFunc = (item, _) => GeneralHelper.IsItemOwned(item) && item.IsTag("MODULE_TYPE_CHEM");
                slot.maxSlotAmountItemFunc = (_, __, ___) => 1;
                modules[i] = slot;
            }
            var cooler = new BathRefrigeration(bath, sample, battery, plate, modules);
            var bathStatus = MachineryText.Status("外槽", "注水后投冰块或冷却盐");
            var sampleStatus = MachineryText.Status("样品", "放入较小的液体容器");
            var processStatus = MachineryText.Status("工序", "等待操作");
            var coolerStatus = MachineryText.Status("制冷", "0 级 · 自然换热");
            bath.SetContentWindow(MachineHelper.CreateMachineryWindow(true,
                // Keep the original sample slot first for saves made with the previous layout.
                MachineHelper.Panel("内槽 · 样品", sample, "sample"),
                MachineHelper.Panel("水浴", MachineryStack.Vertical(bathStatus, sampleStatus,
                    Process("糊化淀粉 · 65–95°C", "gel_starch", sample, cooler, processStatus),
                    Process("配制絮凝剂 · 3–12°C", "formulate_floc", sample, cooler, processStatus), processStatus), "control"),
                MachineHelper.Panel("半导体制冷片", plate, "cooler_plate"),
                MachineHelper.Panel("制冷电池", battery, "cooler_battery"),
                MachineHelper.Panel("化学组件", MachineryStack.Horizontal(modules), "cooler_modules"),
                MachineHelper.Panel("控温", MachineryStack.Vertical(coolerStatus,
                    MachineryStack.Horizontal(
                        new MachineryButton("−1°C", () => cooler.AdjustTarget(-1)),
                        new MachineryButton("+1°C", () => cooler.AdjustTarget(1)),
                        new MachineryButton("结算", cooler.Settle))), "cooler_controls")));

            bath.onOneSecondItemFunc += (item, _, __) =>
            {
                GameItem target = sample.childItem;
                cooler.UpdatePassive();
                bathStatus.SetStatus("外槽", Describe(item));
                sampleStatus.SetStatus("样品", target == null ? "放入较小的液体容器" : Describe(target));
                coolerStatus.SetStatus("制冷", cooler.Status);
            };
            return bath;
        }

        private static string Describe(GameItem item)
        {
            int iceUl = Cooling.FrozenUl(item);
            return $"{WaterHelper.GetTotalVolume(item) / 1000.0:0.#} mL / {Chemistry.TemperatureC(item):0.0}°C" +
                (iceUl > 0 ? $" / 冰 {iceUl / 1000.0:0.#} mL" : "");
        }

        private static MachineryButton Process(string label, string process, GameSlotInventory sample,
            BathRefrigeration cooler, MachineryText status) =>
            new MachineryButton(label, () =>
            {
                cooler.Settle();
                int batches = Chemistry.TryReact(Equipment.Prefix + process, sample.childItem);
                status.SetStatus("工序", batches > 0 ? $"完成 {batches} 批" : "检查样品成分和温度");
            });
    }
}
