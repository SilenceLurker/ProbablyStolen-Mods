using ProbablyRegistry;

namespace BetterChemistry
{
    internal static class Equipment
    {
        internal const string Prefix = "probably.better_chemistry.";
        internal const string IceId = Prefix + "ice";
        internal const string SaltId = Prefix + "cooling_salt";
        internal const string CoolerId = Prefix + "thermoelectric_plate";
        internal const string SpentSalt = Prefix + "spent_salt";
        internal const int IceUl = 8000;
        internal const int SaltDoseUl = 8000;

        internal static void Register(ModManifest manifest)
        {
            ContentRegistry.RegisterItemFactory(manifest, "ice", Ice);
            ContentRegistry.RegisterItemFactory(manifest, "cooling_salt", Salt);
            ContentRegistry.RegisterItemFactory(manifest, "ice_tray_small", () => IceTrays.Create("ice_tray_small", "小冰格", 2, 1, 8, 35));
            ContentRegistry.RegisterItemFactory(manifest, "ice_tray_medium", () => IceTrays.Create("ice_tray_medium", "中冰格", 2, 2, 20, 70));
            ContentRegistry.RegisterItemFactory(manifest, "ice_tray_large", () => IceTrays.Create("ice_tray_large", "大冰格", 3, 2, 36, 110));
            ContentRegistry.RegisterItemFactory(manifest, "water_bath", WaterBath.Create);
            ContentRegistry.RegisterItemFactory(manifest, "thermoelectric_plate", ThermoelectricPlate);
            ContentRegistry.RegisterItemFactory(manifest, "fractionator", Fractionator.Create);
            ContentRegistry.RegisterItemFactory(manifest, "cation_resin_bead", IonExchange.CreateResin);
            ContentRegistry.RegisterItemFactory(manifest, "cation_filter", IonExchange.CreateFilter);
        }

        private static GameItem Ice()
        {
            GameItem item = Make("ice", "冰块", "Items/items_amenities", "water_tablet", 1, 1, 2);
            item.flavorText = "每块相当于 8 mL 水。可投入液体容器或水浴池降温。";
            item.SetGameItemType("WATER");
            ChemicalHelper.InitChemItem(item, false, true);
            ChemicalHelper.SetChemContentUL(item, "water", IceUl);
            item.mayStackItemFunc += (self, other) => self.identifier == other.identifier;
            item.canThisTargetItemFunc = (self, target) => Cooling.CanUse(self, target);
            return item;
        }

        private static GameItem Salt()
        {
            GameItem item = Make("cooling_salt", "吸热冷却盐", "Items/items_amenities", "water_tablet", 1, 1, 12);
            item.flavorText = "向含水容器投放时吸热。蒸干用过的溶液，在化学成型机回收。";
            item.SetGameItemType("HOUSEHOLD_GOOD");
            ChemicalHelper.InitChemItem(item, false, true);
            ChemicalHelper.SetChemContentUL(item, SpentSalt, SaltDoseUl);
            ChemicalProductHelper.InitChemicalProduct(item, SpentSalt);
            item.canThisTargetItemFunc = (self, target) => Cooling.CanUse(self, target);
            return item;
        }

        private static GameItem ThermoelectricPlate()
        {
            GameItem plate = Make("thermoelectric_plate", "半导体制冷片", "Items/items_module", "chem_module", 1, 1, 185);
            plate.flavorText = "装入水浴池，配合电池和原版化学组件制冷。";
            plate.SetGameItemType("HOUSEHOLD_GOOD");
            return plate;
        }

        internal static GameItem Make(string localId, string name, string atlas, string sprite, int width, int height, int value)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(Prefix + localId);
            item.name = name;
            item.SetSpriteAndShape(atlas, sprite);
            item.SetShape(new GridShapeBuilder().SetDataFill(width, height, 1).Build());
            item.unitValue = value;
            return item;
        }

        internal static void AllowContainer(GameSlotInventory slot, GameItem machine) =>
            slot.mayInventoryAddItemFunc = (item, _) =>
                Chemistry.IsContainer(item) && item != machine && GeneralHelper.IsItemOwned(item);
    }
}
