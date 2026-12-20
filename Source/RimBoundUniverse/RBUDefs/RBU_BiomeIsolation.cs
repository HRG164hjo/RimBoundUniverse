using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v7.34: XML-level configuration for every RBU-owned biome. Replaces the
    /// narrower v4.4 <c>RBU_BiomeIsolation</c> (same field names kept, so old
    /// defs keep working) and adds the knobs that used to be hard-coded in each
    /// per-biome worker:
    ///
    ///   restrictToDeclaredWorldTypes - only spawn while the active
    ///       RBU_WorldTypeDef lists the biome in its allowedBiomes.
    ///   allowedPlanetLayers - optional layer whitelist. Empty = no layer
    ///       restriction. Matched against PlanetLayer.Def.defName or
    ///       PlanetLayer.ScenarioTag (see RBU_BiomeDistribution.LayerTag).
    ///   fixedReturnScore - score reported when the biome is allowed. This is
    ///       what lets one generic worker serve biomes that used to need 1f
    ///       (oceans) or 100f (moon zones to beat vanilla biome scores).
    ///   requireWaterCovered - only score tiles covered by water (oceans and
    ///       lakes). Replaces per-biome water checks.
    ///
    /// All of this is read by <see cref="RimBoundUniverse.RBUMapGen.BiomeWorker_RBURestricted"/>,
    /// so adding a new RBU biome is pure data: no new worker class.
    /// </summary>
    public class RBU_RestrictedBiomeConfig : DefModExtension
    {
        public bool restrictToDeclaredWorldTypes = true;

        /// <summary>Empty means "any layer".</summary>
        public List<string> allowedPlanetLayers;

        /// <summary>Score returned when the biome is allowed to spawn.</summary>
        public float fixedReturnScore = 1f;

        /// <summary>Score returned when it is not (vanilla uses -100f).</summary>
        public float impossibleScore = -100f;

        /// <summary>When true, only water-covered tiles are eligible.</summary>
        public bool requireWaterCovered;

        /// <summary>
        /// v7.34: use a vanilla worker's own climate scoring instead of
        /// fixedReturnScore. Needed for RBU_Garden, which must keep
        /// BiomeWorker_TemperateForest's temperature/rainfall response (a flat
        /// score would destroy the latitude bands) while still being gated by
        /// world type and layer.
        /// </summary>
        public string deferToVanillaWorker;
    }

    /// <summary>
    /// Shared helper used by every RBU biome worker. Returns a non-negative
    /// score only when the biome is allowed to spawn on the current world.
    /// </summary>
    public static class RBU_BiomeIsolationUtility
    {
        /// <summary>
        /// v7.34: GetModExtension is a linear scan over modExtensions with no
        /// caching, and the workers run once per biome per tile during planet
        /// generation. Cache the resolved config per BiomeDef.
        /// </summary>
        private static readonly Dictionary<BiomeDef, RBU_RestrictedBiomeConfig> ConfigCache =
            new Dictionary<BiomeDef, RBU_RestrictedBiomeConfig>();

        /// <summary>The restricted config on this biome, or null if it has none.</summary>
        public static RBU_RestrictedBiomeConfig ConfigOf(BiomeDef biome)
        {
            if (biome == null) return null;
            RBU_RestrictedBiomeConfig cached;
            if (ConfigCache.TryGetValue(biome, out cached)) return cached;
            RBU_RestrictedBiomeConfig ext = biome.GetModExtension<RBU_RestrictedBiomeConfig>();
            ConfigCache[biome] = ext;
            return ext;
        }

        /// <summary>
        /// True when the given biome is a managed RBU biome whose XML turns on
        /// world-type isolation. Biomes without the extension are unaffected.
        /// </summary>
        public static bool IsManaged(BiomeDef biome)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext != null && ext.restrictToDeclaredWorldTypes;
        }

        /// <summary>
        /// v7.34: does this biome's XML allow the given layer? An empty
        /// <c>allowedPlanetLayers</c> list means "unrestricted", which keeps
        /// every pre-existing def behaving exactly as before.
        /// </summary>
        public static bool LayerAllowed(BiomeDef biome, string layerTag)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            if (ext == null || ext.allowedPlanetLayers == null ||
                ext.allowedPlanetLayers.Count == 0) return true;
            if (string.IsNullOrEmpty(layerTag)) return false;
            for (int i = 0; i < ext.allowedPlanetLayers.Count; i++)
            {
                if (string.Equals(ext.allowedPlanetLayers[i], layerTag, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// v7.34: resolve a vanilla BiomeWorker by class name so a config can
        /// delegate scoring to it. Cached - worker creation must not happen per
        /// tile. Returns null when the name is unknown, in which case the
        /// caller falls back to the fixed score.
        ///
        /// v7.35: a MISS is no longer cached. Caching the null made the result
        /// depend on load order: if the first planet happened to generate
        /// before the target mod's assembly was resolvable (or a conditional
        /// patch had not run yet), every later planet kept the fallback score
        /// for the rest of the process. Only a successful resolution is
        /// memoised now, and the failure is reported once per name.
        /// </summary>
        private static readonly Dictionary<string, BiomeWorker> VanillaWorkerCache =
            new Dictionary<string, BiomeWorker>(StringComparer.Ordinal);
        private static readonly HashSet<string> ReportedWorkerMisses =
            new HashSet<string>(StringComparer.Ordinal);

        public static BiomeWorker VanillaWorker(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;
            BiomeWorker cached;
            if (VanillaWorkerCache.TryGetValue(typeName, out cached)) return cached;

            BiomeWorker created = null;
            try
            {
                Type type = GenTypes.GetTypeInAnyAssembly(typeName);
                if (type != null && typeof(BiomeWorker).IsAssignableFrom(type))
                {
                    created = (BiomeWorker)Activator.CreateInstance(type);
                    VanillaWorkerCache[typeName] = created;
                }
                else if (type == null)
                {
                    ReportMiss(typeName, "no type with that name is loaded");
                }
                else
                {
                    ReportMiss(typeName, "type is not a BiomeWorker (base is '" + type.BaseType + "')");
                }
            }
            catch (Exception ex)
            {
                ReportMiss(typeName, ex.Message);
            }
            return created;
        }

        private static void ReportMiss(string typeName, string reason)
        {
            if (!ReportedWorkerMisses.Add(typeName)) return;
            RBULog.Warning("RBU_RestrictedBiomeConfig.deferToVanillaWorker: cannot use '" +
                           typeName + "' (" + reason + "); that biome will score with " +
                           "fixedReturnScore instead. This is retried on the next world type " +
                           "that asks for it.");
        }

        /// <summary>The score this biome reports when it is allowed to spawn.</summary>
        public static float FixedScore(BiomeDef biome, float fallback)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext == null ? fallback : ext.fixedReturnScore;
        }

        /// <summary>The score reported when the biome must not spawn.</summary>
        public static float ImpossibleScore(BiomeDef biome, float fallback)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext == null ? fallback : ext.impossibleScore;
        }

        /// <summary>
        /// True when the managed biome may spawn on the world currently being
        /// generated. Non-RBU generation and unknown WorldTypes allow nothing.
        /// </summary>
        public static bool IsAllowedNow(BiomeDef biome)
        {
            return IsAllowedNow(biome, (string)null);
        }

        /// <summary>v6.5: layer-aware check - a biome allowed on Surface must
        /// not leak into Orbit/Caverns just because the legacy global list
        /// contains it.</summary>
        public static bool IsAllowedNow(BiomeDef biome, PlanetTile tile)
        {
            return IsAllowedNow(biome, RBU_BiomeDistribution.LayerTag(tile.Layer));
        }

        public static bool IsAllowedNow(BiomeDef biome, string layerTag)
        {
            if (!IsManaged(biome)) return true;
            // v7.34: the layer whitelist is checked here as well, so callers
            // that only have a PlanetTile (the planner) still honour it.
            if (!LayerAllowed(biome, layerTag)) return false;
            if (!RBUWorldGenContext.Active) return false;

            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return false;
            return RBUTypeCatalog.IsAllowedBiome(world, biome.defName, layerTag);
        }

        /// <summary>
        /// Score gate for a managed biome. Ordinary (non-RBU) world generation
        /// always gets the impossible score. During RBU generation the biome is
        /// allowed only if the active WorldType lists it in the current layer's
        /// pool.
        /// </summary>
        public static float GateScore(BiomeDef biome, float allowedScore)
        {
            return GateScore(biome, allowedScore, default(PlanetTile));
        }

        public static float GateScore(BiomeDef biome, float allowedScore, PlanetTile tile)
        {
            return IsAllowedNow(biome, tile)
                ? allowedScore
                : ImpossibleScore(biome, -100f);
        }
    }
}
