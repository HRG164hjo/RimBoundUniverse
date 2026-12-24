using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public class RBU_RestrictedBiomeConfig : DefModExtension
    {
        public bool restrictToDeclaredWorldTypes = true;
        public List<string> allowedPlanetLayers;
        public float fixedReturnScore = 1f;
        public float impossibleScore = -100f;
        public bool requireWaterCovered;
        public string deferToVanillaWorker;
    }
    public static class RBU_BiomeIsolationUtility
    {
        private static readonly Dictionary<BiomeDef, RBU_RestrictedBiomeConfig> ConfigCache =
            new Dictionary<BiomeDef, RBU_RestrictedBiomeConfig>();
        public static RBU_RestrictedBiomeConfig ConfigOf(BiomeDef biome)
        {
            if (biome == null) return null;
            RBU_RestrictedBiomeConfig cached;
            if (ConfigCache.TryGetValue(biome, out cached)) return cached;
            RBU_RestrictedBiomeConfig ext = biome.GetModExtension<RBU_RestrictedBiomeConfig>();
            ConfigCache[biome] = ext;
            return ext;
        }
        public static bool IsManaged(BiomeDef biome)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext != null && ext.restrictToDeclaredWorldTypes;
        }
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
        public static float FixedScore(BiomeDef biome, float fallback)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext == null ? fallback : ext.fixedReturnScore;
        }
        public static float ImpossibleScore(BiomeDef biome, float fallback)
        {
            RBU_RestrictedBiomeConfig ext = ConfigOf(biome);
            return ext == null ? fallback : ext.impossibleScore;
        }
        public static bool IsAllowedNow(BiomeDef biome)
        {
            return IsAllowedNow(biome, (string)null);
        }
        public static bool IsAllowedNow(BiomeDef biome, PlanetTile tile)
        {
            return IsAllowedNow(biome, RBU_BiomeDistribution.LayerTag(tile.Layer));
        }
        public static bool IsAllowedNow(BiomeDef biome, string layerTag)
        {
            if (!IsManaged(biome)) return true;
            if (!LayerAllowed(biome, layerTag)) return false;
            if (!RBUWorldGenContext.Active) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return false;
            return RBUTypeCatalog.IsAllowedBiome(world, biome.defName, layerTag);
        }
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
