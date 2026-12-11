using System;
using System.Collections.Generic;

namespace ProbablyRegistry
{
    public sealed class NpcDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string NameKey { get; set; }
        public string Faction { get; set; }
        public string VanillaSprite { get; set; } = "default";
        public string Portrait { get; set; }
        public string OpeningLine { get; set; }
        public string OpeningLineKey { get; set; }
        public int StartingAffinity { get; set; }
        public int AffinityPerPurchase { get; set; }
        public bool WholesaleOnly { get; set; }
        public NpcPhoneDefinition Phone { get; set; }
        public NpcStockTier[] StockTiers { get; set; } = Array.Empty<NpcStockTier>();
        public NpcDiscount[] Discounts { get; set; } = Array.Empty<NpcDiscount>();
    }

    public sealed class NpcPhoneDefinition
    {
        public long Number { get; set; }
        public bool StartsUnlocked { get; set; } = true;
        public int CooldownDays { get; set; }
        public string Greeting { get; set; }
        public string GreetingKey { get; set; }
        public string Confirmation { get; set; }
        public string ConfirmationKey { get; set; }
    }

    public sealed class NpcRequirements
    {
        public int? MinReputation { get; set; }
        public int? MinSpent { get; set; }
        public int? MinAffinity { get; set; }

        internal bool Meets(int? reputation, int spent, int affinity) =>
            (!MinReputation.HasValue || reputation >= MinReputation.Value) &&
            (!MinSpent.HasValue || spent >= MinSpent.Value) &&
            (!MinAffinity.HasValue || affinity >= MinAffinity.Value);
    }

    public sealed class NpcStockTier
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string NameKey { get; set; }
        public NpcRequirements Requires { get; set; }
        public NpcStockItem[] Items { get; set; } = Array.Empty<NpcStockItem>();
    }

    public sealed class NpcStockItem
    {
        public string Item { get; set; }
        public int Quantity { get; set; } = 1;
    }

    public sealed class NpcDiscount
    {
        public int Percent { get; set; }
        public NpcRequirements Requires { get; set; }
    }

    public sealed class NpcOffer
    {
        public string TierId { get; }
        public string Name { get; }
        public int DiscountPercent { get; }
        public IReadOnlyList<NpcStockItem> Items { get; }

        internal NpcOffer(string tierId, string name, int discountPercent, NpcStockItem[] items)
        {
            TierId = tierId;
            Name = name;
            DiscountPercent = discountPercent;
            Items = Array.AsReadOnly(items);
        }
    }
}
