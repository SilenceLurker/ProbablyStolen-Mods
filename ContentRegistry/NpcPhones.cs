using System;
using HarmonyLib;
using Profile = ProbablyRegistry.NpcRegistry.Profile;

namespace ProbablyRegistry
{
    internal static class NpcPhones
    {
        internal static Dialogue BuildDialog(Profile profile, StorePhoneClient phone)
        {
            if (!profile.Active)
                return null;
            string name = profile.Name;
            if (profile.PhoneDialog != null)
            {
                try
                {
                    Dialogue custom = profile.PhoneDialog(phone);
                    if (custom != null)
                        return custom;
                }
                catch (Exception error)
                {
                    ContentRegistry.Log.Warning($"{profile.Id} / phone dialogue: {error.Message}");
                }
            }
            if (NpcRegistry.HasAppointment(profile.Id))
                return new Dialogue().SetText(name, "已经约好了，开店后见。");
            if (phone.phoneState == StorePhoneClient.PhoneState.Cooldown || phone.currentCooldown > 0)
                return new Dialogue().SetText(name, "这次还来不了，晚些再联系。");

            string greeting = ContentRegistry.Localize(profile.Owner, profile.Definition.Phone.GreetingKey,
                profile.Definition.Phone.Greeting ?? "要预约见面吗？");
            var dialogue = new Dialogue().SetText(name, greeting);
            foreach (NpcOffer offer in NpcRegistry.GetOffers(profile.Id))
            {
                string label = offer.DiscountPercent > 0
                    ? $"{offer.Name}（批发减 {offer.DiscountPercent}%）"
                    : offer.Name;
                AddAppointmentOption(dialogue, profile, offer.TierId, label);
            }
            if ((profile.Definition.StockTiers?.Length ?? 0) == 0)
                AddAppointmentOption(dialogue, profile, null, "约明天来店");
            if (!dialogue.HasChoices())
                return new Dialogue().SetText(name, "目前没有可以预约的货单。");
            return dialogue.AddChoice(DirectoryMaster.Item("$", true), "挂断", "",
                new Dialogue().SetText(name, "回头见。"), null, null);
        }

        private static void AddAppointmentOption(Dialogue dialogue, Profile profile, string tierId, string label)
        {
            string name = profile.Name;
            string confirmation = ContentRegistry.Localize(profile.Owner, profile.Definition.Phone.ConfirmationKey,
                profile.Definition.Phone.Confirmation ?? "约好了，明天开店后见。");
            var response = new Dialogue().SetText(name, confirmation);
            dialogue.AddChoice(DirectoryMaster.Item("$", true), label, "预约明天到店", response, () =>
            {
                if (!NpcRegistry.TryScheduleNpc(profile.Id, tierId))
                    response.SetText(name, "这次没能约上，请稍后再试。");
            }, null);
        }

        [HarmonyPatch(typeof(StorePhoneClient), nameof(StorePhoneClient.GetLocalizedDisplayName))]
        private static class ContactNamePatch
        {
            private static bool Prefix(StorePhoneClient __instance, ref string __result)
            {
                string key = __instance.dialogFuncId;
                if (key == null || !key.StartsWith(NpcRegistry.PhoneKeyPrefix, System.StringComparison.Ordinal) ||
                    !NpcRegistry.TryGetActive(key.Substring(NpcRegistry.PhoneKeyPrefix.Length), out Profile profile))
                    return true;
                __result = profile.Name;
                return false;
            }
        }
    }
}
