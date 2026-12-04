using System;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v4.4: XML-level scope switch for RBU-owned biomes. Attached through the
    /// standard modExtensions list on a BiomeDef.
    ///
    /// When restrictToDeclaredWorldTypes is true the biome can only be selected
    /// by world generation while the active RBU WorldType declares it in its
    /// allowedBiomes list. Outside those world types (including vanilla
    /// generation and other RBU world types) its worker reports a negative
    /// score, so it can never appear "at random" on an unrelated planet.
    ///
    /// This is deliberately driven by WorldType.allowedBiomes rather than a
    /// second hard-coded list: adding/removing a biome from a WorldType in XML
    /// is the single source of truth for where that biome may spawn.
    /// </summary>
    public class RBU_BiomeIsolation : DefModExtension
    {
        public bool restrictToDeclaredWorldTypes = true;
    }

    /// <summary>
    /// Shared helper used by every RBU biome worker. Returns a non-negative
    /// score only when the biome is allowed to spawn on the current world.
    /// </summary>
    public static class RBU_BiomeIsolationUtility
    {
        /// <summary>
        /// True when the given biome is a managed RBU biome whose XML turns on
        /// world-type isolation. Biomes without the extension are unaffected.
        /// </summary>
        public static bool IsManaged(BiomeDef biome)
        {
            if (biome == null) return false;
            RBU_BiomeIsolation ext = biome.GetModExtension<RBU_BiomeIsolation>();
            return ext != null && ext.restrictToDeclaredWorldTypes;
        }

        /// <summary>
        /// True when the managed biome may spawn on the world currently being
        /// generated. Non-RBU generation and unknown WorldTypes allow nothing.
        /// </summary>
        public static bool IsAllowedNow(BiomeDef biome)
        {
            if (!IsManaged(biome)) return true;
            if (!RBUWorldGenContext.Active) return false;

            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return false;
            for (int i = 0; i < world.AllowedBiomes.Count; i++)
            {
                if (string.Equals(world.AllowedBiomes[i].DefName, biome.defName, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Score gate for a managed biome. Ordinary (non-RBU) world generation
        /// always gets -100f. During RBU generation the biome is allowed only if
        /// the active WorldType lists it in allowedBiomes; the caller supplies
        /// the score to use when allowed.
        /// </summary>
        public static float GateScore(BiomeDef biome, float allowedScore)
        {
            return IsAllowedNow(biome) ? allowedScore : -100f;
        }
    }
}