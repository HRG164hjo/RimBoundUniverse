using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Verse-free star-map generation rules.
    ///
    /// v6.0: StarDensity is Starbound's systemProbability - the probability
    /// that each underlying integer XY coordinate holds a star. The star map
    /// renders a block of CoordinatesPerCell squared coordinates per screen
    /// cell, which turns p=0.003 into roughly one star per visible cell.
    /// CoordinateHash is allocation-free so the UI can roll thousands of
    /// coordinates per frame; VisualHash/CellHasStar remain for legacy maps.
    /// </summary>
    public static class StarMapGenerator
    {
        /// <summary>Resolution of the deterministic roll: 0.001% per step.</summary>
        public const ulong DensityScale = 100000UL;

        /// <summary>Convert a configured density to an integer roll threshold.</summary>
        public static ulong StarThreshold(float density)
        {
            if (float.IsNaN(density) || density <= 0f) return 0UL;
            if (density >= 1f) return DensityScale;
            return (ulong)Math.Round((double)density * DensityScale);
        }

        /// <summary>Deterministic per-system hash used by legacy (one coordinate per cell) maps.</summary>
        public static ulong VisualHash(string systemId)
        {
            return UniverseIds.Hash64("RBU:UVIS:" + (systemId ?? string.Empty));
        }

        /// <summary>True when this cell should render a star at the given threshold.</summary>
        public static bool CellHasStar(ulong visualHash, ulong threshold)
        {
            return (visualHash % DensityScale) < threshold;
        }

        /// <summary>Allocation-free deterministic hash for an underlying coordinate.</summary>
        public static ulong CoordinateHash(ulong universeSeed, int x, int y)
        {
            ulong h = universeSeed ^ 0x9E3779B97F4A7C15UL;
            h = Mix(h ^ (ulong)(uint)x);
            h = Mix(h ^ (ulong)(uint)y);
            return Mix(h ^ 0xD6E8FEB86659FD93UL);
        }

        /// <summary>True when an underlying coordinate holds a star at the given threshold.</summary>
        public static bool CoordinateHasStar(ulong coordinateHash, ulong threshold)
        {
            return (coordinateHash % DensityScale) < threshold;
        }

        // Low 17 bits drive the roll; these slices are independent of it.
        public static int JitterX(ulong coordinateHash) { return (int)((coordinateHash >> 17) & 0x3FFUL); }
        public static int JitterY(ulong coordinateHash) { return (int)((coordinateHash >> 27) & 0x3FFUL); }
        public static int Magnitude(ulong coordinateHash) { return (int)((coordinateHash >> 37) & 0x3FFUL); }
        public static int TypeIndex(ulong coordinateHash, int count)
        {
            return count <= 1 ? 0 : (int)((coordinateHash >> 47) % (ulong)count);
        }

        /// <summary>Deterministic guard so only some bright stars get constellation lines.</summary>
        public static bool PairAllowed(ulong a, ulong b)
        {
            return (Mix(a ^ (b * 0x9E3779B97F4A7C15UL)) & 0x3FFUL) < 320UL;
        }

        private static ulong Mix(ulong z)
        {
            z ^= z >> 30;
            z *= 0xBF58476D1CE4E5B9UL;
            z ^= z >> 27;
            z *= 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return z;
        }
    }
}
