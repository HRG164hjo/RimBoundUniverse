using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// Marks a biome as gated by RBU research: caravans cannot traverse its
    /// tiles until RBU_SuperiorPassibility is finished, and no settlement can
    /// be placed there until RBU_ImpassableHabitat is finished.
    ///
    /// Attached through the standard modExtensions list on a BiomeDef, so the
    /// gate stays data-driven and no DLC-specific names are compiled into the
    /// Harmony patches.
    /// </summary>
    public class RBU_ResearchGatedBiome : DefModExtension
    {
        public bool requirePassibility = true;
        public bool requireHabitat = true;
    }
}
