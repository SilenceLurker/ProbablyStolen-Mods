using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ProbablyMCP
{
    internal sealed class Containers
    {
        private readonly Dictionary<object, string> references = new Dictionary<object, string>();
        private readonly Dictionary<string, object> objects = new Dictionary<string, object>();
        private readonly Dictionary<object, GameItem> owners = new Dictionary<object, GameItem>();
        private readonly HashSet<object> live = new HashSet<object>();
        private readonly Dictionary<GameInventory, MachineryPanel> slotPanels = new Dictionary<GameInventory, MachineryPanel>();
        private readonly Dictionary<GameInventory, string> storeSlots = new Dictionary<GameInventory, string>();
        private readonly HashSet<GameItem> fixtures = new HashSet<GameItem>();
        private string prefix = Guid.NewGuid().ToString("N");

        internal void Reset()
        {
            references.Clear(); objects.Clear(); owners.Clear(); live.Clear();
            slotPanels.Clear(); storeSlots.Clear(); fixtures.Clear();
            prefix = Guid.NewGuid().ToString("N");
        }

        private string Ref(object value)
        {
            if (value == null) return null;
            if (!references.TryGetValue(value, out string id))
            {
                id = prefix + "-" + (references.Count + 1);
                references.Add(value, id); objects.Add(id, value);
            }
            return id;
        }

        private GameItem[] Refresh()
        {
            live.Clear(); owners.Clear(); slotPanels.Clear(); storeSlots.Clear(); fixtures.Clear();
            var entry = EmporiumEntry.Instance;
            var map = MapUIManager.Instance;
            var owned = Enumerable.Empty<GameItem>();
            if (IsAtDump())
            {
                AddStoreSlot(entry.afterhourInventory, "scavenging_ground");
                AddStoreSlot(entry.afterhourPocketSlotInvLeft, "left_pocket");
                AddStoreSlot(entry.afterhourPocketSlotInvRight, "right_pocket");
                AddStoreSlot(entry.afterhourPocketSlotInvBackpack, "equipped_backpack");
                owned = entry.GetAllAfterhourOwnedItems();
            }
            else if (map == null || (!map.IsOutside && !map.IsInTransit && !TransitUI.IsOpen))
            {
                // Native SaveGame and purchases use the inventory attached to the shop UI.
                AddStoreSlot(entry.invElement, "inventory");
                AddStoreSlot(entry.backInvinvElement, "back_counter");
                AddStoreSlot(entry.frontInvinvElement, "front_counter");
                AddStoreSlot(entry.showcaseElement, "showcase");
                if (EmporiumEntry.IsWaterTapUnlocked() && entry.faucet != null) fixtures.Add(entry.faucet);
                if (entry.drain != null) fixtures.Add(entry.drain);
                owned = PlayerStore.Instance.FindAllItem(false);
            }
            GameItem[] items = owned.Where(item => item != null && GeneralHelper.IsItemOwned(item))
                .Concat(storeSlots.Keys.SelectMany(slot => slot.childItems))
                .Concat(fixtures).Distinct().ToArray();
            foreach (GameItem item in items)
            {
                live.Add(item);
                foreach (PixelElement element in Walk(item.contentWindow))
                {
                    live.Add(element); owners[element] = item;
                    if (element is MachineryPanel panel)
                        foreach (GameInventory slot in Walk(panel.content).OfType<GameInventory>()) slotPanels[slot] = panel;
                }
            }
            return items;
        }

        private static bool IsAtDump()
        {
            var map = MapUIManager.Instance;
            return map != null && !map.IsInTransit && map.Current is DumpingGroundLocation &&
                EmporiumEntry.Instance.afterhourWindow?.IsVisible() == true;
        }

        private void AddStoreSlot(GameInventory slot, string role)
        {
            if (slot == null) return;
            live.Add(slot); storeSlots[slot] = role;
        }

        private T Require<T>(string id) where T : class
        {
            if (id == null || !objects.TryGetValue(id, out object value) || !live.Contains(value) || !(value is T typed))
                throw new InvalidOperationException("Reference is unavailable. Refresh inventory/container information after loading or moving items.");
            return typed;
        }

        internal object Inventory()
        {
            GameItem[] items = Refresh();
            return items.Where(item => !fixtures.Contains(item) && GeneralHelper.IsItemOwned(item)).Select(Summary).ToArray();
        }

        internal object List()
        {
            GameItem[] items = Refresh();
            var inventory = EmporiumEntry.Instance.invElement;
            return new { storage = inventory != null && storeSlots.ContainsKey(inventory) ? Slot(inventory) : null,
                storages = storeSlots.Keys.Select(Slot).ToArray(), containers = items
                .Where(item => item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || item.contentWindow != null)
                .Select(Inspect).ToArray() };
        }

        private object Summary(GameItem item) => new
        {
            itemRef = Ref(item), id = item.identifier, name = item.name, quantity = item.unitCount,
            owned = GeneralHelper.IsItemOwned(item), fixedFixture = fixtures.Contains(item),
            requiresInspection = item.IsTag(InspectableHelper.INSPECTABLE_TAG),
            reactor = ReactorInfo(item), battery = BatteryInfo(item), filterDurability = FilterDurability(item),
            blendable = item.IsTag(ChemicalHelper.BLENDABLE_TAG),
            parentStorageRef = Ref(item.parentInventory), liquidContainer = item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG),
            temperatureC = item.IsTag(ChemicalHelper.CONTAINER_TEMP_TAG) ? (double?)item.GetTagReadonly(ChemicalHelper.CONTAINER_TEMP_TAG).GetDouble() : null
        };

        private object Slot(GameInventory slot)
        {
            slotPanels.TryGetValue(slot, out MachineryPanel panel);
            storeSlots.TryGetValue(slot, out string storeRole);
            string label = panel?.label?.GetText();
            string role = panel?.role ?? storeRole;
            return new {
            storageRef = Ref(slot), name = !string.IsNullOrEmpty(slot.identifier) ? slot.identifier : !string.IsNullOrEmpty(label) ? label : role,
            identifier = slot.identifier, role, label, type = slot.GetType().Name,
            width = slot is GameGridInventory grid ? (int?)grid.inventoryShape.width : null,
            height = slot is GameGridInventory grid2 ? (int?)grid2.inventoryShape.height : null,
            removalLocked = slot.IsRemoveLocked(), items = slot.childItems.Select(Summary).ToArray()
            };
        }

        private object Inspect(GameItem item)
        {
            var elements = Walk(item.contentWindow).ToArray();
            bool liquid = item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG);
            var slots = elements.OfType<GameInventory>().ToArray();
            var filter = liquid ? WaterHelper.GetFilterItem(item) : null;
            return new
            {
                item = Summary(item), description = item.shortDescription, flavorText = item.flavorText,
                capacityUl = liquid ? (int?)WaterHelper.GetTotalCapacity(item) : null,
                volumeUl = liquid ? (int?)WaterHelper.GetTotalVolume(item) : null,
                freeCapacityUl = liquid ? (int?)WaterHelper.GetFreeCapacity(item) : null,
                components = Liquid.Liquids.Select(part => new { id = part.identifier, name = part.displayName,
                    volumeUl = item.GetTagReadonly(part.currentPart).GetInt() }).Where(part => part.volumeUl > 0).ToArray(),
                slots = slots.Select(Slot).ToArray(),
                buttons = elements.Where(element => element is MachineryButton || element is MachineryRadioButton)
                    .Select(ButtonInfo).ToArray(),
                status = elements.OfType<MachineryText>().Select(label => label.GetText()).ToArray(),
                selectedRecipe = item.GetTagReadonly(MachineChemFinisher.SELECTED_CHEM_ID_TAG).GetString(),
                heatingPlate = HeatingInfo(item),
                filter = filter == null || !GeneralHelper.IsItemOwned(item) ? null : Summary(filter),
                furnace = item.identifier != "furnace" ? null : new {
                    recyclingModuleInstalled = slots.Any(slot => slotPanels.TryGetValue(slot, out var panel) &&
                        panel.role == "module" && MachineFurnace.HaveJunkModule(slot)),
                    junkPerBatch = 6, scrapMetalPerBatch = 4 },
                canActivate = item.MayActivateSlotItem() && item.CanActivateSlotItem(),
                canToggle = item.MayToggleSlotItem() && item.CanToggleSlotItem()
            };
        }

        internal object Execute(string tool, JObject args)
        {
            Refresh();
            if (tool == "finisher_recipes")
                return ChemFinisherRecipe.chemFinisherRecipes.Select(recipe => new { id = recipe.identifier,
                    name = recipe.displayName, batchVolumeUl = recipe.requiredVolume, requireDry = recipe.isRequireDry,
                    activeIngredient = recipe.activeIngredientId }).ToArray();
            GameItem item = Require<GameItem>((string)args["itemRef"]);
            if (tool == "inspect_item") return Inspect(item);
            if (!GeneralHelper.IsItemOwned(item) && !fixtures.Contains(item))
                throw new InvalidOperationException("Only owned items can be manipulated. Follow the corresponding native interaction to take other items.");
            bool atDump = IsAtDump();
            if (atDump && (tool != "move_item" || IsOutingInventoryBlocked()))
                throw new InvalidOperationException("Only moving loot to the pockets or equipped backpack is currently supported outside the shop. Resolve any pending confirmation first.");
            switch (tool)
            {
                case "move_item":
                    if (fixtures.Contains(item)) throw new InvalidOperationException("Fixed shop fixtures cannot be moved.");
                    GameInventory destination = Require<GameInventory>((string)args["storageRef"]);
                    if (atDump && !IsCarriedStorage(destination))
                        throw new InvalidOperationException("Place loot in either pocket or a storage slot inside the equipped backpack.");
                    int count = (int?)args["quantity"] ?? 0;
                    if (count <= 0 || count > item.unitCount || count > item.MaxNumRemove() || !item.MayRemove())
                        throw new InvalidOperationException("Item cannot be removed in the requested quantity.");
                    if (item.parentInventory == destination || Contains(item, destination))
                        throw new InvalidOperationException("Destination is the current slot or inside this item.");
                    SlotMarker placement = destination.TryFindOneValidInventorySlot(item);
                    if (placement == null || !placement.IsValid() || placement.numTransfer < count)
                        throw new InvalidOperationException("Destination rejects the item or lacks room for this quantity.");
                    int moved = placement.TryAcceptOnce(count);
                    return new { moved, requested = count, destination = Slot(destination) };
                case "use_item":
                case "pour_liquid":
                    GameItem target = Require<GameItem>((string)args["targetRef"]);
                    if (!GeneralHelper.IsItemOwned(target) && !fixtures.Contains(target))
                        throw new InvalidOperationException("Cannot use or pour into a customer-owned item.");
                    if (item == target) throw new InvalidOperationException("Choose two different items.");
                    if (tool == "pour_liquid" && (!item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) ||
                        !target.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || WaterHelper.GetTotalVolume(item) <= 0))
                        throw new InvalidOperationException("Pouring requires a nonempty source and a liquid receiver.");
                    if (!item.MayTarget(target) || !item.CanTarget(target))
                        throw new InvalidOperationException("The native item targeting rules reject this action.");
                    int before = WaterHelper.GetTotalVolume(item);
                    item.Target(target);
                    return new { invoked = true, sourceVolumeChangeUl = WaterHelper.GetTotalVolume(item) - before,
                        target = Inspect(target), note = "Native one-use action completed. Refresh inventory for consumed or split stacks." };
                case "item_action":
                    string action = (string)args["action"];
                    if (action == "activate" && item.MayActivateSlotItem() && item.CanActivateSlotItem()) item.ActivateSlotItem();
                    else if (action == "toggle" && item.MayToggleSlotItem() && item.CanToggleSlotItem()) item.ToggleSlotItem();
                    else throw new InvalidOperationException("Item action is currently unavailable.");
                    return new { invoked = action, item = Inspect(item) };
                case "machine_button":
                    SelectableElement button = Require<SelectableElement>((string)args["buttonRef"]);
                    if (!(button is MachineryButton || button is MachineryRadioButton) ||
                        !owners.TryGetValue(button, out GameItem owner) || owner != item || button.isDisabled || button.isHidden || button.requiresHold)
                        throw new InvalidOperationException("Button is unavailable on this machine.");
                    bool selected = button.Select();
                    return new { invoked = selected, machine = Inspect(item), note = "Read machine status and output slots to verify completion." };
                case "select_finisher_recipe":
                    string recipeId = (string)args["recipeId"];
                    if (item.identifier != "chem_finisher" || ChemFinisherRecipe.GetRecipeById(recipeId) == null || ChemFinisherUIManager.Instance == null)
                        throw new InvalidOperationException("Choose a native chemical finisher and an existing recipe.");
                    ChemFinisherUIManager.Instance.OpenUI(item);
                    ChemFinisherUIManager.Instance.OnChemRecipeSelected(recipeId);
                    ChemFinisherUIManager.Instance.HideUI();
                    return Inspect(item);
                default: throw new InvalidOperationException("Unknown container tool.");
            }
        }

        private static bool IsOutingInventoryBlocked()
        {
            var generic = GenericConfirmationUIManager.Instance;
            var confirmation = StoreUIManager.Instance?.confirmPanelUIManager;
            var store = PlayerStore.Instance;
            return store.lockAllFlag > 0 || store.lockAllInventoryFlag > 0 ||
                (generic != null && generic.panel != null && generic.panel.activeInHierarchy) ||
                (confirmation != null && confirmation.panel != null && confirmation.panel.activeInHierarchy);
        }

        private static bool IsCarriedStorage(GameInventory slot)
        {
            var entry = EmporiumEntry.Instance;
            var backpack = entry.afterhourPocketSlotInvBackpack?.childItem;
            return slot == entry.afterhourPocketSlotInvLeft || slot == entry.afterhourPocketSlotInvRight ||
                (backpack != null && Walk(backpack.contentWindow).OfType<GameInventory>().Contains(slot));
        }

        internal static object ReactorInfo(GameItem item) => !ReactorHelper.IsReactor(item) || !GeneralHelper.IsItemOwned(item)
            ? null : new { id = item.identifier, name = item.name, integrity = ReactorHelper.GetIntegrity(item),
                maxIntegrity = ReactorHelper.GetMaxIntegrity(item), nightlyDecay = ReactorHelper.GetDecay(item),
                upgrades = ReactorHelper.GetUpgrades(item), providesPower = ReactorHelper.ProvidesPower(item),
                canRepair = ReactorHelper.CanRepair(item), willExplodeNextNight = ReactorHelper.WillExplodeNextNight(item) };

        private static object BatteryInfo(GameItem item) => !GeneralHelper.IsItemOwned(item) || !item.IsTag(PowerHelper.POWER_SOURCE_ITEM_TAG)
            ? null : new { energy = PowerHelper.GetAvailableEnergyFromItem(item, false),
                maxEnergy = item.GetTagReadonly(PowerHelper.POWER_SOURCE_ITEM_MAX_ENERGY).GetInt(),
                bandwidth = item.GetTagReadonly(PowerHelper.POWER_SOURCE_ITEM_BANDWIDTH).GetInt(),
                disposable = PowerHelper.IsDisposablePowerSource(item) };

        private static object FilterDurability(GameItem item) => !GeneralHelper.IsItemOwned(item) ||
            !item.IsTag("WATER_FILTER") || !item.IsTag(DurabilityHelper.DURABILITY_TAG)
            ? null : new { remaining = DurabilityHelper.GetRealDurability(item), maximum = DurabilityHelper.GetMaxDurability(item) };

        private static object HeatingInfo(GameItem item)
        {
            if (item.identifier != "heating_plate") return null;
            int upgrades = MachineBlender.GetUpgradeCount(item);
            return new
            {
                upgradeCount = upgrades,
                adjustable = upgrades >= 2,
                targetTemperatureC = item.GetTagReadonly(MachineHeatingPlate.CURRENT_TARGET_TEMP).GetInt(),
                fixedTargetTemperatureC = upgrades == 0 ? (int?)99 : upgrades == 1 ? (int?)160 : null,
                minimumTargetC = 26, maximumTargetC = upgrades == 0 ? 99 : 160, buttonStepC = 5,
                operatingMode = item.GetTagReadonly(MachineHeatingPlate.HEATING_PLATE_STATE).GetInt(),
                note = "Mode 0/1/2 is off/low/high. Adjustable target uses native +/- buttons. Read liquid temperature separately; setting a target does not immediately heat or cool the sample."
            };
        }

        private object ButtonInfo(PixelElement element)
        {
            var selectable = (SelectableElement)element;
            var button = element as MachineryButton;
            var radio = element as MachineryRadioButton;
            return new
            {
                buttonRef = Ref(element), text = button != null ? button.text : radio.text,
                description = button != null ? button.description : radio.description,
                kind = radio == null ? "button" : radio.group == null ? "toggle" : "radio",
                selected = radio == null ? (bool?)null : radio.isOn,
                enabled = !selectable.isDisabled && !selectable.isHidden && !selectable.requiresHold
            };
        }

        private static bool Contains(GraphNodeStorage root, GraphNodeStorage target)
        {
            var pending = new Stack<GraphNodeStorage>();
            var visited = new HashSet<GraphNodeStorage>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (node == null || !visited.Add(node)) continue;
                if (node == target) return true;
                foreach (var child in node.children) pending.Push(child);
            }
            return false;
        }

        private static IEnumerable<PixelElement> Walk(PixelElement root)
        {
            var pending = new Stack<PixelElement>();
            var visited = new HashSet<PixelElement>();
            if (root != null) pending.Push(root);
            while (pending.Count > 0)
            {
                PixelElement element = pending.Pop();
                if (element == null || !visited.Add(element)) continue;
                if (element is MachineryPanel hiddenPanel && hiddenPanel.isHidden) continue;
                yield return element;
                if (element is PixelWindow window) pending.Push(window.childElement);
                else if (element is MachineryPanel panel) pending.Push(panel.content);
                else if (element is MachineryIntake intake) pending.Push(intake.content);
                else if (element is MachineryStack stack) foreach (var child in stack.elements) pending.Push(child);
                else if (element is MachineryPanelRow row) foreach (var child in row.Panels) pending.Push(child);
                else if (element is GridPixelElement grid)
                    for (int y = 0; y < grid.gridHeight; y++)
                        for (int x = 0; x < grid.gridWidth; x++) pending.Push(grid.GetElement(x, y));
            }
        }
    }
}
