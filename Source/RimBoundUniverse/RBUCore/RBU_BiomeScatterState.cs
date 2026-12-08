using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.20: tiles rewritten by WorldGenStep_RBUBiomeScatter during this
    /// generation pass. RBU_BiomePlanner must not re-score them.
    /// </summary>
    public static class RBU_BiomeScatterState
    {
        private static readonly HashSet<int> managed = new HashSet<int>();

        public static void Reset()
        {
            managed.Clear();
        }

        public static void Track(int tileId)
        {
            if (tileId >= 0) managed.Add(tileId);
        }

        public static bool IsManaged(int tileId)
        {
            return tileId >= 0 && managed.Contains(tileId);
        }
    }
}
