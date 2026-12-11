using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyModSupport;
using UnityEngine;

namespace ProbablyRegistry
{
    public sealed class RegistryMod : IMod
    {
        public void Init(ModManifest manifest) => ContentRegistry.Log = new ModLog(manifest);

        public void OnEnable()
        {
            ModHook.OnModAssetsLoaded += ContentRegistry.LoadPack;
            ModHook.OnModItemDirectoryInit += ContentRegistry.Inject;
            ModHook.OnGameLoadedLate += NpcRegistry.SyncPhones;
            ModHook.OnNewGameStarted += NpcRegistry.OnNewGame;
        }

        public void OnDisable()
        {
            ModHook.OnModAssetsLoaded -= ContentRegistry.LoadPack;
            ModHook.OnModItemDirectoryInit -= ContentRegistry.Inject;
            ModHook.OnGameLoadedLate -= NpcRegistry.SyncPhones;
            ModHook.OnNewGameStarted -= NpcRegistry.OnNewGame;
            NpcRegistry.Clear(removeRunContacts: true);
            ContentRegistry.Clear();
        }
    }

    public static class ContentRegistry
    {
        public const string ModId = "probably.registry";
        public const int ApiVersion = 1;
        internal static ModLog Log;

        private static readonly Dictionary<string, Pack> Packs =
            new Dictionary<string, Pack>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> ReadPacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Liquid> InstalledLiquids = new List<Liquid>();
        private static readonly List<ChemFinisherRecipe> InstalledRecipes = new List<ChemFinisherRecipe>();
        private static readonly Dictionary<(string, string), Sprite> PortraitSprites =
            new Dictionary<(string, string), Sprite>();

        internal sealed class Pack
        {
            public readonly ModManifest Manifest;
            public ContentPack Content;
            public readonly Dictionary<string, Func<GameItem>> Factories = new Dictionary<string, Func<GameItem>>();
            public readonly Dictionary<string, Func<StoreClient>> NpcFactories = new Dictionary<string, Func<StoreClient>>();
            public readonly Dictionary<string, Func<StorePhoneClient, Dialogue>> PhoneDialogs =
                new Dictionary<string, Func<StorePhoneClient, Dialogue>>();
            public bool IsActive => ModHelper.IsModRunning(Manifest.ID);
            public Pack(ModManifest manifest) => Manifest = manifest;
        }

        public static string Qualify(ModManifest owner, string localId)
        {
            if (owner == null || !ValidId(owner.ID) || !ValidId(localId))
                throw new ArgumentException("A mod ID and a local ID using letters, digits, dots, underscores or hyphens are required.");
            return owner.ID.ToLowerInvariant() + "." + localId.ToLowerInvariant();
        }

        public static void Register(ModManifest owner, ContentPack pack)
        {
            if (pack == null || pack.SchemaVersion != ApiVersion)
                throw new ArgumentException("Content pack must use schemaVersion " + ApiVersion + ".");
            Pack entry = GetPack(owner);
            if (entry.Content != null)
                throw new InvalidOperationException(owner.ID + " already registered a content pack.");
            entry.Content = pack;
        }

        // Use during Init/OnEnable. The factory runs when the game spawns or restores the item.
        public static void RegisterItemFactory(ModManifest owner, string localId, Func<GameItem> factory)
        {
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));
            GetPack(owner).Factories.Add(Qualify(owner, localId), factory);
        }

        public static Texture2D GetCover(string modId)
        {
            if (modId == null || !Packs.TryGetValue(modId, out Pack pack) || !pack.IsActive)
                return null;
            return GetTexture(modId, pack.Content?.Cover);
        }

        internal static Pack GetPack(ModManifest owner)
        {
            if (owner == null || !ValidId(owner.ID) || owner.Prerequisites == null ||
                !owner.Prerequisites.Contains(ModId, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("The submitting mod must declare " + ModId + " in Prerequisites.");
            if (!Packs.TryGetValue(owner.ID, out Pack entry))
                Packs.Add(owner.ID, entry = new Pack(owner));
            return entry;
        }

        internal static void LoadPack(LoadedMod mod)
        {
            ModManifest manifest = mod.Manifest;
            if (manifest?.Prerequisites == null || !manifest.Prerequisites.Contains(ModId, StringComparer.OrdinalIgnoreCase) ||
                !ModHelper.IsModRunning(manifest.ID) || !ReadPacks.Add(manifest.ID))
                return;
            if (Packs.TryGetValue(manifest.ID, out Pack existing) && existing.Content != null)
                return;

            try
            {
                string json = ModHelper.ReadModFileText(manifest.ID, "content.json");
                if (json == null)
                    return;
                Register(manifest, SafeJson.Read<ContentPack>(json, strict: true));
                Log.Log("Loaded " + manifest.ID + "/content.json");
            }
            catch (Exception error)
            {
                Warn(manifest.ID, "content.json", error.Message);
            }
        }

        internal static void Inject(ModItemDirectory directory)
        {
            // Textures and JSON are independent of the sound-loading coroutine.
            foreach (LoadedMod mod in ModLoader.Mods)
                LoadPack(mod);
            Pack[] active = ModLoader.Mods
                .Where(mod => mod.Manifest?.ID != null && mod.IsEnabled && Packs.ContainsKey(mod.Manifest.ID))
                .Select(mod => Packs[mod.Manifest.ID]).Distinct().Where(pack => pack.IsActive).ToArray();

            RemoveNativeDefinitions();
            foreach (Pack pack in active)
                ForEach(pack, pack.Content?.Liquids, "liquid", liquid => AddLiquid(pack, liquid));

            foreach (Pack pack in active)
            {
                foreach (var entry in pack.Factories)
                    AddFactory(directory, pack, entry.Key, entry.Value);
                ForEach(pack, pack.Content?.Items, "item", item => AddItem(directory, pack, item));
            }

            foreach (Pack pack in active)
                ForEach(pack, pack.Content?.FinisherRecipes, "finisher", recipe => AddRecipe(directory, pack, recipe));
            NpcRegistry.Inject(active);
            if (active.Length > 0)
                Log.Log($"Injected {active.Length} pack(s), {InstalledLiquids.Count} liquids, " +
                    $"{InstalledRecipes.Count} finisher recipes.");
        }

        private static void AddFactory(ModItemDirectory dir, Pack pack, string id, Func<GameItem> factory)
        {
            if (dir.Has(id) || DirectoryMaster.Has<GameItem>(id))
            {
                Warn(pack.Manifest.ID, id, "Item ID already exists.");
                return;
            }
            dir.Add(id, () =>
            {
                GameItem result = factory();
                if (result == null)
                    return ItemDirectory.CreateEmptyItem(id);
                result.identifier = id;
                ModHelper.SetSource(result, pack.Manifest.ID, pack.Manifest.Name ?? pack.Manifest.ID);
                return result;
            });
        }

        private static void AddItem(ModItemDirectory dir, Pack pack, ItemDefinition data)
        {
            string id = Qualify(pack.Manifest, data.Id);
            if (string.IsNullOrWhiteSpace(data.Name) && string.IsNullOrWhiteSpace(data.NameKey))
                throw new ArgumentException(id + " needs a name.");
            if (string.IsNullOrWhiteSpace(data.Sprite) || data.Value < 0 || data.ContainerCapacityMl < 0 ||
                data.ContainerCapacityMl > int.MaxValue / 1000 || !AmountsValid(data.CompositionUl) ||
                (data.ContainerCapacityMl > 0 && Sum(data.CompositionUl) > (long)data.ContainerCapacityMl * 1000) ||
                (!string.IsNullOrEmpty(data.ActiveIngredient) && !KnownLiquid(data.ActiveIngredient)))
                throw new ArgumentException(id + " has an invalid sprite, value, container size or composition.");

            AddFactory(dir, pack, id, () =>
            {
                GameItem item = ItemDirectory.CreateEmptyItem(id);
                item.name = Localize(pack, data.NameKey, data.Name);
                item.flavorText = Localize(pack, data.DescriptionKey, data.Description);
                if (string.IsNullOrEmpty(data.VanillaAtlas))
                    item.SetSpriteAndShapeFromMod(pack.Manifest.ID, data.Sprite);
                else
                    item.SetSpriteAndShape(data.VanillaAtlas, data.Sprite);
                if (data.ContainerCapacityMl > 0)
                    WaterHelper.InitLiquidContainerItem(item, data.ContainerCapacityMl, 0, false, false, false, false, 0);
                item.unitValue = data.Value;
                if (!string.IsNullOrEmpty(data.GameItemType))
                    item.SetGameItemType(data.GameItemType);
                foreach (string tag in data.Tags ?? Array.Empty<string>())
                    if (!string.IsNullOrWhiteSpace(tag))
                        item.EnableTag(tag, true);
                if (data.Blendable || data.Soluble || Sum(data.CompositionUl) != 0 || !string.IsNullOrEmpty(data.ActiveIngredient))
                {
                    ChemicalHelper.InitChemItem(item, data.Blendable, data.Soluble);
                    foreach (var component in data.CompositionUl)
                        ChemicalHelper.SetChemContentUL(item, component.Key, component.Value);
                    if (!string.IsNullOrEmpty(data.ActiveIngredient))
                        ChemicalProductHelper.InitChemicalProduct(item, data.ActiveIngredient);
                }
                return item;
            });
        }

        private static void AddLiquid(Pack pack, LiquidDefinition data)
        {
            string id = Qualify(pack.Manifest, data.Id);
            if (Liquid.LiquidDict.ContainsKey(id) || data.ParticleSize < 0 ||
                !Finite(data.FilterResidualFraction) || data.FilterResidualFraction < 0 || data.FilterResidualFraction > 1 ||
                data.FilterDurabilityPerStep <= 0 || data.FilterRemovalUlPerStep <= 0 || data.MetabolismRatePerDay < 0 ||
                data.PurifierResidualBasisPoints < 0 || data.PurifierResidualBasisPoints > 10000 ||
                data.PurifierRemovalUl < 0 || data.Lethality < 0 || !Finite(data.Lethality) ||
                (data.BoilingPointC.HasValue && !Finite(data.BoilingPointC.Value)) || data.ColorWeight < 0 || data.Color == null ||
                data.Color.Length != 6 || !data.Color.All(Uri.IsHexDigit))
                throw new ArgumentException(id + " has a duplicate ID or invalid liquid properties.");
            string display = Localize(pack, data.NameKey, data.Name);
            var liquid = new Liquid
            {
                identifier = id,
                displayName = string.IsNullOrWhiteSpace(display) ? id : display,
                part = "PART_" + id.ToUpperInvariant(),
                currentPart = "CURRENT_PART_" + id.ToUpperInvariant(),
                particleSize = data.ParticleSize,
                filterMinimumPurity = data.FilterResidualFraction,
                filterDurabilityUsage = data.FilterDurabilityPerStep,
                filterVolumeRemoved = data.FilterRemovalUlPerStep,
                isEvaporative = data.BoilingPointC.HasValue,
                boilingPoint = data.BoilingPointC ?? 0,
                lethality = data.Lethality,
                metabolismRatePerDay = data.MetabolismRatePerDay,
                color = data.Color,
                colorMultiplier = data.ColorWeight,
                canBeRemovedByPurifier = data.CanBeRemovedByPurifier,
                baseMaxPurityFromMachine = data.PurifierResidualBasisPoints,
                basePurifierRemoveAmount = data.PurifierRemovalUl
            };
            Liquid.LiquidDict.Add(id, liquid);
            Liquid.Liquids.Add(liquid);
            if (liquid.metabolismRatePerDay > 0)
                Liquid.IngestableLiquids.Add(liquid);
            InstalledLiquids.Add(liquid);
        }

        private static void AddRecipe(ModItemDirectory dir, Pack pack, FinisherDefinition data)
        {
            string id = ResolveItemId(pack, data.OutputItem);
            if ((!dir.Has(id) && !DirectoryMaster.Has<GameItem>(id)) || !KnownLiquid(data.ActiveIngredient) ||
                data.BatchVolumeUl <= 0 || ChemFinisherRecipe.chemFinisherRecipes.Any(recipe => recipe.identifier == id))
                throw new ArgumentException(id + " has an unknown output/active ingredient, invalid batch volume or duplicate recipe.");
            var recipe = new ChemFinisherRecipe
            {
                identifier = id,
                displayName = Localize(pack, data.NameKey, data.Name ?? id),
                requiredVolume = data.BatchVolumeUl,
                isRequireDry = data.RequireDry,
                activeIngredientId = data.ActiveIngredient
            };
            ChemFinisherRecipe.chemFinisherRecipes.Add(recipe);
            InstalledRecipes.Add(recipe);
        }

        private static string ResolveItemId(Pack pack, string item)
        {
            if (!ValidId(item))
                throw new ArgumentException("A valid output item ID is required.");
            return item.Contains(".") ? item : Qualify(pack.Manifest, item);
        }

        internal static IEnumerable<(Pack, PortraitDefinition)> Portraits()
        {
            // ModLoader.Mods is ordered the same way as the game's enabled mod list.
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                string id = mod.Manifest?.ID;
                if (id == null || !Packs.TryGetValue(id, out Pack pack) || !pack.IsActive || pack.Content?.Portraits == null)
                    continue;
                foreach (PortraitDefinition rule in pack.Content.Portraits)
                    if (rule != null && rule.Variants != null)
                        yield return (pack, rule);
            }
        }

        internal static Sprite PortraitSprite(string modId, string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            if (PortraitSprites.TryGetValue((modId, key), out Sprite sprite) && sprite != null)
                return sprite;
            Texture2D texture = GetTexture(modId, key);
            if (texture == null)
                return null;
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0), 32f);
            PortraitSprites[(modId, key)] = sprite;
            return sprite;
        }

        private static Texture2D GetTexture(string modId, string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            LoadedMod mod = ModLoader.Mods.Find(candidate => candidate.Manifest?.ID == modId);
            return mod?.Textures != null && mod.Textures.TryGetValue(key, out Texture2D texture) ? texture : null;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static bool KnownLiquid(string id) => !string.IsNullOrEmpty(id) && Liquid.LiquidDict.ContainsKey(id);
        private static bool AmountsValid(Dictionary<string, int> parts) =>
            parts != null && parts.All(part => part.Value >= 0 && KnownLiquid(part.Key));
        private static long Sum(Dictionary<string, int> parts) => parts.Sum(part => (long)part.Value);
        private static bool ValidId(string id) => !string.IsNullOrWhiteSpace(id) &&
            id.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                c == '.' || c == '_' || c == '-');
        internal static string Localize(Pack pack, string key, string fallback) =>
            string.IsNullOrWhiteSpace(key) ? (fallback ?? "") : ModHelper.GetLocalized(pack.Manifest.ID, key);
        private static void Warn(string owner, string entry, string message) => Log.Warning(owner + " / " + entry + ": " + message);

        private static void ForEach<T>(Pack pack, T[] entries, string name, Action<T> action) where T : class
        {
            if (entries == null)
                return;
            for (int i = 0; i < entries.Length; i++)
            {
                try
                {
                    if (entries[i] == null)
                        throw new ArgumentException("Entry is null.");
                    action(entries[i]);
                }
                catch (Exception error)
                {
                    Warn(pack.Manifest.ID, name + "[" + i + "]", error.Message);
                }
            }
        }

        private static void RemoveNativeDefinitions()
        {
            foreach (ChemFinisherRecipe recipe in InstalledRecipes)
                ChemFinisherRecipe.chemFinisherRecipes.Remove(recipe);
            foreach (Liquid liquid in InstalledLiquids)
            {
                Liquid.Liquids.Remove(liquid);
                Liquid.IngestableLiquids.Remove(liquid);
                if (Liquid.LiquidDict.TryGetValue(liquid.identifier, out Liquid registered) && registered == liquid)
                    Liquid.LiquidDict.Remove(liquid.identifier);
            }
            InstalledRecipes.Clear();
            InstalledLiquids.Clear();
        }

        internal static void Clear()
        {
            RemoveNativeDefinitions();
            Packs.Clear();
            ReadPacks.Clear();
            foreach (Sprite sprite in PortraitSprites.Values)
                if (sprite != null)
                    UnityEngine.Object.Destroy(sprite);
            PortraitSprites.Clear();
        }
    }
}
