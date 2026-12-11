using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace ProbablyRegistry
{
    internal static class Portraits
    {
        private static readonly System.Random Random = new System.Random();
        private static readonly ConditionalWeakTable<StoreClient, Choice> VisitChoices =
            new ConditionalWeakTable<StoreClient, Choice>();

        private sealed class Choice
        {
            public ContentRegistry.Pack Pack;
            public Sprite Sprite;
        }

        internal static Sprite ForKey(string key) => Choose(key, null, true)?.Sprite;

        internal static void UpdateCounter(PlayerStore store)
        {
            StoreClient client = store?.currentClientInstance?.GetClientBlueprint();
            if (client == null || string.IsNullOrEmpty(client.spriteName) || StoreClientMono.Instance == null ||
                StoreClientMono.Instance.image == null)
                return;
            if (!VisitChoices.TryGetValue(client, out Choice choice) || !choice.Pack.IsActive || choice.Sprite == null)
            {
                VisitChoices.Remove(client);
                choice = Choose(client.spriteName, client.clientFaction, false);
                if (choice != null)
                    VisitChoices.Add(client, choice);
            }
            if (choice != null)
                StoreClientMono.Instance.image.sprite = choice.Sprite;
        }

        private static Choice Choose(string key, string faction, bool exactOnly)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            ContentRegistry.Pack pack = null;
            List<(Sprite, int)> variants = null;
            int priority = int.MinValue;
            bool exact = false;
            foreach (var entry in ContentRegistry.Portraits())
            {
                PortraitDefinition rule = entry.Item2;
                bool isExact = !string.IsNullOrEmpty(rule.Original);
                if (isExact && rule.Original != key)
                    continue;
                if (!isExact && (exactOnly ||
                    (string.IsNullOrEmpty(rule.Faction) && string.IsNullOrEmpty(rule.OriginalPrefix))))
                    continue;
                if (!string.IsNullOrEmpty(rule.Faction) && rule.Faction != faction)
                    continue;
                if (!string.IsNullOrEmpty(rule.OriginalPrefix) && !key.StartsWith(rule.OriginalPrefix, StringComparison.Ordinal))
                    continue;
                if (pack != null && (exact && !isExact || exact == isExact && rule.Priority < priority))
                    continue;

                var available = new List<(Sprite, int)>();
                foreach (PortraitVariant variant in rule.Variants)
                {
                    if (variant == null || variant.Weight <= 0)
                        continue;
                    Sprite sprite = ContentRegistry.PortraitSprite(entry.Item1.Manifest.ID, variant.Texture);
                    if (sprite != null)
                        available.Add((sprite, variant.Weight));
                }
                if (available.Count == 0)
                    continue;
                pack = entry.Item1;
                variants = available;
                exact = isExact;
                priority = rule.Priority;
            }
            if (variants == null)
                return null;
            if (exact || variants.Count == 1)
                return new Choice { Pack = pack, Sprite = variants[0].Item1 };

            long total = 0;
            foreach (var variant in variants)
                total += variant.Item2;
            double roll = Random.NextDouble() * total;
            foreach (var variant in variants)
            {
                roll -= variant.Item2;
                if (roll < 0)
                    return new Choice { Pack = pack, Sprite = variant.Item1 };
            }
            return new Choice { Pack = pack, Sprite = variants[variants.Count - 1].Item1 };
        }
    }

    [HarmonyPatch(typeof(SpriteDict), nameof(SpriteDict.GetSprite))]
    internal static class ExactPortraitPatch
    {
        private static bool Prefix(string key, ref Sprite __result)
        {
            Sprite portrait = NpcRegistry.GetPortrait(key);
            if (portrait == null)
                return true;
            __result = portrait;
            return false;
        }

        private static void Postfix(string key, ref Sprite __result)
        {
            Sprite replacement = Portraits.ForKey(key);
            if (replacement != null)
                __result = replacement;
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.GetNextClient))]
    internal static class CounterPortraitPatch
    {
        private static void Postfix(PlayerStore __instance) => Portraits.UpdateCounter(__instance);
    }

    [HarmonyPatch(typeof(MapUIManager), nameof(MapUIManager.ActivateClientOutsideStore))]
    internal static class OutsidePortraitPatch
    {
        private static void Postfix() => Portraits.UpdateCounter(PlayerStore.Instance);
    }
}
