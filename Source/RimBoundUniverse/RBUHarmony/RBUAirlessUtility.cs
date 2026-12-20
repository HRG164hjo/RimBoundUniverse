using System;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.44/v7.45: makes an airless RBU world actually airless on ALL of its
    /// layers.
    ///
    /// v7.47: the PRIMARY mechanism is Patch_GlobalInVacuum, which rewrites every
    /// `ldfld BiomeDef::inVacuum` in Assembly-CSharp (35 methods, confirmed by the
    /// startup log). Terrain is NOT touched - an airless desert world stays a
    /// desert and only its air is gone, which is the whole point.
    ///
    /// This utility is the world-type resolver that the rewrite (and the two
    /// entry-point patches) consult, so its resolution has to survive every
    /// lifecycle stage: live generation, the tail of generation where the context
    /// is reset, and play/load where only the persisted planet document knows the
    /// answer. See AirlessWorldTypeFor.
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

        /// <summary>
        /// v7.47: biome-side answer for the global inVacuum rewrite.
        ///
        /// A BiomeDef carries no back-reference to the world type it was used
        /// for, so this asks the CURRENTLY GENERATED body instead. That is
        /// correct in practice because RimWorld has exactly one world and one
        /// active planet per game - there is no second airless body whose biomes
        /// could be confused with this one. When no RBU world type is active (a
        /// vanilla or third-party world) this returns false and every read keeps
        /// its original meaning.
        /// </summary>
        internal static bool IsAirlessBiome(BiomeDef def)
        {
            if (def == null) return false;
            if (def.inVacuum) return true;

            string defName = AirlessWorldTypeFor();
            if (defName.NullOrEmpty()) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(defName);
            if (world == null || !world.IsAirless) return false;

            // Only rewrite biomes that can actually belong to this body. Orbit
            // is a space layer that vanilla leaves non-vacuum on purpose, and
            // rewriting it would make orbital maps behave as airless surfaces.
            return !string.Equals(def.defName, "Orbit", StringComparison.Ordinal);
        }

        private static string AirlessWorldTypeFor()
        {
            // 1. Live generation context: authoritative, and the only source that
            //    exists while the first map of a brand-new planet is generated.
            if (RBUWorldGenContext.Active && !RBUWorldGenContext.WorldTypeDefName.NullOrEmpty())
                return RBUWorldGenContext.WorldTypeDefName;

            // 2. Last generated type. WorldGenContext.Reset() clears the active
            //    flags once generation finishes, so a map generated later in the
            //    same session still resolves through this. It survives Reset by
            //    design (see RememberTypeData).
            if (!RBUWorldGenContext.LastWorldTypeDefName.NullOrEmpty())
                return RBUWorldGenContext.LastWorldTypeDefName;

            // 3. Persisted planet document: correct after load, and the only
            //    source that describes a planet loaded from a save without any
            //    generation happening this session.
            if (Current.Game == null) return null;
            GameComponent_UniverseAnchor anchor = Current.Game.GetComponent<GameComponent_UniverseAnchor>();
            if (anchor == null) return null;

            PlanetDocument planet = anchor.Planet;
            if (planet == null || planet.WorldTypeDefName.NullOrEmpty()) return null;

            // RBU only ever has one planet loaded per game, so the anchor's planet
            // IS this map's planet. If a future version loads several, compare
            // tile ownership here instead of trusting the anchor blindly.
            return planet.WorldTypeDefName;
        }
    }
}
