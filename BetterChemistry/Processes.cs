using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyModSupport;
using ProbablyRegistry;

namespace BetterChemistry
{
    public sealed class ChemistryMod : IMod
    {
        private ModManifest manifest;
        private ModLog log;

        public void Init(ModManifest metadata)
        {
            manifest = metadata;
            log = new ModLog(metadata);
            Equipment.Register(metadata);
        }

        public void OnEnable()
        {
            ModHook.OnModItemDirectoryInit += LoadProcesses;
            ModHook.OnGameLoadedEarly += RestoreSupplierContact;
            ModHelper.AddNetworkUpgrade(manifest.ID, SupplierReferral, NetworkUpgradeList.CHEMIST_COST, "引荐",
                () => "化学家 · 设备与耗材",
                () => $"取得化学设备供应商的电话 {SupplierNumber}，可预约设备、耗材与《化学工艺手册》。",
                UnlockSupplierContact, tab: null, iconKey: null, prerequisites: null,
                alreadyBought: () => $"已引荐。拨打 {SupplierNumber} 预约次日到店。");
        }

        public void OnDisable()
        {
            ModHook.OnModItemDirectoryInit -= LoadProcesses;
            ModHook.OnGameLoadedEarly -= RestoreSupplierContact;
            ModHelper.RemoveNetworkUpgrades(manifest.ID);
            Processes.Clear();
        }

        private const string SupplierId = Equipment.Prefix + "equipment_supplier";
        private const string SupplierReferral = Equipment.Prefix + "supplier_referral";
        private const long SupplierNumber = 84126;

        private void UnlockSupplierContact()
        {
            if (!NpcRegistry.SetPhoneUnlocked(SupplierId))
                log.Warning($"无法加入化学设备供应商的电话 {SupplierNumber}。");
        }

        private void RestoreSupplierContact()
        {
            // Migrate the contact that was already unlocked in v0.3.0 saves.
            var contacts = PlayerStore.Instance?.PhoneClientDict;
            if (contacts != null && contacts.TryGetValue(SupplierNumber, out StorePhoneClient phone) &&
                phone?.dialogFuncId == "probably.registry.contact:" + SupplierId)
                NetworkUpgrade.MarkUnlockedSilently(SupplierReferral);

            if (ModHelper.IsNetworkUpgradeUnlocked(SupplierReferral))
                UnlockSupplierContact();
        }

        private void LoadProcesses(ModItemDirectory directory)
        {
            Processes.Clear();
            try
            {
                string json = ModHelper.ReadModFileText(manifest.ID, "chemistry.json");
                if (json == null)
                    return;
                Processes.Configure(manifest, SafeJson.Read<ProcessDefinitions>(json, strict: true));
            }
            catch (Exception error)
            {
                log.Warning("chemistry.json: " + error.Message);
            }
        }
    }

    internal static class Processes
    {
        private static (string Id, ReactionDefinition Rule)[] reactions = Array.Empty<(string, ReactionDefinition)>();
        private static readonly Dictionary<string, SeparationDefinition> separations =
            new Dictionary<string, SeparationDefinition>(StringComparer.Ordinal);

        internal static IEnumerable<(string Id, ReactionDefinition Rule)> Reactions => reactions;

        internal static bool GetSeparation(string id, out SeparationDefinition rule) =>
            separations.TryGetValue(id, out rule);

        internal static void Configure(ModManifest manifest, ProcessDefinitions config)
        {
            if (config == null || config.SchemaVersion != 1 || config.Reactions == null || config.Separations == null)
                throw new ArgumentException("Expected chemistry schemaVersion 1 and arrays of process definitions.");

            var validatedReactions = new Dictionary<string, ReactionDefinition>(StringComparer.Ordinal);
            foreach (ReactionDefinition rule in config.Reactions)
            {
                if (rule == null || rule.MaxBatches <= 0 || !TemperatureBoundsValid(rule.MinTemperatureC, rule.MaxTemperatureC) ||
                    !AmountsValid(rule.RequiresUl) || !AmountsValid(rule.ConsumeUl) || !AmountsValid(rule.ProduceUl) ||
                    !rule.ConsumeUl.Values.Any(amount => amount > 0))
                    throw new ArgumentException("Invalid reaction: " + rule?.Id);
                validatedReactions.Add(ContentRegistry.Qualify(manifest, rule.Id), rule);
            }

            var validatedSeparations = new Dictionary<string, SeparationDefinition>(StringComparer.Ordinal);
            foreach (SeparationDefinition rule in config.Separations)
            {
                if (rule == null || !KnownLiquid(rule.Component) || rule.MaxTransferUl <= 0 ||
                    !TemperatureBoundsValid(rule.MinTemperatureC, rule.MaxTemperatureC) || !AmountsValid(rule.MaxResidueUl))
                    throw new ArgumentException("Invalid separation: " + rule?.Id);
                validatedSeparations.Add(ContentRegistry.Qualify(manifest, rule.Id), rule);
            }

            reactions = validatedReactions.OrderByDescending(entry => entry.Value.Priority)
                .ThenBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => (entry.Key, entry.Value)).ToArray();
            separations.Clear();
            foreach (var entry in validatedSeparations)
                separations.Add(entry.Key, entry.Value);
        }

        internal static void Clear()
        {
            reactions = Array.Empty<(string, ReactionDefinition)>();
            separations.Clear();
        }

        private static bool TemperatureBoundsValid(double? min, double? max) =>
            (!min.HasValue || Chemistry.InRange(min.Value, null, max)) &&
            (!max.HasValue || Chemistry.InRange(max.Value, min, null));

        private static bool AmountsValid(Dictionary<string, int> amounts) =>
            amounts != null && amounts.All(entry => entry.Value >= 0 && KnownLiquid(entry.Key));

        private static bool KnownLiquid(string id) => !string.IsNullOrEmpty(id) && Liquid.LiquidDict.ContainsKey(id);
    }
}
