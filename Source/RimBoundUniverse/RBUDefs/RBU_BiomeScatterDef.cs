using System.Collections.Generic;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v6.20: declarative post-biome-plan scattering. A fixed world type can
    /// convert part of a background biome (usually Ocean) into clustered
    /// biome patches (islands, archipelagos) without patching each mod's
    /// BiomeWorker random gate.
    /// </summary>
    public sealed class RBU_BiomeScatterDef : Def
    {
        public string layerTag = "Surface";

        public List<string> worldTypes = new List<string>();

        public List<string> sourceBiomes = new List<string>();

        /// <summary>Fraction of eligible source tiles to convert, 0..1.</summary>
        public float targetFraction = 0.14f;

        /// <summary>Perlin frequency used when clustered selection is on.</summary>
        public float clusterNoiseFrequency = 0.045f;

        /// <summary>
        /// v6.22: scattered mode uses a per-tile seeded hash instead of
        /// Perlin, producing many individual islands rather than one blob.
        /// </summary>
        public bool scattered;

        /// <summary>Minimum hex distance between scattered patches.</summary>
        public int minSeparationTiles;

        /// <summary>Optional elevation window. Disabled when min >= max.</summary>
        public float elevationMin = float.MinValue;

        public float elevationMax = float.MaxValue;

        public List<RBUWeightedDefEntry> biomes = new List<RBUWeightedDefEntry>();
    }
}
