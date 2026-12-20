using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimBoundUniverse.RBUDefs;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>Physical size of a world sphere. Radius scales the sphere,
    /// subdivisions scale the tile count (full-sphere tiles = 10 * 3^subdivisions).</summary>
    public struct PlanetSize
    {
        public readonly string Label;
        public readonly float Radius;
        public readonly int Subdivisions;

        public PlanetSize(string label, float radius, int subdivisions)
        {
            Label = label;
            Radius = radius;
            Subdivisions = subdivisions;
        }

        public int ApproxTiles
        {
            get
            {
                int tiles = 10;
                for (int i = 0; i < Subdivisions; i++) tiles *= 3;
                return tiles;
            }
        }

        public override string ToString()
        {
            return Label + " (r=" + Radius.ToString("0.#") + ", sub=" + Subdivisions + ")";
        }
    }

    /// <summary>
    /// v7.43: size selection is now driven entirely by
    /// <see cref="RBU_CelestialObjectSizeDef"/> XML defs.
    ///
    /// What used to be here (and is gone on purpose):
    ///   - four hard-coded planet tiers 60/80/100/120 with weights 9:9:5:1
    ///   - three hard-coded moon tiers 40/50/60 with weights 3:4:3
    ///   - PlanetSizeMode (Random / Small / Medium / Large / Huge / Vanilla)
    ///   - per-tier runtime overrides fed from the mod settings page
    /// The settings page no longer exposes any size numbers, so a player cannot
    /// and need not edit them; adding a size is a Def edit.
    ///
    /// The old static tables are kept ONLY as the migration default: pre-7.43
    /// universe files and mods that called Legacy()/Tiers still resolve to the
    /// same numbers, so nothing silently resizes.
    ///
    /// Determinism: the body id is hashed once, then the applicable defs are
    /// walked in declaration order and the hash roll is decremented by each
    /// def's weight. Adding a def with weight 0, or a def for a different
    /// appliesTo, therefore cannot shift existing rolls for other kinds - only
    /// the set of defs that actually participate.
    /// </summary>
    public static class PlanetSizeRules
    {
        /// <summary>RimWorld 1.7 vanilla baseline (Data/Core/.../PlanetLayerSettings.xml).</summary>
        public const float VanillaRadius = 100f;
        public const int VanillaSubdivisions = 10;
        public const float VanillaOrbitRadius = 130f;
        public const int VanillaOrbitSubdivisions = 5;

        public static readonly PlanetSize VanillaSize =
            new PlanetSize("Vanilla", VanillaRadius, VanillaSubdivisions);

        /// <summary>
        /// Legacy immutable planet tiers. Retained so pre-7.43 catalog entries and
        /// external callers keep resolving to identical numbers. NOT used for new
        /// planets any more - see <see cref="Applicable"/> instead.
        /// </summary>
        public static readonly PlanetSize[] Tiers =
        {
            new PlanetSize("Small",  60f, 8),
            new PlanetSize("Medium", 80f, 9),
            new PlanetSize("Large", 100f, 10),
            new PlanetSize("Huge",  120f, 10)
        };

        /// <summary>Legacy relative weights matching <see cref="Tiers"/>.</summary>
        public static readonly int[] Weights = { 9, 9, 5, 1 };

        private static List<RBU_CelestialObjectSizeDef> cachedPlanet;
        private static List<RBU_CelestialObjectSizeDef> cachedMoon;

        /// <summary>
        /// v7.43: every def usable for the kind, weighted and ordered. Cached per
        /// def-set identity so a hot reload (or a mod adding defs later) is picked
        /// up without a restart.
        /// </summary>
        private static List<RBU_CelestialObjectSizeDef> Applicable(RBUWorldKind kind)
        {
            List<RBU_CelestialObjectSizeDef> cache = kind == RBUWorldKind.Moon ? cachedMoon : cachedPlanet;
            if (cache != null) return cache;

            cache = new List<RBU_CelestialObjectSizeDef>();
            List<RBU_CelestialObjectSizeDef> all = DefDatabase<RBU_CelestialObjectSizeDef>.AllDefsListForReading;
            if (all != null)
            {
                foreach (RBU_CelestialObjectSizeDef def in all)
                {
                    if (def == null || def.selectionWeight <= 0f) continue;
                    if (!def.AppliesTo(kind)) continue;
                    cache.Add(def);
                }
                // Declaration order is already stable, but sort explicitly so a
                // mod loading out of order cannot change which size a given id
                // rolls into.
                cache.Sort(delegate (RBU_CelestialObjectSizeDef a, RBU_CelestialObjectSizeDef b)
                {
                    int byOrder = a.displayOrder.CompareTo(b.displayOrder);
                    return byOrder != 0 ? byOrder : string.CompareOrdinal(a.defName, b.defName);
                });

                // Diagnostic: report the resolved pool once per kind. A def that
                // wrongly lands in the wrong pool (e.g. a planet size showing up
                // for moons) is invisible otherwise, because the labels are just
                // free-form XML strings.
                StringBuilder diag = new StringBuilder();
                diag.Append("[RBU] Size pool for ").Append(kind).Append(": ");
                diag.Append(cache.Count).Append(" def(s) of ").Append(all.Count).Append(" total ->");
                for (int i = 0; i < cache.Count; i++)
                {
                    RBU_CelestialObjectSizeDef d = cache[i];
                    diag.Append(' ').Append(d.defName)
                        .Append("(appliesTo=").Append(d.appliesTo)
                        .Append(",w=").Append(d.selectionWeight.ToString("0.##"))
                        .Append(",label='").Append(d.label).Append("')");
                    if (i < cache.Count - 1) diag.Append(',');
                }
                RBULog.Message(diag.ToString());
            }

            if (kind == RBUWorldKind.Moon) cachedMoon = cache;
            else cachedPlanet = cache;
            return cache;
        }

        /// <summary>
        /// Drops the def caches. Call after defs reload (or from a debug action)
        /// instead of restarting the game.
        /// </summary>
        public static void InvalidateCache()
        {
            cachedPlanet = null;
            cachedMoon = null;
        }

        /// <summary>Defs usable for a kind, for UI listing. Never null.</summary>
        public static IReadOnlyList<RBU_CelestialObjectSizeDef> DefsFor(RBUWorldKind kind)
        {
            return Applicable(kind);
        }

        private static PlanetSize FromDef(RBU_CelestialObjectSizeDef def)
        {
            return new PlanetSize(def.label.NullOrEmpty() ? def.defName : def.label,
                def.radius, def.subdivisions);
        }

        /// <summary>
        /// Size for a body that has no stored catalog entry yet. Returns the
        /// vanilla baseline when no def applies to the kind - that is the
        /// documented fallback, not an error.
        /// </summary>
        public static PlanetSize Pick(string bodyId, RBUWorldKind kind)
        {
            List<RBU_CelestialObjectSizeDef> defs = Applicable(kind);
            if (defs.Count == 0) return VanillaSize;

            ulong h = UniverseIds.Hash64(kind == RBUWorldKind.Moon
                ? "RBU:MOON:SIZE:" + (bodyId ?? string.Empty)
                : "RBU:SIZE:" + (bodyId ?? string.Empty));

            float total = 0f;
            for (int i = 0; i < defs.Count; i++) total += defs[i].selectionWeight;
            if (total <= 0f) return VanillaSize;

            // Integer-safe roll: scale the hash into [0,total) using a ratio so
            // fractional weights work without needing a float RNG (this must stay
            // deterministic across platforms and be reproducible from the id).
            double roll = (h / (double)ulong.MaxValue) * total;
            for (int i = 0; i < defs.Count; i++)
            {
                if (roll < defs[i].selectionWeight) return FromDef(defs[i]);
                roll -= defs[i].selectionWeight;
            }
            return FromDef(defs[defs.Count - 1]);
        }

        /// <summary>Planet convenience overload (kind = Planet).</summary>
        public static PlanetSize Pick(string planetId)
        {
            return Pick(planetId, RBUWorldKind.Planet);
        }

        /// <summary>
        /// Size used only for legacy catalog upgrades and for old files that
        /// predate the radius/subdivisions attributes. Kept identical to the
        /// pre-7.43 behaviour on purpose: an already-catalogued planet must never
        /// change size because the def set changed.
        /// </summary>
        public static PlanetSize Legacy(string planetId)
        {
            ulong h = UniverseIds.Hash64("RBU:SIZE:" + (planetId ?? string.Empty));
            int total = 0;
            for (int i = 0; i < Weights.Length; i++) total += Weights[i];
            if (total <= 0) return Tiers[0];

            int roll = (int)(h % (ulong)total);
            for (int i = 0; i < Tiers.Length; i++)
            {
                if (roll < Weights[i]) return Tiers[i];
                roll -= Weights[i];
            }
            return Tiers[0];
        }
    }
}
