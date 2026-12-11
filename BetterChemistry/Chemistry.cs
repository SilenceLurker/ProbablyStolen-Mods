using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace BetterChemistry
{
    public static class Chemistry
    {
        public static int AmountUl(GameItem item, string component)
        {
            if (item == null || component == null || !Liquid.LiquidDict.TryGetValue(component, out Liquid liquid))
                return 0;
            return item.GetTagReadonly(liquid.currentPart).GetInt();
        }

        public static double TemperatureC(GameItem container) => container.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();

        public static int TryReact(string id, GameItem container)
        {
            if (!IsContainer(container))
                return 0;
            foreach (var entry in Processes.Reactions)
                if (entry.Id == id)
                {
                    int batches = ApplyReaction(container, entry.Rule);
                    if (batches > 0)
                        Refresh(container);
                    return batches;
                }
            return 0;
        }

        // The machine supplies its chamber temperature and, optionally, the temperature of the condensate.
        // Call on the game thread, after the machine has checked its power and recipe progress.
        internal static bool CanSeparate(string id, GameItem source, GameItem receiver, double chamberTemperatureC) =>
            PlanSeparation(id, source, receiver, chamberTemperatureC, out _) > 0;

        public static int TrySeparate(string id, GameItem source, GameItem receiver, double chamberTemperatureC,
            double? condensateTemperatureC = null)
        {
            int moved = PlanSeparation(id, source, receiver, chamberTemperatureC, out SeparationDefinition rule);
            if (moved <= 0)
                return 0;
            double incomingTemperature = condensateTemperatureC ?? TemperatureC(source);
            if (!InRange(incomingTemperature, null, null))
                return 0;
            int sourceAmount = AmountUl(source, rule.Component);
            int receiverAmount = AmountUl(receiver, rule.Component);

            ChemicalHelper.HandleReceiveLiquidTemp(receiver, moved, incomingTemperature);
            ChemicalHelper.SetChemContentUL(source, rule.Component, sourceAmount - moved);
            ChemicalHelper.SetChemContentUL(receiver, rule.Component, receiverAmount + moved);
            Refresh(source);
            Refresh(receiver);
            return moved;
        }

        private static int PlanSeparation(string id, GameItem source, GameItem receiver, double chamberC,
            out SeparationDefinition rule)
        {
            rule = null;
            if (id == null || !IsContainer(source) || !IsContainer(receiver) || ReferenceEquals(source, receiver) ||
                Cooling.FrozenUl(source) > 0 || !Processes.GetSeparation(id, out rule) ||
                !InRange(chamberC, rule.MinTemperatureC, rule.MaxTemperatureC))
                return 0;
            foreach (var limit in rule.MaxResidueUl)
                if (AmountUl(source, limit.Key) > limit.Value)
                    return 0;
            int moved = Math.Min(AmountUl(source, rule.Component),
                Math.Min(rule.MaxTransferUl, WaterHelper.GetFreeCapacity(receiver)));
            return moved > 0 && (long)AmountUl(receiver, rule.Component) + moved <= int.MaxValue ? moved : 0;
        }

        internal static void RunAutomatic(GameItem container)
        {
            if (!IsContainer(container))
                return;
            bool changed = false;
            foreach (var entry in Processes.Reactions)
                if (entry.Rule.Automatic)
                    changed |= ApplyReaction(container, entry.Rule) > 0;
            if (changed)
                Refresh(container);
        }

        private static int ApplyReaction(GameItem container, ReactionDefinition rule)
        {
            int batches = PlanReaction(rule, TemperatureC(container), WaterHelper.GetFreeCapacity(container),
                component => AmountUl(container, component), out var updated);
            if (batches == 0)
                return 0;
            foreach (var part in updated)
                ChemicalHelper.SetChemContentUL(container, part.Key, part.Value);
            return batches;
        }

        internal static int PlanReaction(ReactionDefinition rule, double temperature, int freeCapacity,
            Func<string, int> amountUl, out Dictionary<string, int> result)
        {
            result = null;
            if (!InRange(temperature, rule.MinTemperatureC, rule.MaxTemperatureC))
                return 0;
            foreach (var part in rule.RequiresUl)
                if (amountUl(part.Key) < part.Value)
                    return 0;

            int batches = rule.MaxBatches;
            foreach (var part in rule.ConsumeUl)
                if (part.Value > 0)
                    batches = Math.Min(batches, amountUl(part.Key) / part.Value);
            long growth = rule.ProduceUl.Sum(part => (long)part.Value) - rule.ConsumeUl.Sum(part => (long)part.Value);
            if (growth > 0)
                batches = Math.Min(batches, (int)(Math.Max(0, freeCapacity) / growth));
            if (batches <= 0)
                return 0;

            var updated = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var part in rule.ConsumeUl)
                updated[part.Key] = amountUl(part.Key) - part.Value * batches;
            foreach (var part in rule.ProduceUl)
            {
                if (!updated.TryGetValue(part.Key, out int remaining))
                    remaining = amountUl(part.Key);
                long amount = remaining + (long)part.Value * batches;
                if (amount > int.MaxValue)
                    return 0;
                updated[part.Key] = (int)amount;
            }
            result = updated;
            return batches;
        }

        internal static bool IsContainer(GameItem item) => item != null && item.IsTag("LIQUID_CONTAINER_TAG");

        internal static bool InRange(double temperature, double? min, double? max) =>
            !double.IsNaN(temperature) && !double.IsInfinity(temperature) &&
            (!min.HasValue || temperature >= min) && (!max.HasValue || temperature <= max);

        internal static void Refresh(GameItem container)
        {
            if (Cooling.FrozenUl(container) == 0)
                ChemicalHelper.HandleEmptyContainerTemp(container);
            WaterFeatureHelper.OnLiquidChanged(container, false);
            SpriteHelper.UpdateWaterContainerSprite(container);
        }
    }

    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleTemperatureReaction))]
    internal static class ReactionPatch
    {
        private static void Postfix(GameItem container)
        {
            if (!BathRefrigeration.IsCooling(container))
                Chemistry.RunAutomatic(container);
        }
    }
}
