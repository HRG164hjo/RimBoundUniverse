using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v4.9/v5.0: pure-data knobs for the universe star map. Deliberately free
    /// of Verse/RimWorld types so the headless verification harness can exercise
    /// the defaults and clamping. RBUSettings pushes player values in on load
    /// and after every settings-UI change.
    ///
    /// v5.0: the player-facing StarDensity follows Starbound's small
    /// systemProbability-like values (default 6%). It is scaled up internally
    /// to reproduce the existing ~72% visual occupancy, so the star map looks
    /// unchanged while the exposed number is in the 1%~10% range.
    ///
    /// Values are captured into a new UniverseDocument when the universe is
    /// created; existing universes keep their stored values and are never
    /// retroactively changed.
    /// </summary>
    public static class UniverseSettings
    {
        /// <summary>v3.5 Random-system / v4.8 default boundary.</summary>
        public const int DefaultCoordinateLimit = 1000;
        public const int MinCoordinateLimit = 127;
        public const int MaxCoordinateLimit = int.MaxValue;

        /// <summary>v5.0: player-facing star density (small, Starbound-like).</summary>
        public const float DefaultStarDensity = 0.06f;
        public const float MinStarDensity = 0.01f;
        public const float MaxStarDensity = 0.10f;
        /// <summary>Low-segment multiplier: 0.06 * 12 = 0.72 legacy occupancy.</summary>
        public const float DensityToOccupancy = 12f;
        /// <summary>
        /// v5.1: high-segment slope. The old single multiplier saturated at
        /// 1/12 (~8.33%), so density above that produced no extra stars. This
        /// slope maps the full 6%~10% band onto 72%~100% monotonically.
        /// </summary>
        public const float HighDensitySlope = 7f;

        public static int CoordinateLimit = DefaultCoordinateLimit;
        public static float StarDensity = DefaultStarDensity;

        /// <summary>
        /// v5.1: piecewise-linear mapping from the small Starbound-style density
        /// to effective grid occupancy. Low band (1%~6%) uses x12 so the default
        /// 6% still yields the legacy 72%; high band (6%~10%) uses a gentler
        /// slope so 10% reaches exactly 100% instead of saturating early.
        /// No compatibility alias is kept - callers use this method directly.
        /// </summary>
        public static float OccupancyFromDensity(float density)
        {
            float d = float.IsNaN(density) ? DefaultStarDensity : MathfClamp(density, MinStarDensity, MaxStarDensity);
            if (d <= DefaultStarDensity) return d * DensityToOccupancy;
            return 0.72f + (d - DefaultStarDensity) * HighDensitySlope;
        }

        public static void Configure(float density, int coordinateLimit)
        {
            StarDensity = float.IsNaN(density) ? DefaultStarDensity
                : MathfClamp(density, MinStarDensity, MaxStarDensity);
            CoordinateLimit = Clamp(coordinateLimit, MinCoordinateLimit, MaxCoordinateLimit, DefaultCoordinateLimit);
        }

        public static void Reset()
        {
            CoordinateLimit = DefaultCoordinateLimit;
            StarDensity = DefaultStarDensity;
        }

        private static int Clamp(int value, int min, int max, int fallback)
        {
            if (value < min || value > max) return fallback;
            return value;
        }

        // Tiny local clamp keeps this file Verse-free (no UnityEngine dependency).
        private static float MathfClamp(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
