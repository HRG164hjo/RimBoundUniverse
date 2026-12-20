using RimBoundUniverse.RBUDefs;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.44: decides the starting map edge length.
    ///
    /// Two modes, switched by <see cref="RBUSettings.UseClassicMapSize"/>:
    ///   * false (default) - the map is sized by the RBU_CelestialObjectSizeDef of
    ///     the body being landed on, so a small moon really plays smaller than a
    ///     huge planet.
    ///   * true - vanilla behaviour, the player's world-setup choice is used.
    ///
    /// The size def is identified by its LABEL, because that is what
    /// PlanetSizeClass stores (PlanetSizeRules.FromDef writes def.label, and
    /// StellarCatalog round-trips it as "sizeClass"). Looking up by defName would
    /// miss every existing save and every generated catalog.
    /// </summary>
    public static class RBU_MapSizeRules
    {
        /// <summary>Vanilla's default, used whenever nothing else applies.</summary>
        public const int VanillaMapSize = 250;

        /// <summary>Clamp so a misconfigured def cannot ask for an absurd map.</summary>
        public const int MinMapSize = 50;
        public const int MaxMapSize = 500;

        /// <summary>
        /// Map edge length for the given body, or 0 when the caller should keep
        /// whatever it already has. Never throws: a missing def is a config
        /// problem, not a reason to fail map generation.
        /// </summary>
        public static int ForBody(string sizeClassName, RBUWorldKind kind)
        {
            if (string.IsNullOrEmpty(sizeClassName)) return 0;
            RBU_CelestialObjectSizeDef def = FindByLabel(sizeClassName, kind);
            return def == null ? 0 : EdgeOf(def);
        }

        /// <summary>The edge length a def asks for, or 0 when it declares none.</summary>
        public static int EdgeOf(RBU_CelestialObjectSizeDef def)
        {
            if (def == null) return 0;
            IntVec2 size = def.mapSize;
            if (size == IntVec2.Zero) return 0;
            int edge = size.x > 0 ? size.x : size.z;
            if (edge < MinMapSize || edge > MaxMapSize) return 0;
            // No parity adjustment: vanilla's own map-size picker includes 225,
            // 275 and 325, so odd edges are valid. Silently rounding would make
            // a configured 225 behave as 224.
            return edge;
        }

        /// <summary>
        /// Resolve a def by its label. Kind is tried first, then every size def,
        /// so a moon size stored against a planet (or the reverse) still resolves
        /// instead of silently falling back to 250.
        /// </summary>
        public static RBU_CelestialObjectSizeDef FindByLabel(string label, RBUWorldKind kind)
        {
            if (string.IsNullOrEmpty(label)) return null;
            return FindIn(PlanetSizeRules.DefsFor(kind), label) ?? FindInAny(label);
        }

        private static RBU_CelestialObjectSizeDef FindIn(
            System.Collections.Generic.IReadOnlyList<RBU_CelestialObjectSizeDef> defs, string label)
        {
            if (defs == null) return null;
            for (int i = 0; i < defs.Count; i++)
            {
                RBU_CelestialObjectSizeDef def = defs[i];
                if (def == null) continue;
                if (string.Equals(def.label, label, System.StringComparison.OrdinalIgnoreCase))
                    return def;
                // Also accept the defName so hand-written configs and debug
                // tooling can use either form.
                if (string.Equals(def.defName, label, System.StringComparison.OrdinalIgnoreCase))
                    return def;
            }
            return null;
        }

        private static RBU_CelestialObjectSizeDef FindInAny(string label)
        {
            System.Collections.Generic.List<RBU_CelestialObjectSizeDef> all =
                DefDatabase<RBU_CelestialObjectSizeDef>.AllDefsListForReading;
            return FindIn(all, label);
        }

        /// <summary>
        /// Resolve the map size to use right now. Returns 0 when the caller must
        /// keep vanilla's value (classic mode, or no size is known).
        ///
        /// Order of preference:
        ///   1. RBUWorldGenContext.PendingMapSize - set during world generation
        ///      and kept across Reset(), which is what makes it usable here.
        ///   1b. RBUWorldGenContext.MapSizeOverride - the same value before Reset.
        ///   2. The active planet's stored sizeClass, looked up through the
        ///      universe catalog. This is what makes mid-game landings (gravship
        ///      travel, a new colony on an already-generated planet) honour the
        ///      body size when the generation context is long gone.
        /// </summary>
        public static int ResolveCurrentMapSize()
        {
            RBUSettings settings = LoadedModManager.GetMod<RBUMod>().GetSettings<RBUSettings>();
            if (settings != null && settings.UseClassicMapSize) return 0;
            // PendingMapSize is the copy that survives RBUWorldGenContext.Reset()
            // (which runs at the end of world generation, before map creation).
            if (RBUWorldGenContext.PendingMapSize != 0) return RBUWorldGenContext.PendingMapSize;
            if (RBUWorldGenContext.MapSizeOverride != 0) return RBUWorldGenContext.MapSizeOverride;
            return MapSizeForActiveBody();
        }

        /// <summary>
        /// Map size for whichever body the player is on, read from the stored
        /// catalog. Returns 0 when it cannot be determined - callers then keep
        /// vanilla's value rather than guessing.
        /// </summary>
        public static int MapSizeForActiveBody()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || string.IsNullOrEmpty(anchor.UniverseId) ||
                string.IsNullOrEmpty(anchor.ActivePlanetId)) return 0;

            try
            {
                PlanetDocument planet = UniverseStore.LoadPlanetIfExists(
                    anchor.UniverseId, anchor.ActivePlanetId);
                if (planet == null || string.IsNullOrEmpty(planet.PlanetSizeClass)) return 0;
                // Planets and moons share the storage slot; resolve against the
                // planet pool first and fall back to any size def by label.
                int edge = ForBody(planet.PlanetSizeClass, RBUWorldKind.Planet);
                return edge != 0 ? edge : ForBody(planet.PlanetSizeClass, RBUWorldKind.Moon);
            }
            catch (System.Exception ex)
            {
                RBULog.Warning("[RBU] map size lookup failed: " + ex.Message);
                return 0;
            }
        }
    }
}
