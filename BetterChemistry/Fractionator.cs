namespace BetterChemistry
{
    internal static class Fractionator
    {
        internal static GameItem Create()
        {
            GameItem machine = Equipment.Make("fractionator", "高温分馏器", "Items/items_tool2", "evaporator", 3, 3, 420);
            machine.flavorText = "独立塔温。脂合剂回收使用低温档，精制酸与碱使用高温档。";
            machine.SetGameItemType("MACHINE");
            machine.EnableTag("CONTAINER_TAG", true);
            var battery = new GameSlotInventory();
            var input = new GameSlotInventory();
            var receiver = new GameSlotInventory();
            Equipment.AllowContainer(input, machine);
            Equipment.AllowContainer(receiver, machine);
            MachineHelper.SetupBatterySlot(battery, machine);

            var status = MachineryText.Status("分馏", "放入原料瓶和空的接收瓶");
            var controls = MachineryStack.Vertical(status,
                Button("脂合剂 · 55°C", "recover_lipobond", 55, 2, battery, input, receiver, status),
                Button("精制酸 · 180°C", "purify_acid", 180, 5, battery, input, receiver, status),
                Button("精制碱 · 200°C", "purify_base", 200, 6, battery, input, receiver, status));
            machine.SetContentWindow(MachineHelper.CreateMachineryWindow(true,
                MachineHelper.PowerPanel(battery),
                MachineHelper.Panel("原料瓶", input, "source"),
                MachineHelper.Panel("接收瓶", receiver, "receiver"),
                MachineHelper.Panel("工序", controls, "control")));
            return machine;
        }

        private static MachineryButton Button(string label, string process, double chamberC, int energy,
            GameSlotInventory battery, GameSlotInventory input, GameSlotInventory receiver, MachineryText status)
        {
            string id = Equipment.Prefix + process;
            return new MachineryButton(label, () =>
            {
                GameItem source = input.childItem;
                GameItem output = receiver.childItem;
                if (!Chemistry.CanSeparate(id, source, output, chamberC))
                {
                    status.SetStatus("分馏", "检查原料、前处理残留与接收瓶余量");
                    return;
                }
                if (battery.childItem == null || !PowerHelper.DrawPowerSource(battery.childItem, energy))
                {
                    status.SetStatus("分馏", "电量不足");
                    return;
                }
                int moved = Chemistry.TrySeparate(id, source, output, chamberC, 26);
                status.SetStatus("分馏", $"{moved / 1000.0:0.###} mL · 塔温 {chamberC:0}°C");
            });
        }
    }
}
