using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyModSupport;
using Profile = ProbablyRegistry.NpcRegistry.Profile;

namespace ProbablyRegistry
{
    internal static class NpcVisits
    {
        internal sealed class Appointment
        {
            public int DueDay { get; set; }
            public string TierId { get; set; }
            public string OfferName { get; set; }
            public int DiscountPercent { get; set; }
            public NpcStockItem[] Items { get; set; }

            public NpcOffer ToOffer() => new NpcOffer(TierId, OfferName, DiscountPercent, Items);
        }

        internal static bool TryQueue(string id, string tierId)
        {
            if (!NpcRegistry.TryGetActive(id, out Profile profile) || !PlayerStore.HasInstance)
                return false;
            PlayerStore store = PlayerStore.Instance;
            if (store.storeClientManager == null || IsVisiting(store, id) || ReadAppointment(profile) != null)
                return false;
            NpcOffer offer = ChooseOffer(profile, store, tierId);
            if (RequiresOffer(profile, tierId) && offer == null)
                return false;
            StoreClient visitor = CreateVisitor(profile, offer);
            if (visitor == null)
                return false;
            store.storeClientManager.AddClient(visitor);
            return IsVisiting(store, id);
        }

        internal static bool TrySchedule(string id, string tierId)
        {
            if (!NpcRegistry.TryGetActive(id, out Profile profile) || !PlayerStore.HasInstance || ReadAppointment(profile) != null)
                return false;
            PlayerStore store = PlayerStore.Instance;
            NpcOffer offer = ChooseOffer(profile, store, tierId);
            if (RequiresOffer(profile, tierId) && offer == null)
                return false;

            int today = StoreStation.GetDayCounter();
            if (today < 0 || today == int.MaxValue)
                return false;
            Appointment appointment = SnapshotOffer(offer, today + 1);
            ModHelper.SetModData(ContentRegistry.ModId, NpcRegistry.StateKey(profile, "appointment"),
                SafeJson.Write(appointment));
            var phone = NpcRegistry.GetPhone(profile);
            if (phone != null && phone.cooldownDuration > 0)
                phone.UseService();
            return true;
        }

        internal static Appointment SnapshotOffer(NpcOffer offer, int dueDay) => new Appointment
        {
            DueDay = dueDay,
            TierId = offer?.TierId,
            OfferName = offer?.Name,
            DiscountPercent = offer?.DiscountPercent ?? 0,
            Items = offer?.Items.Select(item => new NpcStockItem { Item = item.Item, Quantity = item.Quantity }).ToArray()
                ?? Array.Empty<NpcStockItem>()
        };

        internal static bool IsDue(Appointment appointment, int today) =>
            appointment != null && appointment.DueDay <= today;

        internal static Appointment ReadAppointment(Profile profile)
        {
            string json = ModHelper.GetModData(ContentRegistry.ModId, NpcRegistry.StateKey(profile, "appointment"), "");
            if (string.IsNullOrEmpty(json))
                return null;
            try
            {
                Appointment appointment = SafeJson.Read<Appointment>(json);
                if (appointment?.Items != null && appointment.DueDay >= 0 && appointment.DiscountPercent >= 0 &&
                    appointment.DiscountPercent <= 100 && appointment.Items.All(item =>
                        item != null && !string.IsNullOrWhiteSpace(item.Item) && item.Quantity > 0))
                    return appointment;
            }
            catch (JsonException error)
            {
                ContentRegistry.Log.Warning(profile.Id + " / appointment: " + error.Message);
            }
            return null;
        }

        internal static StoreClient CreateAppointmentVisitor(Profile profile)
        {
            Appointment appointment = ReadAppointment(profile);
            return IsDue(appointment, StoreStation.GetDayCounter()) ?
                CreateVisitor(profile, appointment.ToOffer()) : null;
        }

        internal static NpcOffer ChooseOffer(Profile profile, PlayerStore store, string tierId)
        {
            if (!profile.Active)
                return null;
            NpcOffer[] offers = NpcRegistry.GetOffers(profile, store);
            return tierId == null ? offers.FirstOrDefault() :
                offers.FirstOrDefault(offer => string.Equals(tierId, offer.TierId, StringComparison.OrdinalIgnoreCase));
        }

        private static bool RequiresOffer(Profile profile, string tierId) =>
            tierId != null || (profile.Definition.StockTiers?.Length ?? 0) > 0;

        internal static StoreClient CreateVisitor(Profile profile, NpcOffer offer)
        {
            if (!profile.Active || !PlayerStore.HasInstance)
                return null;
            try
            {
                bool hasStock = offer?.Items.Count > 0;
                StoreClient client = profile.Factory == null ? new StoreClient
                {
                    displayName = profile.Name,
                    spriteName = profile.Definition.VanillaSprite,
                    dismissable = true,
                    isBargainAvailable = false,
                    clientIntent = hasStock ? StoreClient.ClientIntent.SELL : StoreClient.ClientIntent.DIALOGUE
                } : profile.Factory();
                if (client == null)
                    return null;

                client.identifier = profile.Id;
                ModHelper.SetClientSource(client, profile.Owner.Manifest.ID);
                if (!string.IsNullOrWhiteSpace(profile.Definition.Faction))
                    client.clientFaction = profile.Definition.Faction;
                if (NpcRegistry.GetPortrait(profile.Id) != null)
                    client.spriteName = profile.Id;
                if (client.mainDialogue == null)
                {
                    string line = ContentRegistry.Localize(profile.Owner, profile.Definition.OpeningLineKey,
                        profile.Definition.OpeningLine ?? "你好。");
                    client.mainDialogue = new Dialogue().SetText(client.displayName, line);
                }
                client.onItemSold += (_, paid) => NpcRegistry.RecordPurchase(profile, paid);

                if (hasStock)
                {
                    if (offer.DiscountPercent > 0 || profile.Definition.WholesaleOnly)
                        client.SetWholesale(offer.DiscountPercent);
                    if (profile.Definition.WholesaleOnly)
                        client.isRegularSellDisable = true;
                    AttachStock(client.mainDialogue, offer.Items);
                }
                if (profile.Factory == null)
                    client.CompleteClientCreation(false);
                return client;
            }
            catch (Exception error)
            {
                ContentRegistry.Log.Warning($"{profile.Id} / NPC factory: {error.Message}");
                return null;
            }
        }

        private static void AttachStock(Dialogue dialogue, IReadOnlyList<NpcStockItem> items)
        {
            bool stocked = false;
            dialogue.endAction += () =>
            {
                if (stocked || !PlayerStore.HasInstance)
                    return;
                stocked = true;
                foreach (NpcStockItem item in items)
                {
                    if (!DirectoryMaster.Has<GameItem>(item.Item))
                        continue;
                    for (int i = 0; i < item.Quantity; i++)
                        if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(item.Item, false, false, false, 0))
                            break;
                }
            };
        }

        private static bool IsVisiting(PlayerStore store, string id) =>
            store.currentClientInstance?.GetClientBlueprint()?.identifier == id ||
            store.storeClientManager?.clientStack.Any(client => client?.identifier == id) == true;

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.HandleFutureClientQueue))]
        private static class FutureVisitPatch
        {
            private static void Prefix(PlayerStore __instance, out List<Profile> __state)
            {
                __state = null;
                if (NpcRegistry.Profiles.Count == 0 || __instance.storeClientManager == null)
                    return;
                NpcRegistry.SyncPhones();
                int today = StoreStation.GetDayCounter();
                foreach (Profile profile in NpcRegistry.Profiles.Values)
                {
                    if (!profile.Active || IsVisiting(__instance, profile.Id))
                        continue;
                    Appointment appointment = ReadAppointment(profile);
                    if (!IsDue(appointment, today))
                        continue;
                    if (!__instance.futurStoreClientIdQueue.Contains(profile.AppointmentKey))
                        __instance.QueueFuturClient(profile.AppointmentKey, 0);
                    if (__instance.futurStoreClientIdQueue.Contains(profile.AppointmentKey))
                    {
                        if (__state == null)
                            __state = new List<Profile>();
                        __state.Add(profile);
                    }
                }
            }

            private static void Postfix(PlayerStore __instance, List<Profile> __state)
            {
                if (__state == null)
                    return;
                foreach (Profile profile in __state)
                    if (IsVisiting(__instance, profile.Id))
                        ModHelper.RemoveModData(ContentRegistry.ModId, NpcRegistry.StateKey(profile, "appointment"));
            }
        }
    }
}
