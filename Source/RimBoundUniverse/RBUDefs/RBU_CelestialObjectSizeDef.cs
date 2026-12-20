using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v7.43: one selectable physical size for a newly generated celestial body.
    ///
    /// Replaces the four hard-coded planet tiers (60/80/100/120) and three moon
    /// tiers (40/50/60) that used to live in PlanetSizeRules/MoonSizeRules. The
    /// RBU settings page no longer owns any radius/subdivision data - it now only
    /// reports what these defs declare, so a mod (or RBU itself) can add or retune
    /// sizes purely in XML.
    ///
    /// Selection is deterministic per body id: the id is hashed once, then each
    /// applicable def is walked in <see cref="selectionWeight"/> proportion. If no
    /// def applies to the body's kind, callers fall back to the vanilla baseline
    /// (radius 100 / subdivisions 10) rather than failing.
    ///
    /// radius and subdivisions are the two numbers vanilla's
    /// PlanetLayerSettingsDef uses; subdivisions drives tile count as
    /// 10 * 3^subdivisions, so +1 is roughly a 3x cost in tiles.
    /// </summary>
    public class RBU_CelestialObjectSizeDef : Def
    {
        /// <summary>Which bodies this size may be picked for.</summary>
        public RBUWorldKind appliesTo = RBUWorldKind.Any;

        /// <summary>Sphere radius. Must stay above ~30 so the cavern shell fits.</summary>
        public float radius = 100f;

        /// <summary>Tile subdivisions; full-sphere tiles = 10 * 3^subdivisions.</summary>
        public int subdivisions = 10;

        /// <summary>
        /// Relative draw weight among all defs applicable to the same body kind.
        /// Values &lt;= 0 make the def unselectable without deleting it, which is
        /// handy for temporarily disabling a size.
        /// </summary>
        public float selectionWeight = 1f;

        /// <summary>
        /// v7.43: where this def sorts in UI lists and tooltips. Lower first.
        /// Purely cosmetic - selection uses the hash walk, not this order.
        /// </summary>
        public int displayOrder;

        /// <summary>
        /// v7.44: the starting-map edge length used on a body of this size, e.g.
        /// (200,200). Independent of radius/subdivisions, which control the WORLD
        /// SPHERE; a small moon can have a small world globe and still need a
        /// playable map. Ignored when the player enables the classic map-size
        /// setting (RBUSettings.UseClassicMapSize).
        ///
        /// Leave at (0,0) to fall back to vanilla's 250.
        /// </summary>
        public IntVec2 mapSize = IntVec2.Zero;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
                yield return error;

            if (radius < 10f)
                yield return defName + ": radius " + radius + " is below 10; the world sphere would be degenerate.";
            if (radius < 30f)
                yield return defName + ": radius " + radius +
                    " is below 30; the cavern shell (radius + 30) may not fit.";
            if (subdivisions < 1 || subdivisions > 11)
                yield return defName + ": subdivisions " + subdivisions +
                    " is outside 1..11; tile counts explode fast above 11.";
            if (selectionWeight < 0f)
                yield return defName + ": selectionWeight " + selectionWeight +
                    " is negative; use 0 to disable instead.";
            // v7.44: a half-specified or out-of-range map size is almost always a
            // typo, and silently falling back to 250 would hide it.
            if (mapSize.x != mapSize.z)
                yield return defName + ": mapSize " + mapSize + " must be square (x == z).";
            if (mapSize != IntVec2.Zero && (mapSize.x < 50 || mapSize.x > 500))
                yield return defName + ": mapSize " + mapSize + " is outside 50..500.";
            // v7.44: odd sizes are FINE - vanilla's own picker offers 225/275/325
            // (Dialog_AdvancedGameConfig.MapSizes), so there is no parity rule to
            // enforce here.
        }

        /// <summary>True when this def may be chosen for the given body kind.</summary>
        public bool AppliesTo(RBUWorldKind kind)
        {
            return appliesTo == RBUWorldKind.Any || appliesTo == kind;
        }

        public int ApproxTiles
        {
            get
            {
                int tiles = 10;
                for (int i = 0; i < subdivisions; i++) tiles *= 3;
                return tiles;
            }
        }
    }
}
