using RimWorld;
using RimWorld.Planet;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// v4.3: lava oceans are now the signature biome of RBU_World_Lava, a
    /// dedicated Odyssey world type. They score positively on the Surface
    /// ONLY while an RBU world explicitly prefers them, so Patch_BiomeOverride
    /// can apply the bias. Ordinary (non-RBU) world generation still gets -100
    /// and can never be polluted by lava, exactly like the toxic-water workers.
    /// </summary>
    public class BiomeWorker_RBULavaOcean : BiomeWorker
    {
        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            if (RBUWorldGenContext.Active &&
                string.Equals(RBUWorldGenContext.BiomePreference, "RBU_LavaOcean", System.StringComparison.Ordinal))
                return 1f;
            return -100f;
        }
    }
}
