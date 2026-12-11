using System;
using System.Collections.Generic;

namespace ProbablyRegistry
{
    public sealed class ContentPack
    {
        public int SchemaVersion { get; set; }
        public string Cover { get; set; }
        public ItemDefinition[] Items { get; set; } = Array.Empty<ItemDefinition>();
        public PortraitDefinition[] Portraits { get; set; } = Array.Empty<PortraitDefinition>();
        public NpcDefinition[] Npcs { get; set; } = Array.Empty<NpcDefinition>();
        public LiquidDefinition[] Liquids { get; set; } = Array.Empty<LiquidDefinition>();
        public FinisherDefinition[] FinisherRecipes { get; set; } = Array.Empty<FinisherDefinition>();
    }

    public sealed class ItemDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string NameKey { get; set; }
        public string Description { get; set; }
        public string DescriptionKey { get; set; }
        public string Sprite { get; set; }
        public string VanillaAtlas { get; set; }
        public long Value { get; set; }
        public string GameItemType { get; set; }
        public string[] Tags { get; set; } = Array.Empty<string>();
        public int ContainerCapacityMl { get; set; }
        public bool Blendable { get; set; }
        public bool Soluble { get; set; }
        public Dictionary<string, int> CompositionUl { get; set; } = new Dictionary<string, int>();
        public string ActiveIngredient { get; set; }
    }

    public sealed class PortraitDefinition
    {
        public string Original { get; set; }
        public string OriginalPrefix { get; set; }
        public string Faction { get; set; }
        public int Priority { get; set; }
        public PortraitVariant[] Variants { get; set; } = Array.Empty<PortraitVariant>();
    }

    public sealed class PortraitVariant
    {
        public string Texture { get; set; }
        public int Weight { get; set; } = 1;
    }

    public sealed class LiquidDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string NameKey { get; set; }
        public int ParticleSize { get; set; } = 5;
        public double FilterResidualFraction { get; set; }
        public int FilterDurabilityPerStep { get; set; } = 2;
        public int FilterRemovalUlPerStep { get; set; } = 1000;
        public double? BoilingPointC { get; set; }
        public double Lethality { get; set; }
        public int MetabolismRatePerDay { get; set; }
        public string Color { get; set; } = "67aaa5";
        public int ColorWeight { get; set; } = 1;
        public bool CanBeRemovedByPurifier { get; set; }
        public int PurifierResidualBasisPoints { get; set; }
        public int PurifierRemovalUl { get; set; }
    }

    public sealed class FinisherDefinition
    {
        public string OutputItem { get; set; }
        public string Name { get; set; }
        public string NameKey { get; set; }
        public string ActiveIngredient { get; set; }
        public int BatchVolumeUl { get; set; }
        public bool RequireDry { get; set; }
    }

}
