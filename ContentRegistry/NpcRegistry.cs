using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProbablyRegistry
{
    public static class NpcRegistry
    {
        internal const string PhoneKeyPrefix = "probably.registry.contact:";
        internal static readonly Dictionary<string, Profile> Profiles = new Dictionary<string, Profile>(StringComparer.Ordinal);
        private static readonly Dictionary<long, Profile> PhoneNumbers = new Dictionary<long, Profile>();
        private static readonly HashSet<long> WarnedNumberConflicts = new HashSet<long>();

        internal sealed class Profile
        {
            public ContentRegistry.Pack Owner;
            public string Id;
            public NpcDefinition Definition;
            public Func<StoreClient> Factory;
            public Func<StorePhoneClient, Dialogue> PhoneDialog;
            public Func<StoreClient> NativeFactory;
            public Func<StoreClient> NativeAppointmentFactory;
            public Func<StorePhoneClient, Dialogue> NativePhoneDialog;
            public bool Active => Owner.IsActive;
            public string Name => ContentRegistry.Localize(Owner, Definition.NameKey, Definition.Name ?? Id);
            public string PhoneKey => PhoneKeyPrefix + Id;
            public string AppointmentKey => "probably.registry.appointment:" + Id;
        }

        public static void RegisterNpcFactory(ModManifest owner, string localId, Func<StoreClient> factory)
        {
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));
            ContentRegistry.GetPack(owner).NpcFactories.Add(ContentRegistry.Qualify(owner, localId), factory);
        }

        // Provide the phone number and unlock settings in the corresponding NpcDefinition.
        public static void RegisterPhoneDialog(ModManifest owner, string localNpcId, Func<StorePhoneClient, Dialogue> factory)
        {
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));
            ContentRegistry.GetPack(owner).PhoneDialogs.Add(ContentRegistry.Qualify(owner, localNpcId), factory);
        }

        public static IReadOnlyList<NpcOffer> GetOffers(string npcId)
        {
            if (!TryGetActive(npcId, out Profile profile) || !PlayerStore.HasInstance)
                return Array.Empty<NpcOffer>();
            return GetOffers(profile, PlayerStore.Instance);
        }

        public static int GetSpent(string npcId) =>
            TryGetActive(npcId, out Profile profile) && PlayerStore.HasInstance ? StateInt(profile, "spent", 0) : 0;

        public static int GetAffinity(string npcId) =>
            TryGetActive(npcId, out Profile profile) && PlayerStore.HasInstance ?
                StateInt(profile, "affinity", profile.Definition.StartingAffinity) : 0;

        public static bool ChangeAffinity(string npcId, int delta)
        {
            if (!TryGetActive(npcId, out Profile profile) || !PlayerStore.HasInstance)
                return false;
            AddState(profile, "affinity", delta, profile.Definition.StartingAffinity);
            return true;
        }

        public static bool SetPhoneUnlocked(string npcId, bool unlocked = true)
        {
            if (!TryGetActive(npcId, out Profile profile) || !PlayerStore.HasInstance || !HasRegisteredPhone(profile))
                return false;
            ModHelper.SetModDataBool(ContentRegistry.ModId, StateKey(profile, "phone_unlocked"), unlocked);
            SyncPhones();
            return !unlocked || GetPhone(profile) != null;
        }

        public static bool TryQueueNpc(string npcId, string tierId = null) => NpcVisits.TryQueue(npcId, tierId);
        public static bool TryScheduleNpc(string npcId, string tierId = null) => NpcVisits.TrySchedule(npcId, tierId);
        public static bool HasAppointment(string npcId) =>
            TryGetActive(npcId, out Profile profile) && PlayerStore.HasInstance && NpcVisits.ReadAppointment(profile) != null;

        internal static void Inject(ContentRegistry.Pack[] packs)
        {
            Clear();
            foreach (ContentRegistry.Pack owner in packs)
            {
                foreach (NpcDefinition data in owner.Content?.Npcs ?? Array.Empty<NpcDefinition>())
                    TryAdd(owner, data, null);
                foreach (string id in owner.NpcFactories.Keys)
                    if (!Profiles.ContainsKey(id))
                        TryAdd(owner, new NpcDefinition(), id);
            }
            if (Profiles.Count > 0)
                ContentRegistry.Log.Log($"Registered {Profiles.Count} NPC(s) and {PhoneNumbers.Count} phone contact(s).");
        }

        private static void TryAdd(ContentRegistry.Pack owner, NpcDefinition data, string factoryId)
        {
            string id = factoryId;
            try
            {
                if (data == null)
                    throw new ArgumentException("NPC definition is null.");
                id = id ?? ContentRegistry.Qualify(owner.Manifest, data.Id);
                owner.NpcFactories.TryGetValue(id, out Func<StoreClient> factory);
                owner.PhoneDialogs.TryGetValue(id, out Func<StorePhoneClient, Dialogue> customPhoneDialog);
                if (factory == null && string.IsNullOrWhiteSpace(data.Name) && string.IsNullOrWhiteSpace(data.NameKey))
                    throw new ArgumentException("NPC needs a name or a C# factory.");
                ValidateTiers(owner, data);
                var profile = new Profile { Owner = owner, Id = id, Definition = data, Factory = factory, PhoneDialog = customPhoneDialog };
                if (Profiles.ContainsKey(id) || StoreClientListDict.storeClientDict.ContainsKey(id) ||
                    StoreClientListDict.storeClientDict.ContainsKey(profile.AppointmentKey))
                    throw new ArgumentException("NPC ID is already registered.");

                profile.NativeFactory = () => NpcVisits.CreateVisitor(profile, NpcVisits.ChooseOffer(profile, PlayerStore.Instance, null));
                profile.NativeAppointmentFactory = () => NpcVisits.CreateAppointmentVisitor(profile);
                StoreClientListDict.storeClientDict.Add(id, profile.NativeFactory);
                StoreClientListDict.storeClientDict.Add(profile.AppointmentKey, profile.NativeAppointmentFactory);
                Profiles.Add(id, profile);
                if (data.Phone != null)
                    AddPhone(profile);
            }
            catch (Exception error)
            {
                ContentRegistry.Log.Warning($"{owner.Manifest.ID} / NPC {id ?? data?.Id}: {error.Message}");
            }
        }

        private static void ValidateTiers(ContentRegistry.Pack owner, NpcDefinition data)
        {
            var tiers = new HashSet<string>(StringComparer.Ordinal);
            foreach (NpcStockTier tier in data.StockTiers ?? Array.Empty<NpcStockTier>())
            {
                if (tier == null || !tiers.Add(ContentRegistry.Qualify(owner.Manifest, tier.Id)) ||
                    tier.Requires?.MinSpent < 0 || tier.Items == null || tier.Items.Length == 0 ||
                    tier.Items.Any(item => item == null || string.IsNullOrWhiteSpace(item.Item) || item.Quantity <= 0))
                    throw new ArgumentException("Invalid or duplicate stock tier: " + tier?.Id);
            }
            if (data.AffinityPerPurchase < 0 || (data.Discounts ?? Array.Empty<NpcDiscount>()).Any(discount =>
                discount == null || discount.Percent < 0 || discount.Percent > 100 || discount.Requires?.MinSpent < 0))
                throw new ArgumentException("Invalid affinity increment or wholesale discount.");
        }

        internal static NpcOffer[] GetOffers(Profile profile, PlayerStore store)
        {
            if (store == null)
                return Array.Empty<NpcOffer>();
            int? reputation = store.storeReputations?.FirstOrDefault(rep => rep.factionId == profile.Definition.Faction)
                ?.GetReputation();
            int spent = StateInt(profile, "spent", 0);
            int affinity = StateInt(profile, "affinity", profile.Definition.StartingAffinity);
            int discount = SelectDiscount(profile.Definition.Discounts, reputation, spent, affinity);

            return (profile.Definition.StockTiers ?? Array.Empty<NpcStockTier>())
                .Where(tier => tier.Requires == null || tier.Requires.Meets(reputation, spent, affinity))
                .Select(tier => new NpcOffer(tier.Id.ToLowerInvariant(), ContentRegistry.Localize(profile.Owner, tier.NameKey, tier.Name ?? tier.Id),
                    discount, tier.Items.Select(stock => new NpcStockItem
                    {
                        Item = ResolveItem(profile, stock.Item),
                        Quantity = stock.Quantity
                    }).ToArray()))
                .Where(offer => offer.Items.All(item => DirectoryMaster.Has<GameItem>(item.Item))).ToArray();
        }

        internal static int SelectDiscount(NpcDiscount[] discounts, int? reputation, int spent, int affinity) =>
            (discounts ?? Array.Empty<NpcDiscount>())
                .Where(discount => discount.Requires == null || discount.Requires.Meets(reputation, spent, affinity))
                .Select(discount => discount.Percent).DefaultIfEmpty(0).Max();

        private static string ResolveItem(Profile profile, string id)
        {
            if (id.Contains("."))
                return id;
            string qualified = profile.Owner.Manifest.ID.ToLowerInvariant() + "." + id.ToLowerInvariant();
            return DirectoryMaster.Has<GameItem>(qualified) ? qualified : id;
        }

        internal static bool TryGetActive(string id, out Profile profile)
        {
            profile = null;
            return id != null && Profiles.TryGetValue(id, out profile) && profile.Active;
        }

        internal static Sprite GetPortrait(string id) =>
            TryGetActive(id, out Profile profile) ? ContentRegistry.PortraitSprite(profile.Owner.Manifest.ID, profile.Definition.Portrait) : null;

        internal static void RecordPurchase(Profile profile, int paid)
        {
            if (paid <= 0 || !profile.Active || !PlayerStore.HasInstance)
                return;
            AddState(profile, "spent", paid, 0);
            StorePhoneClient phone = GetPhone(profile);
            if (phone != null)
                phone.amountSpent = StateInt(profile, "spent", 0);
            if (profile.Definition.AffinityPerPurchase != 0)
                AddState(profile, "affinity", profile.Definition.AffinityPerPurchase, profile.Definition.StartingAffinity);
        }

        private static void AddState(Profile profile, string suffix, int delta, int fallback)
        {
            long next = (long)StateInt(profile, suffix, fallback) + delta;
            ModHelper.SetModDataInt(ContentRegistry.ModId, StateKey(profile, suffix), (int)Math.Clamp(next, int.MinValue, int.MaxValue));
        }

        private static int StateInt(Profile profile, string suffix, int fallback) =>
            ModHelper.GetModDataInt(ContentRegistry.ModId, StateKey(profile, suffix), fallback);

        internal static string StateKey(Profile profile, string suffix) => "npc:" + profile.Id + ":" + suffix;

        private static bool HasRegisteredPhone(Profile profile) =>
            profile.Definition.Phone != null && PhoneNumbers.TryGetValue(profile.Definition.Phone.Number, out Profile owner) && owner == profile;

        private static void AddPhone(Profile profile)
        {
            NpcPhoneDefinition data = profile.Definition.Phone;
            if (data.Number < 1 || data.Number > 999999999 || data.CooldownDays < 0 || PhoneNumbers.ContainsKey(data.Number) ||
                PhoneClientList.DialogFuncs.ContainsKey(profile.PhoneKey))
                throw new ArgumentException("Invalid or occupied phone number: " + data.Number);
            profile.NativePhoneDialog = phone => NpcPhones.BuildDialog(profile, phone);
            PhoneClientList.DialogFuncs.Add(profile.PhoneKey, profile.NativePhoneDialog);
            PhoneNumbers.Add(data.Number, profile);
        }

        internal static void OnNewGame(string scenario) => SyncPhones();

        internal static void SyncPhones()
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance.PhoneClientDict == null)
                return;
            var contacts = PlayerStore.Instance.PhoneClientDict;
            foreach (var entry in contacts.ToArray())
            {
                string key = entry.Value?.dialogFuncId;
                if (key != null && key.StartsWith(PhoneKeyPrefix, StringComparison.Ordinal) &&
                    (!PhoneNumbers.TryGetValue(entry.Key, out Profile owner) || !owner.Active || owner.PhoneKey != key || !PhoneUnlocked(owner)))
                    contacts.Remove(entry.Key);
            }
            foreach (var entry in PhoneNumbers)
            {
                Profile profile = entry.Value;
                if (!profile.Active || !PhoneUnlocked(profile))
                    continue;
                if (contacts.TryGetValue(entry.Key, out StorePhoneClient existing))
                {
                    if (existing?.dialogFuncId != profile.PhoneKey)
                    {
                        if (WarnedNumberConflicts.Add(entry.Key))
                            ContentRegistry.Log.Warning($"{profile.Id} / phone: number {entry.Key} is already in use in this store.");
                        continue;
                    }
                    existing.cooldownDuration = profile.Definition.Phone.CooldownDays;
                    existing.amountSpent = StateInt(profile, "spent", 0);
                }
                else
                {
                    contacts.Add(entry.Key, new StorePhoneClient
                    {
                        displayName = profile.Name,
                        dialogFuncId = profile.PhoneKey,
                        phoneState = StorePhoneClient.PhoneState.Regular,
                        dialedBefore = true,
                        amountSpent = StateInt(profile, "spent", 0),
                        cooldownDuration = profile.Definition.Phone.CooldownDays
                    });
                }
            }
        }

        private static bool PhoneUnlocked(Profile profile) =>
            ModHelper.GetModDataBool(ContentRegistry.ModId, StateKey(profile, "phone_unlocked"), profile.Definition.Phone.StartsUnlocked);

        internal static StorePhoneClient GetPhone(Profile profile)
        {
            long? number = profile.Definition.Phone?.Number;
            return number.HasValue && PlayerStore.Instance.PhoneClientDict != null &&
                PlayerStore.Instance.PhoneClientDict.TryGetValue(number.Value, out StorePhoneClient phone) &&
                phone.dialogFuncId == profile.PhoneKey ? phone : null;
        }

        internal static void Clear(bool removeRunContacts = false)
        {
            if (removeRunContacts && PlayerStore.HasInstance && PlayerStore.Instance.PhoneClientDict != null)
            {
                var contacts = PlayerStore.Instance.PhoneClientDict;
                foreach (var contact in contacts.ToArray())
                    if (contact.Value?.dialogFuncId?.StartsWith(PhoneKeyPrefix, StringComparison.Ordinal) == true)
                        contacts.Remove(contact.Key);
            }
            foreach (Profile profile in Profiles.Values)
            {
                RemoveFactory(profile.Id, profile.NativeFactory);
                RemoveFactory(profile.AppointmentKey, profile.NativeAppointmentFactory);
                if (profile.NativePhoneDialog != null &&
                    PhoneClientList.DialogFuncs.TryGetValue(profile.PhoneKey, out var callback) && callback == profile.NativePhoneDialog)
                    PhoneClientList.DialogFuncs.Remove(profile.PhoneKey);
            }
            Profiles.Clear();
            PhoneNumbers.Clear();
            WarnedNumberConflicts.Clear();
        }

        private static void RemoveFactory(string key, Func<StoreClient> factory)
        {
            if (StoreClientListDict.storeClientDict.TryGetValue(key, out var registered) && registered == factory)
                StoreClientListDict.storeClientDict.Remove(key);
        }
    }
}
