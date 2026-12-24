using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Makes an airless RBU body read as vacuum through vanilla's own
    /// <c>BiomeDef.inVacuum</c> field while it is the active world.
    ///
    /// Replaces the old IL rewrite of every <c>ldfld BiomeDef::inVacuum</c> in
    /// Assembly-CSharp: flipping the field on the non-Orbit biome defs reaches
    /// vanilla AND every other mod's assemblies without touching their IL, so
    /// transpilers from other mods keep working. Terrain identity is preserved
    /// because only the vacuum flag changes, not the biome itself.
    ///
    /// Original flag values are recorded before the first flip so a breathable
    /// save, a non-RBU save or the main menu restores vanilla state exactly.
    /// </summary>
    internal static class RBUVacuumState
    {
        private static readonly Dictionary<BiomeDef, bool> originals = new Dictionary<BiomeDef, bool>();
        private static bool applied;
        private static bool appliedAirless;

        public static bool AppliedAirless
        {
            get { return applied && appliedAirless; }
        }

        public static void Apply(bool airless)
        {
            if (!airless)
            {
                if (!applied) return;
                foreach (KeyValuePair<BiomeDef, bool> pair in originals)
                {
                    if (pair.Key != null) pair.Key.inVacuum = pair.Value;
                }
                originals.Clear();
                applied = false;
                appliedAirless = false;
                return;
            }

            if (applied && appliedAirless) return;
            if (!applied)
            {
                originals.Clear();
                foreach (BiomeDef def in DefDatabase<BiomeDef>.AllDefsListForReading)
                {
                    if (def != null) originals[def] = def.inVacuum;
                }
                applied = true;
            }
            foreach (KeyValuePair<BiomeDef, bool> pair in originals)
            {
                BiomeDef def = pair.Key;
                if (def == null) continue;
                // Orbit is a space layer that vanilla leaves non-vacuum on purpose;
                // making it inVacuum would turn orbital maps into airless surfaces.
                if (string.Equals(def.defName, "Orbit", StringComparison.Ordinal)) continue;
                def.inVacuum = true;
            }
            appliedAirless = true;
        }

        public static void RefreshForCurrentGame()
        {
            Apply(CurrentWorldIsAirless());
        }

        public static bool CurrentWorldIsAirless()
        {
            if (RBUWorldGenContext.Active) return RBUWorldGenContext.Vacuum;

            if (Current.Game != null)
            {
                GameComponent_UniverseAnchor anchor = Current.Game.GetComponent<GameComponent_UniverseAnchor>();
                PlanetDocument planet = anchor != null ? anchor.Planet : null;
                if (planet != null)
                {
                    if (!planet.WorldTypeDefName.NullOrEmpty())
                    {
                        RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(planet.WorldTypeDefName);
                        if (world != null) return world.IsAirless;
                    }
                    MoonDocument moon = planet as MoonDocument;
                    if (moon != null) return !moon.Habitable;
                    return false;
                }
            }

            // Narrow map-generation window after Reset(), before the anchor exists.
            if (!RBUWorldGenContext.LastWorldTypeDefName.NullOrEmpty())
            {
                RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.LastWorldTypeDefName);
                if (world != null) return world.IsAirless;
            }
            return false;
        }
    }
}
