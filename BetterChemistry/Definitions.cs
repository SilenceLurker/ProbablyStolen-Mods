using System;
using System.Collections.Generic;

namespace BetterChemistry
{
    public sealed class ProcessDefinitions
    {
        public int SchemaVersion { get; set; }
        public ReactionDefinition[] Reactions { get; set; } = Array.Empty<ReactionDefinition>();
        public SeparationDefinition[] Separations { get; set; } = Array.Empty<SeparationDefinition>();
    }

    public sealed class ReactionDefinition
    {
        public string Id { get; set; }
        public bool Automatic { get; set; } = true;
        public int Priority { get; set; }
        public double? MinTemperatureC { get; set; }
        public double? MaxTemperatureC { get; set; }
        public int MaxBatches { get; set; } = 1;
        public Dictionary<string, int> RequiresUl { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> ConsumeUl { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> ProduceUl { get; set; } = new Dictionary<string, int>();
    }

    public sealed class SeparationDefinition
    {
        public string Id { get; set; }
        public string Component { get; set; }
        public int MaxTransferUl { get; set; }
        public double? MinTemperatureC { get; set; }
        public double? MaxTemperatureC { get; set; }
        public Dictionary<string, int> MaxResidueUl { get; set; } = new Dictionary<string, int>();
    }
}
