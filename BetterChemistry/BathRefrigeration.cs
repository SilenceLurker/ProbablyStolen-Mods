using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace BetterChemistry
{
    internal sealed class BathRefrigeration
    {
        private const string TargetTag = "BC_BATH_TARGET_C";
        private const string CreditTag = "BC_BATH_PAID_KJ";
        private const double RoomC = 26;
        private const double WaterHeat = 4.18;
        private static readonly int[] MinTemperatures = { 26, 26, 0, -18, -18 };
        private static readonly int[] PowerWatts = { 0, 80, 120, 180, 380 };
        private static readonly double[] Efficiency = { 0, 0.8, 0.72, 0.65, 0.55 };
        private static readonly ConditionalWeakTable<GameItem, BathRefrigeration> Baths =
            new ConditionalWeakTable<GameItem, BathRefrigeration>();
        private static readonly ConditionalWeakTable<GameInventory, BathRefrigeration> Slots =
            new ConditionalWeakTable<GameInventory, BathRefrigeration>();

        private readonly GameItem bath;
        private readonly GameSlotInventory sample;
        private readonly GameSlotInventory battery;
        private readonly GameSlotInventory plate;
        private readonly GameSlotInventory[] modules;
        private double? startedAt;
        private bool settling;

        internal BathRefrigeration(GameItem bath, GameSlotInventory sample, GameSlotInventory battery,
            GameSlotInventory plate, GameSlotInventory[] modules)
        {
            this.bath = bath;
            this.sample = sample;
            this.battery = battery;
            this.plate = plate;
            this.modules = modules;
            Baths.Add(bath, this);

            Bind(sample);
            Bind(plate);
            Bind(battery, clearCredit: true);
            foreach (GameSlotInventory module in modules)
                Bind(module);
            bath.onLoaded += _ => Start();
        }

        internal int Level => plate.childItem == null ? 0 : modules.Count(slot => slot.childItem != null);

        private int Target(int level) => bath.IsTag(TargetTag)
            ? Math.Clamp(bath.GetTagReadonly(TargetTag).GetInt(), MinTemperatures[level], (int)RoomC)
            : MinTemperatures[level];

        private double Credit
        {
            get => Math.Clamp(bath.GetTagReadonly(CreditTag).GetDouble(), 0, 1);
            set => bath.ModifyTag(CreditTag, tag => tag.Enable().SetDouble(value), false);
        }

        internal static bool IsStoredBattery(GameItem item) => item != null && item.IsTag("power_source_item") &&
            !CurrentConverterHelper.IsCurrentConverter(item) && !HypertechBatteryHelper.IsHypertechBattery(item);

        private int AvailableEnergy => !IsStoredBattery(battery.childItem) ? 0 :
            PowerHelper.GetAvailableEnergyFromItem(battery.childItem, false);

        internal string Status
        {
            get
            {
                int level = Level;
                if (level == 0)
                    return "0 级 · 自然换热";
                string state = startedAt.HasValue ? "等待结算" : AvailableEnergy > 0 ? "外槽需注水，内槽需装样品" : "电量不足";
                return $"{level} 级 · 设定 {Target(level)}°C · {PowerWatts[level]} W · {state}";
            }
        }

        private void Bind(GameSlotInventory slot, bool clearCredit = false)
        {
            Slots.Add(slot, this);
            slot.onSlotRemoveItemFunc += (_, __, ___) => Settle();
            slot.onSlotRemoveItemEndFunc += (_, __, ___) =>
            {
                if (clearCredit)
                    Credit = 0;
                Start();
            };
            slot.onSlotAddItemEndFunc += (_, __, ___) => Start();
        }

        internal void AdjustTarget(int degrees)
        {
            int level = Level;
            if (level < 2)
                return;
            Settle();
            int target = Math.Clamp(Target(level) + degrees, MinTemperatures[level], (int)RoomC);
            bath.ModifyTag(TargetTag, tag => tag.Enable().SetInt(target), false);
            Start();
        }

        private bool CanRun() => Level > 0 && IsStoredBattery(battery.childItem) && (AvailableEnergy > 0 || Credit > 0) &&
            Chemistry.AmountUl(bath, "water") > 0 && sample.childItem != null &&
            WaterHelper.GetTotalVolume(sample.childItem) > 0;

        private void Start() => startedAt = CanRun() ? (double?)Time.timeAsDouble : null;

        internal void UpdatePassive()
        {
            if (startedAt.HasValue)
                return;
            Start();
            if (!startedAt.HasValue && sample.childItem != null)
                Cooling.Exchange(bath, sample.childItem);
        }

        internal void Settle()
        {
            if (settling || !startedAt.HasValue)
                return;
            double elapsed = Time.timeAsDouble - startedAt.Value;
            startedAt = null;
            settling = true;
            try
            {
                int level = Level;
                if (level == 0 || elapsed <= 0 || sample.childItem == null || battery.childItem == null)
                    return;

                GameItem target = sample.childItem;
                int goal = Target(level);
                double bathGoal = Cooling.FrozenUl(bath) > 0 ? Math.Max(0, goal) : goal;
                double sampleGoal = Cooling.FrozenUl(target) > 0 ? Math.Max(0, goal) : goal;
                int bathVolume = WaterHelper.GetTotalVolume(bath);
                int sampleVolume = WaterHelper.GetTotalVolume(target);
                double bathHeat = HeatToRemove(bathVolume, Chemistry.TemperatureC(bath), bathGoal);
                double sampleHeat = HeatToRemove(sampleVolume, Chemistry.TemperatureC(target), sampleGoal);
                var result = Plan(level, elapsed, bathHeat + sampleHeat, Credit, AvailableEnergy,
                    Math.Min(bathVolume, sampleVolume));
                if (result.Fraction <= 0)
                    return;

                if (result.DebitKj > 0 && !PowerHelper.DrawPowerSource(battery.childItem, result.DebitKj))
                    return;
                Credit = result.CreditKj;
                if (bathHeat > 0)
                    Cool(bath, bathGoal, result.Fraction);
                if (sampleHeat > 0)
                    Cool(target, sampleGoal, result.Fraction);
            }
            finally
            {
                settling = false;
                Start();
            }
        }

        private static double HeatToRemove(int volumeUl, double currentC, double goalC) =>
            Math.Max(0, currentC - goalC) * volumeUl * WaterHeat / 1_000_000.0;

        internal static (double Fraction, int DebitKj, double CreditKj) Plan(
            int level, double elapsedSeconds, double heatKj, double creditKj, int availableKj, int minimumVolumeUl)
        {
            if (level <= 0 || level >= PowerWatts.Length || elapsedSeconds <= 0 || heatKj <= 0)
                return (0, 0, creditKj);

            double inputPerSecond = PowerWatts[level] / 1000.0;
            double coolingPerSecond = inputPerSecond * Efficiency[level];
            // Level 1 adds powered cooling to the game's ordinary approach toward room temperature.
            double decay = level == 1 ? 6.25 / (Math.Sqrt(minimumVolumeUl) + 11) : 0;
            double timeToTarget = decay == 0 ? heatKj / coolingPerSecond :
                Math.Log(1 + heatKj * decay / coolingPerSecond) / decay;
            double workKj = Math.Min(timeToTarget, elapsedSeconds) * inputPerSecond;
            int debit = (int)Math.Min(availableKj, Math.Ceiling(Math.Max(0, workKj - creditKj - 1e-9)));
            double paid = creditKj + debit;
            double used = Math.Min(workKj, paid);
            double poweredTime = used / inputPerSecond;
            double remaining = decay == 0 ? heatKj - poweredTime * coolingPerSecond :
                ((heatKj + coolingPerSecond / decay) * Math.Exp(-decay * poweredTime) - coolingPerSecond / decay) *
                Math.Exp(-decay * (elapsedSeconds - poweredTime));
            return (1 - Math.Clamp(remaining / heatKj, 0, 1), debit, paid - used);
        }

        private static void Cool(GameItem container, double goal, double fraction)
        {
            double current = Chemistry.TemperatureC(container);
            double cooled = goal + (current - goal) * (1 - fraction);
            container.ModifyTag("CONTAINER_TEMP_TAG", tag => tag.Enable().SetDouble(cooled), false);
            Chemistry.RunAutomatic(container);
        }

        private static BathRefrigeration Find(GameItem item)
        {
            if (item == null)
                return null;
            if (Baths.TryGetValue(item, out BathRefrigeration cooler))
                return cooler;
            GameInventory parent = item.parentInventory;
            return parent != null && Slots.TryGetValue(parent, out cooler) ? cooler : null;
        }

        internal static bool IsCooling(GameItem container) => Find(container)?.startedAt.HasValue == true;

        internal static BathRefrigeration BeforeFluidChange(GameItem container)
        {
            BathRefrigeration cooler = Find(container);
            if (cooler != null)
            {
                cooler.Settle();
                cooler.startedAt = null;
            }
            return cooler;
        }

        internal void AfterFluidChange()
        {
            if (!settling)
                Start();
        }

        [HarmonyPatch(typeof(GameSlotInventory), nameof(GameSlotInventory.UncheckedAccept))]
        private static class BeforeHardwareChangePatch
        {
            private static void Prefix(GameSlotInventory __instance)
            {
                if (Slots.TryGetValue(__instance, out BathRefrigeration cooler))
                    cooler.Settle();
            }
        }

        [HarmonyPatch(typeof(SaveManager), "EncodeNode")]
        private static class SaveCoolingPatch
        {
            private static void Prefix(GameItem firstNode) => Find(firstNode)?.Settle();
        }
    }
}
