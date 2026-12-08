using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Pure-data knobs for the universe star map. Deliberately free of
    /// Verse/RimWorld types so the headless verification harness can exercise
    /// the defaults and clamping. RBUSettings pushes player values in on load
    /// and after every settings-UI change.
    ///
    /// v6.0: StarDensity follows Starbound's systemProbability: it is the
    /// probability of a star at each underlying integer XY coordinate, not at
    /// each screen cell. A map scale (coordinates per cell, default 18) turns
    /// that sparse lattice into a dense star field. Values are captured into
    /// a new UniverseDocument at creation; existing universes keep their
    /// stored values and their legacy map scale of 1.
    /// </summary>
    public static class UniverseSettings
    {
        /// <summary>v6.0: default radius on each axis for newly created universes.</summary>
        public const int DefaultCoordinateLimit = 65535;
        /// <summary>v6.0: minimum configurable radius.</summary>
        public const int MinCoordinateLimit = 65535;
        public const int MaxCoordinateLimit = int.MaxValue;
        /// <summary>Read-only floor used when loading pre-v6.0 universe documents.</summary>
        public const int LegacyMinCoordinateLimit = 127;
        /// <summary>Value used when a pre-v4.9 document has no coordinateLimit attribute.</summary>
        public const int LegacyDefaultCoordinateLimit = 1000;

        /// <summary>v6.0: Starbound-style probability per integer coordinate.</summary>
        public const float DefaultStarDensity = 0.003f;
        public const float MinStarDensity = 0.001f;
        public const float MaxStarDensity = 0.01f;
        /// <summary>Read-only ceiling used when loading pre-v6.0 universe documents.</summary>
        public const float LegacyMaxStarDensity = 0.10f;
        /// <summary>Value used when a pre-v5.0 document has no starDensity attribute.</summary>
        public const float LegacyDefaultStarDensity = 0.06f;

        /// <summary>v6.0: coordinates represented by one screen cell at each zoom tier.</summary>
        public static readonly int[] MapScales = { 1, 18, 64 };
        public const int DefaultMapScale = 18;
        /// <summary>Pre-v6.0 universes had one coordinate per screen cell.</summary>
        public const int LegacyMapScale = 1;

        public static int CoordinateLimit = DefaultCoordinateLimit;
        public static float StarDensity = DefaultStarDensity;
        public static int MapScale = DefaultMapScale;

        public static void Configure(float density, int coordinateLimit)
        {
            Configure(density, coordinateLimit, MapScale);
        }

        public static void Configure(float density, int coordinateLimit, int mapScale)
        {
            StarDensity = float.IsNaN(density) ? DefaultStarDensity
                : MathfClamp(density, MinStarDensity, MaxStarDensity);
            CoordinateLimit = Clamp(coordinateLimit, MinCoordinateLimit, MaxCoordinateLimit, DefaultCoordinateLimit);
            MapScale = SnapMapScale(mapScale);
        }

        public static int SnapMapScale(int value)
        {
            int best = DefaultMapScale;
            int bestGap = int.MaxValue;
            for (int i = 0; i < MapScales.Length; i++)
            {
                int gap = Math.Abs(value - MapScales[i]);
                if (gap < bestGap) { bestGap = gap; best = MapScales[i]; }
            }
            return best;
        }

        /// <summary>
        /// v7.3: UniverseDocument.MapScale stores the ACTUAL scale value (1/18/64),
        /// never an index into MapScales. UI code must resolve it through this
        /// helper instead of indexing the array with it.
        /// </summary>
        public static int MapScaleAt(int storedScale)
        {
            return SnapMapScale(storedScale);
        }

        public static bool IsValidMapScale(int value)
        {
            for (int i = 0; i < MapScales.Length; i++)
                if (MapScales[i] == value) return true;
            return false;
        }

        public static void Reset()
        {
            CoordinateLimit = DefaultCoordinateLimit;
            StarDensity = DefaultStarDensity;
            MapScale = DefaultMapScale;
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
