using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Verse-free rules for RBU gravship jumps. Kept free of RimWorld/Verse types
    /// so P0Verify can compile and assert the exact fuel, engine-count and
    /// cooldown contracts directly from source.
    ///
    /// Fuel contract (both modes):
    ///   1. total fuel must be strictly greater than the transported ship cell count;
    ///   2. every engine must be full;
    ///   3. a successful jump consumes ALL fuel.
    /// There is deliberately no distance-based cost formula.
    /// </summary>
    public static class RBUGravshipJumpRules
    {
        public const int InterplanetaryMinEngines = 2;
        public const int InterstellarMinEngines = 4;

        public const int DefaultInterplanetaryCooldownDays = 15;
        public const int DefaultInterstellarChargeDays = 15;
        public const int DefaultInterstellarCooldownDays = 60;
        public const int DefaultChargeFailureCooldownDays = 30;

        // v7.0.1: per-setting ranges, kept here so settings validation, the
        // settings UI and headless P0Verify all read the same numbers.
        public const int MinInterplanetaryCooldownDays = 5;
        public const int MaxInterplanetaryCooldownDays = 30;
        public const int MinInterstellarChargeDays = 5;
        public const int MaxInterstellarChargeDays = 30;
        public const int MinInterstellarCooldownDays = 30;
        public const int MaxInterstellarCooldownDays = 120;
        public const int MinChargeFailureCooldownDays = 15;
        public const int MaxChargeFailureCooldownDays = 60;

        /// <summary>RimWorld uses 60000 ticks per day (600 ticks/hour * 24h * 4? - the game constant).</summary>
        public const int TicksPerDay = 60000;

        public const float FullFuelEpsilon = 0.01f;

        private static int interplanetaryCooldownDays = DefaultInterplanetaryCooldownDays;
        private static int interstellarChargeDays = DefaultInterstellarChargeDays;
        private static int interstellarCooldownDays = DefaultInterstellarCooldownDays;
        private static int chargeFailureCooldownDays = DefaultChargeFailureCooldownDays;

        public static int InterplanetaryCooldownDays { get { return interplanetaryCooldownDays; } }
        public static int InterstellarChargeDays { get { return interstellarChargeDays; } }
        public static int InterstellarCooldownDays { get { return interstellarCooldownDays; } }
        public static int ChargeFailureCooldownDays { get { return chargeFailureCooldownDays; } }

        public static void Configure(int ipCooldown, int isCharge, int isCooldown, int failureCooldown)
        {
            interplanetaryCooldownDays = Clamp(ipCooldown, MinInterplanetaryCooldownDays,
                MaxInterplanetaryCooldownDays, DefaultInterplanetaryCooldownDays);
            interstellarChargeDays = Clamp(isCharge, MinInterstellarChargeDays,
                MaxInterstellarChargeDays, DefaultInterstellarChargeDays);
            interstellarCooldownDays = Clamp(isCooldown, MinInterstellarCooldownDays,
                MaxInterstellarCooldownDays, DefaultInterstellarCooldownDays);
            chargeFailureCooldownDays = Clamp(failureCooldown, MinChargeFailureCooldownDays,
                MaxChargeFailureCooldownDays, DefaultChargeFailureCooldownDays);
        }

        private static int Clamp(int value, int min, int max, int fallback)
        {
            if (value < min || value > max) return fallback;
            return value;
        }

        public static int TicksFromDays(int days)
        {
            if (days <= 0) return 0;
            return days * TicksPerDay;
        }

        public static long TicksFromDaysLong(int days)
        {
            if (days <= 0) return 0L;
            return (long)days * TicksPerDay;
        }

        public static int MinEngines(RBUJumpMode mode)
        {
            return mode == RBUJumpMode.Interstellar ? InterstellarMinEngines : InterplanetaryMinEngines;
        }

        public static float TotalFuel(float[] perEngineFuel)
        {
            float total = 0f;
            if (perEngineFuel == null) return total;
            for (int i = 0; i < perEngineFuel.Length; i++)
            {
                if (float.IsNaN(perEngineFuel[i]) || perEngineFuel[i] <= 0f) continue;
                total += perEngineFuel[i];
            }
            return total;
        }

        public static bool IsFull(float fuel, float maxFuel)
        {
            return maxFuel > 0f && fuel >= maxFuel - FullFuelEpsilon;
        }

        /// <summary>Strictly greater, as requested: fuel == shipCells is NOT enough.</summary>
        public static bool CanPay(float totalFuel, int shipCellCount)
        {
            return shipCellCount >= 0 && totalFuel > (float)shipCellCount;
        }

        public static bool SameSystem(RBUJumpMode mode, string fromSystemId, string toSystemId)
        {
            if (string.IsNullOrEmpty(fromSystemId) || string.IsNullOrEmpty(toSystemId)) return false;
            bool equal = string.Equals(fromSystemId, toSystemId, StringComparison.Ordinal);
            return mode == RBUJumpMode.Interplanetary ? equal : !equal;
        }

        public static string Validate(RBUJumpMode mode, string fromSystemId, string toSystemId,
            int engineCount, float totalFuel, int shipCellCount, bool allEnginesFull,
            bool advancedResearchDone, bool interstellarResearchDone, bool chargeReady)
        {
            if (mode == RBUJumpMode.Interplanetary && !advancedResearchDone)
                return "RBU_AdvancedGravJump not researched.";
            if (mode == RBUJumpMode.Interstellar && !interstellarResearchDone)
                return "RBU_InterstellarGravJump not researched.";
            if (engineCount < MinEngines(mode))
                return "Requires at least " + MinEngines(mode) + " grav engines.";
            if (!SameSystem(mode, fromSystemId, toSystemId))
                return mode == RBUJumpMode.Interplanetary
                    ? "Destination must be in the current star system."
                    : "Destination must be in another star system.";
            if (!allEnginesFull)
                return "All grav engines must be fully fueled.";
            if (!CanPay(totalFuel, shipCellCount))
                return "Total fuel must exceed the gravship cell count (" +
                       totalFuel.ToString("0.#") + " <= " + shipCellCount + ").";
            if (mode == RBUJumpMode.Interstellar && !chargeReady)
                return "Interstellar drive is not charged.";
            return null;
        }
    }
}
