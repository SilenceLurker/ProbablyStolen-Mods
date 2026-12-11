using System;
using System.Collections.Generic;
using HarmonyLib;

namespace BetterChemistry
{
    internal static class Cooling
    {
        private const string IceTag = "BC_UNMELTED_ICE_UL";
        private const string CarryTag = "BC_ICE_HEAT_CARRY";
        private const string CapacityTag = "LIQUID_CONTAINER_CAPACITY";
        private const string TemperatureTag = "CONTAINER_TEMP_TAG";
        private const double WaterHeat = 4.18;
        private const double IceHeat = 2.10;
        private const double FusionHeat = 334;
        // Joules per mL of the fictional reagent. Energy calculations use microlitres throughout.
        private const double SaltCooling = 1450;
        private static readonly HashSet<GameItem> Reserved = new HashSet<GameItem>();

        internal static int FrozenUl(GameItem item) => item == null ? 0 : Math.Max(0, item.GetTagReadonly(IceTag).GetInt());

        internal static bool CanUse(GameItem material, GameItem target)
        {
            if (material == null || material.unitCount < 1 || !Chemistry.IsContainer(target) ||
                !GeneralHelper.IsItemOwned(material) || !GeneralHelper.IsItemOwned(target))
                return false;
            if (material.identifier == Equipment.IceId)
                return WaterHelper.GetFreeCapacity(target) >= Equipment.IceUl;
            return material.identifier == Equipment.SaltId && Chemistry.AmountUl(target, "water") > 0 &&
                Chemistry.AmountUl(material, Equipment.SpentSalt) > 0 &&
                WaterHelper.GetFreeCapacity(target) >= ChemicalHelper.GetTotalVolume(material);
        }

        private static void Use(GameItem material, GameItem target)
        {
            if (!CanUse(material, target))
                return;
            if (material.identifier == Equipment.IceId)
                Update(target, 0, Equipment.IceUl);
            else
            {
                int salt = Chemistry.AmountUl(material, Equipment.SpentSalt);
                foreach (Liquid liquid in Liquid.Liquids)
                {
                    int amount = Chemistry.AmountUl(material, liquid.identifier);
                    if (amount > 0)
                        ChemicalHelper.SetChemContentUL(target, liquid.identifier,
                            Chemistry.AmountUl(target, liquid.identifier) + amount);
                }
                // Salt can bring water to the phase boundary. Ice supplies a separate cooling reserve.
                double available = Math.Max(0, WaterHelper.GetTotalVolume(target) * WaterHeat * Chemistry.TemperatureC(target));
                Update(target, -Math.Min(available, salt * SaltCooling));
                Chemistry.Refresh(target);
            }
            if (material.unitCount > 1)
                material.SetUnitCount(material.unitCount - 1);
            else
                material.Destroy();
        }

        internal static void Exchange(GameItem bath, GameItem sample)
        {
            int bathVolume = WaterHelper.GetTotalVolume(bath);
            int sampleVolume = WaterHelper.GetTotalVolume(sample);
            if (bathVolume <= 0 || sampleVolume <= 0)
                return;
            double difference = Chemistry.TemperatureC(sample) - Chemistry.TemperatureC(bath);
            if (Math.Abs(difference) < 0.01)
                return;
            double energy = 0.35 * WaterHeat * bathVolume * ((double)sampleVolume / (bathVolume + (double)sampleVolume)) * difference;
            Update(bath, energy);
            Update(sample, -energy);
        }

        internal static (int MeltedUl, int FrozenUl, double TemperatureC, double Carry) Plan(
            int liquidUl, double temperatureC, int frozenUl, int newIceUl, double carry, double addedHeat)
        {
            int ice = checked(frozenUl + newIceUl);
            double energy = liquidUl * WaterHeat * temperatureC + addedHeat;
            if (ice == 0)
                return (0, 0, liquidUl == 0 ? temperatureC : energy / (liquidUl * WaterHeat), 0);

            energy += carry - newIceUl * 18 * IceHeat;
            int melted = (int)Math.Min(ice, Math.Floor(Math.Max(0, energy) / FusionHeat));
            int left = ice - melted;
            double remainingHeat = energy - melted * FusionHeat;
            return left > 0 ? (melted, left, 0.0, remainingHeat) :
                (melted, 0, remainingHeat / ((liquidUl + (double)melted) * WaterHeat), 0.0);
        }

        private static void Update(GameItem container, double extraHeat, int newIce = 0)
        {
            int frozen = FrozenUl(container);
            int volume = WaterHelper.GetTotalVolume(container);
            double temperature = Chemistry.TemperatureC(container);
            double carry = container.GetTagReadonly(CarryTag).GetDouble();
            var result = Plan(volume, temperature, frozen, newIce, carry, extraHeat);
            if (result.TemperatureC == temperature && result.FrozenUl == frozen && result.Carry == carry &&
                result.MeltedUl == 0)
                return;
            container.ModifyTag(TemperatureTag, state => state.Enable().SetDouble(result.TemperatureC), true);
            if (frozen != 0 || newIce != 0)
            {
                container.ModifyTag(IceTag, state => state.Enable().SetInt(result.FrozenUl), true);
                container.ModifyTag(CarryTag, state => state.Enable().SetDouble(result.Carry), true);
            }
            if (result.MeltedUl != 0)
            {
                ChemicalHelper.SetChemContentUL(container, "water",
                    Chemistry.AmountUl(container, "water") + result.MeltedUl);
                Chemistry.Refresh(container);
            }
            else
                container.ValidateShapeState();
        }

        private static int? ReserveCapacity(GameItem target)
        {
            int frozen = FrozenUl(target);
            if (frozen == 0 || !Reserved.Add(target))
                return null;
            int capacity = WaterHelper.GetTotalCapacity(target);
            target.ModifyTag(CapacityTag, state => state.Enable().SetInt(Math.Max(0, capacity - frozen)), false);
            return capacity;
        }

        private static void RestoreCapacity(GameItem target, int? capacity)
        {
            if (!capacity.HasValue)
                return;
            target.ModifyTag(CapacityTag, state => state.Enable().SetInt(capacity.Value), false);
            Reserved.Remove(target);
        }

        [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.DissolveInto))]
        private static class DissolvePatch
        {
            private static bool Prefix(GameItem chemicalItem, GameItem liquidContainer, out BathRefrigeration __state)
            {
                __state = BathRefrigeration.BeforeFluidChange(liquidContainer);
                if (chemicalItem?.identifier != Equipment.IceId && chemicalItem?.identifier != Equipment.SaltId)
                    return true;
                Use(chemicalItem, liquidContainer);
                return false;
            }

            private static void Postfix(BathRefrigeration __state) => __state?.AfterFluidChange();
        }

        [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleAmbientTempDrop))]
        private static class MeltPatch
        {
            private static bool Prefix(GameItem container) => !BathRefrigeration.IsCooling(container);

            private static void Postfix(GameItem container)
            {
                int frozen = FrozenUl(container);
                if (frozen == 0 || BathRefrigeration.IsCooling(container))
                    return;
                double roomHeat = WaterHelper.GetTotalVolume(container) > 0 ? 0 : frozen * 2.0;
                Update(container, roomHeat);
            }
        }

        [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.GetFreeCapacity))]
        private static class FreeCapacityPatch
        {
            private static void Postfix(GameItem item, ref int __result)
            {
                if (FrozenUl(item) > 0 && !Reserved.Contains(item))
                    __result = Math.Max(0, __result - FrozenUl(item));
            }
        }

        [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.TransferLiquid))]
        private static class TransferCapacityPatch
        {
            private static void Prefix(GameItem sourceContainer, GameItem targetContainer,
                out (int? Capacity, BathRefrigeration Source, BathRefrigeration Target) __state)
            {
                BathRefrigeration source = BathRefrigeration.BeforeFluidChange(sourceContainer);
                BathRefrigeration target = BathRefrigeration.BeforeFluidChange(targetContainer);
                __state = (ReserveCapacity(targetContainer), source, target);
            }

            private static Exception Finalizer(GameItem targetContainer,
                (int? Capacity, BathRefrigeration Source, BathRefrigeration Target) __state, Exception __exception)
            {
                RestoreCapacity(targetContainer, __state.Capacity);
                __state.Source?.AfterFluidChange();
                if (__state.Target != __state.Source)
                    __state.Target?.AfterFluidChange();
                return __exception;
            }
        }

        [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.AddLiquid))]
        private static class AddCapacityPatch
        {
            private static void Prefix(GameItem waterContainer, out (int? Capacity, BathRefrigeration Cooler) __state)
            {
                BathRefrigeration cooler = BathRefrigeration.BeforeFluidChange(waterContainer);
                __state = (ReserveCapacity(waterContainer), cooler);
            }

            private static Exception Finalizer(GameItem waterContainer,
                (int? Capacity, BathRefrigeration Cooler) __state, Exception __exception)
            {
                RestoreCapacity(waterContainer, __state.Capacity);
                __state.Cooler?.AfterFluidChange();
                return __exception;
            }
        }
    }
}
