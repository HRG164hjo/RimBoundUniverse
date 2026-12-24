using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.48: THE primary vacuum mechanism is now RBUVacuumState, which flips
    /// <c>BiomeDef.inVacuum</c> on non-Orbit biome defs while an airless RBU
    /// world is active. That reaches vanilla and every other mod's assembly
    /// without IL rewriting (the old Patch_GlobalInVacuum was removed because it
    /// broke other mods' transpilers).
    ///
    /// This utility only backs the two entry-point fallback patches
    /// (EverInVacuum / Room.Vacuum) for the narrow window before the biome
    /// flags are applied. Resolution order survives every lifecycle stage:
    /// live generation, the tail of generation, and play/load via the persisted
    /// planet document.
    ///
    /// Everything here only ever ADDS vacuum; a breathable world is never made
    /// airless.
    /// </summary>
    internal static class RBUAirlessUtility
    {
        /// <summary>
        /// True when the map belongs to a body whose world type declares
        /// &lt;habitable&gt;false&lt;/habitable&gt;.
        ///
        /// Resolution order:
        ///   1. RBUWorldGenContext - authoritative while that world generates.
        ///   2. The universe anchor's active planet document - the normal case
        ///      during play, and it applies to every layer of that body because
        ///      the world type belongs to the body, not to a layer.
        /// A map whose biome is already inVacuum returns false: vanilla is
        /// already treating it as vacuum and there is nothing to override.
        /// </summary>
        internal static bool IsAirlessMap(Map map)
        {
            if (map == null) return false;
            if (map.Biome != null && map.Biome.inVacuum) return false;

            string defName = AirlessWorldTypeFor();
            if (defName.NullOrEmpty()) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(defName);
            return world != null && world.IsAirless;
        }

        private static string AirlessWorldTypeFor()
        {
            // 1. Live generation context: authoritative, and the only source that
            // exists while the first map of a brand-new planet is generated.
            if (RBUWorldGenContext.Active && !RBUWorldGenContext.WorldTypeDefName.NullOrEmpty())
                return RBUWorldGenContext.WorldTypeDefName;

            // 2. Persisted planet document of the CURRENT game. Checked before the
            // post-generation snapshot: after loading a different save in the same
            // process the snapshot still describes the previously generated
            // planet, which made a non-airless save read as airless everywhere.
            if (Current.Game != null)
            {
                GameComponent_UniverseAnchor live =
                    Current.Game.GetComponent<GameComponent_UniverseAnchor>();
                PlanetDocument planet = live != null ? live.Planet : null;
                if (planet != null && !planet.WorldTypeDefName.NullOrEmpty())
                    return planet.WorldTypeDefName;
            }

            // 3. Last generated type: only for the narrow window between world
            //    generation and the anchor's StartedNewGame/LoadedGame.
            if (!RBUWorldGenContext.LastWorldTypeDefName.NullOrEmpty())
                return RBUWorldGenContext.LastWorldTypeDefName;
            return null;
        }
    }
}
