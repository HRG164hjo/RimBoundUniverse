using System;

namespace RimBoundUniverse.RBUCore
{
    public static class UniverseSettings
    {
        public const int DefaultCoordinateLimit = 65535;
        public const int MinCoordinateLimit = 65535;
        public const int MaxCoordinateLimit = int.MaxValue;
        public const int LegacyMinCoordinateLimit = 127;
        public const int LegacyDefaultCoordinateLimit = 1000;
        public const float DefaultStarDensity = 0.003f;
        public const float MinStarDensity = 0.001f;
        public const float MaxStarDensity = 0.01f;
        public const float LegacyMaxStarDensity = 0.10f;
        public const float LegacyDefaultStarDensity = 0.06f;
        public static readonly int[] MapScales = { 1, 18, 64 };
        public const int DefaultMapScale = 18;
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
        private static float MathfClamp(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
