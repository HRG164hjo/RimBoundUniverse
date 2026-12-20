using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Noise;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// World generation injection (docs 3.3 / 3.6 / 3.5).
    ///
    /// - seedString must be replaced in the GenerateWorld PREFIX: WorldGenerator
    ///   hashes it immediately into Rand.Seed (WorldGenerator.cs:34) and every
    ///   terrain/temperature/biome gen step derives from that. Changing
    ///   World.info.seedString after generation is too late.
    /// - coverage is forced to 1f (full sphere). RimWorld only calls
    ///   ConvertToIsland when coverage &lt; 0.9999f, which is what produced one
    ///   artificial continent; planet size now lives in radius/subdivisions.
    /// - temperature offset wraps the terrain step's private
    ///   noiseTemperatureOffset with a Const, so both temperature AND biome
    ///   scoring see the offset.
    /// - elevation variety wraps noiseElevation with a sea-level shift and a
    ///   low-frequency Perlin, restoring vanilla-style land/ocean interleaving.
    /// - biome preference is a gentle, deterministic bias via BiomeFrom postfix;
    ///   it never replaces every tile.
    ///
    /// All patches are gated on RBUWorldGenContext.Active, so a normal game or
    /// another mod's world generation is never touched.
    /// </summary>
    [HarmonyPatch(typeof(WorldGenerator), "GenerateWorld")]
    internal static class Patch_GenerateWorldSeed
    {
        internal static void Prefix(ref string seedString, ref float planetCoverage,
            ref OverallRainfall overallRainfall, ref OverallTemperature overallTemperature,
            ref float pollution)
        {
            if (!RBUWorldGenContext.Active || string.IsNullOrEmpty(RBUWorldGenContext.SeedString)) return;
            RBULog.Message("RBU worldgen: injecting seed=" + RBUWorldGenContext.SeedString +
                           " planet=" + (RBUWorldGenContext.TargetPlanetId ?? "?") +
                           " size=" + RBUWorldGenContext.PlanetSizeClass +
                           " (r=" + RBUWorldGenContext.PlanetRadius.ToString("0.#") +
                           ", sub=" + RBUWorldGenContext.PlanetSubdivisions + ")");
            seedString = RBUWorldGenContext.SeedString;
            planetCoverage = 1f;
            if (RBUWorldGenContext.OverallRainfall >= 0)
                overallRainfall = (OverallRainfall)RBUTypeCatalog.Clamp(RBUWorldGenContext.OverallRainfall, 0, 6);
            if (RBUWorldGenContext.OverallTemperature >= 0)
                overallTemperature = (OverallTemperature)RBUTypeCatalog.Clamp(RBUWorldGenContext.OverallTemperature, 0, 6);
            if (RBUWorldGenContext.Pollution >= 0f)
                pollution = RBUTypeCatalog.Clamp01(RBUWorldGenContext.Pollution);
        }

        private static void Postfix()
        {
            // Generation has consumed the profile; clear so nothing else inherits it.
            if (RBUWorldGenContext.Active) RBUWorldGenContext.Reset();
        }
    }

    /// <summary>
    /// v3.5: apply the planet's physical radius/subdivisions to the surface
    /// PlanetLayer just before its geometry is built. InitializeLayer is called
    /// from WorldGrid.RegisterPlanetLayer and again on save load; the
    /// RBUWorldGenContext gate keeps the load path untouched.
    /// </summary>
    [HarmonyPatch(typeof(PlanetLayer), "InitializeLayer")]
    internal static class Patch_PlanetSize
    {
        private static readonly FieldInfo RadiusField = AccessTools.Field(typeof(PlanetLayer), "radius");
        private static readonly FieldInfo SubdivisionsField = AccessTools.Field(typeof(PlanetLayer), "subdivisions");
        private static readonly FieldInfo ExtraCameraAltitudeField = AccessTools.Field(typeof(PlanetLayer), "extraCameraAltitude");

        private static void Prefix(PlanetLayer __instance)
        {
            if (!RBUWorldGenContext.Active || __instance == null) return;
            if (RadiusField == null || SubdivisionsField == null)
            {
                RBULog.Warning("RBU could not find PlanetLayer size fields; using vanilla radius/subdivisions.");
                return;
            }

            // InitializeLayer runs inside WorldGrid.RegisterPlanetLayer, before
            // WorldGrid.CreateRequiredLayers assigns ScenarioTag or marks the
            // surface as root, so identify layers by their Def instead.
            string defName = __instance.Def != null ? __instance.Def.defName ?? string.Empty : string.Empty;
            if (__instance.IsRootSurface || string.Equals(defName, "Surface", StringComparison.Ordinal))
            {
                RadiusField.SetValue(__instance, RBUWorldGenContext.PlanetRadius);
                SubdivisionsField.SetValue(__instance, RBUWorldGenContext.PlanetSubdivisions);
                return;
            }

            // v5.5: the underground layer is a CONCENTRIC SMALLER sphere (LAO
            // trick). Same subdivisions and therefore the same tile grid and the
            // same tile directions as the surface, but a smaller radius; the
            // camera is pulled down by exactly the radius difference so the
            // framing matches the surface (WorldCameraDriver measures altitude
            // from the layer origin and adds extraCameraAltitude).
            if (string.Equals(defName, RBU_CavernUtility.LayerDefName, StringComparison.Ordinal))
            {
                float surfaceRadius = RBUWorldGenContext.PlanetRadius;
                RadiusField.SetValue(__instance, RBU_CavernUtility.CavernRadiusFor(surfaceRadius));
                SubdivisionsField.SetValue(__instance, RBUWorldGenContext.PlanetSubdivisions);
                if (ExtraCameraAltitudeField != null)
                {
                    ExtraCameraAltitudeField.SetValue(__instance,
                        RBU_CavernUtility.CameraAltitudeOffsetFor(surfaceRadius));
                }
                else
                {
                    RBULog.Warning("RBU could not find PlanetLayer.extraCameraAltitude; the cavern layer keeps the default camera altitude.");
                }
                return;
            }

            // Atmosphere shells and the vanilla Orbit layer are defined relative
            // to the vanilla radius 100. Scale them with the actual surface so
            // the shell order stays valid for every size tier.
            float factor;
            if (string.Equals(defName, "Orbit", StringComparison.Ordinal))
                factor = PlanetSizeRules.VanillaOrbitRadius / PlanetSizeRules.VanillaRadius; // 1.3
            else if (string.Equals(defName, "RBU_LowAtmosphere", StringComparison.Ordinal)) factor = 1.03f;
            else if (string.Equals(defName, "RBU_MidAtmosphere", StringComparison.Ordinal)) factor = 1.075f;
            else if (string.Equals(defName, "RBU_HighAtmosphere", StringComparison.Ordinal)) factor = 1.12f;
            else if (string.Equals(defName, "RBU_Atmosphere", StringComparison.Ordinal) ||
                     string.Equals(defName, "RBU_MoonAtmosphere", StringComparison.Ordinal) ||
                     string.Equals(defName, "RBU_MoonVacuum", StringComparison.Ordinal) ||
                     string.Equals(defName, "RBU_VacuumShell", StringComparison.Ordinal)) factor = 1.03f;
            else return;
            RadiusField.SetValue(__instance, RBUWorldGenContext.PlanetRadius * factor);
        }
    }

    [HarmonyPatch(typeof(WorldGenStep_Terrain), "SetupTemperatureOffsetNoise")]
    internal static class Patch_TemperatureOffset
    {
        private static readonly FieldInfo NoiseField =
            AccessTools.Field(typeof(WorldGenStep_Terrain), "noiseTemperatureOffset");

        private static void Postfix(WorldGenStep_Terrain __instance)
        {
            if (!RBUWorldGenContext.Active || RBUWorldGenContext.Vacuum ||
                RBUWorldGenContext.TemperatureOffset == 0) return;
            if (NoiseField == null)
            {
                RBULog.Warning("RBU could not find noiseTemperatureOffset field; temperature offset skipped.");
                return;
            }
            ModuleBase original = NoiseField.GetValue(__instance) as ModuleBase;
            if (original == null) return;
            ModuleBase wrapped = new Add(original, new Const(RBUWorldGenContext.TemperatureOffset));
            NoiseField.SetValue(__instance, wrapped);
            RBULog.Dev("RBU worldgen: temperature offset " + RBUWorldGenContext.TemperatureOffset + " applied.");
        }
    }

    /// <summary>
    /// v6.10: the rainfall noise chain (Perlin -> Power -> CurveSimple) can
    /// produce NaN on some seeds, after which vanilla logs "NaN rain bad" and
    /// the tile keeps an invalid rainfall forever. Sanitise the FINAL module,
    /// after the climate curve, so this is a no-op on normal worlds.
    /// </summary>
    [HarmonyPatch(typeof(WorldGenStep_Terrain), "SetupRainfallNoise")]
    internal static class Patch_RainfallNaNGuard
    {
        private static readonly FieldInfo RainfallField =
            AccessTools.Field(typeof(WorldGenStep_Terrain), "noiseRainfall");

        private static void Postfix(WorldGenStep_Terrain __instance)
        {
            if (RainfallField == null) return;
            ModuleBase original = RainfallField.GetValue(__instance) as ModuleBase;
            if (original == null) return;
            ModuleBase guarded = new Arbitrary(original, delegate(double value)
            {
                return double.IsNaN(value) ? 0.0 : value;
            });
            RainfallField.SetValue(__instance, guarded);
        }
    }

    /// <summary>
    /// v3.5 terrain variety. With coverage 1f RimWorld skips ConvertToIsland and
    /// generates normal Perlin continents; this postfix adds a deterministic
    /// sea-level offset plus a low-frequency regional swing so different planets
    /// range from archipelagos to supercontinents instead of one fixed template.
    /// </summary>
    [HarmonyPatch(typeof(WorldGenStep_Terrain), "SetupElevationNoise")]
    internal static class Patch_ElevationVariety
    {
        private static readonly FieldInfo ElevationField =
            AccessTools.Field(typeof(WorldGenStep_Terrain), "noiseElevation");

        private static void Postfix(WorldGenStep_Terrain __instance)
        {
            if (!RBUWorldGenContext.Active) return;
            if (Math.Abs(RBUWorldGenContext.SeaLevelShift) < 0.01f && RBUWorldGenContext.TerrainVariation < 0.01f) return;
            if (ElevationField == null)
            {
                RBULog.Warning("RBU could not find noiseElevation field; terrain variety skipped.");
                return;
            }
            ModuleBase original = ElevationField.GetValue(__instance) as ModuleBase;
            if (original == null) return;

            ModuleBase result = new Add(original, new Const(RBUWorldGenContext.SeaLevelShift));
            if (RBUWorldGenContext.TerrainVariation > 0.01f)
            {
                ModuleBase regional = new Perlin(0.004, 2.0, 0.5, 4, RBUWorldGenContext.TerrainSeed, QualityMode.High);
                result = new Add(result, new Multiply(regional, new Const(RBUWorldGenContext.TerrainVariation)));
            }
            ElevationField.SetValue(__instance, result);
            RBULog.Dev("RBU worldgen: sea level " + RBUWorldGenContext.SeaLevelShift.ToString("0.#") +
                       " regional " + RBUWorldGenContext.TerrainVariation.ToString("0.#") + " applied.");
        }
    }

    [HarmonyPatch(typeof(WorldGenStep_Terrain), "BiomeFrom")]
    internal static class Patch_BiomeOverride
    {
        /// <summary>
        /// v6.5: the WorldType now declares a biome pool per PlanetLayer. A
        /// declared pool restricts that layer; an empty pool or no declaration
        /// means vanilla's own BiomeFrom result is kept. Within a pool the
        /// seed-chosen mode decides whether the layout is vanilla argmax,
        /// climate argmax (v6.4), per-tile hash or a low-amplitude hybrid.
        /// </summary>
        private static void Postfix(ref BiomeDef __result, Tile ws, PlanetTile tile, PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active) return;

            if (RBUWorldGenContext.Vacuum && string.IsNullOrEmpty(RBUWorldGenContext.BiomePreference))
                RBUWorldGenContext.BiomePreference = MoonSizeRules.VacuumBiome;

            string layerTag = RBU_BiomeDistribution.LayerTag(layer);
            RBUWorldTypeData worldType = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);

            // v6.7: the decision now lives in RBU_BiomePlanner, shared with the
            // dedicated WorldGenStep so Surface and non-Surface layers cannot
            // drift into two implementations.
            BiomeDef chosen = RBU_BiomePlanner.Choose(__result, ws, tile, layer, worldType, layerTag);
            if (chosen != null) __result = chosen;
        }

    }

    /// <summary>
    /// v6.6: WorldGenStep_Lakes runs AFTER BiomeFrom and silently rewrites
    /// small Ocean patches to vanilla Lake. Lake is absent from most RBU
    /// world-type pools, so the rewrite was another source of out-of-pool
    /// biomes. Keep the vanilla morphology but swap in the pool's water
    /// biome when one exists.
    ///
    /// v7.35: the replacement must still be a WATER biome, and must prefer a
    /// lake-role one. The old chain fell back to "highest weight entry in the
    /// pool", which could be TemperateForest - turning a lake into a forest
    /// tile that is not even water-covered, so the coastal/mutator code then
    /// disagreed with the terrain. The role comes from RBU_WaterRoleExtension
    /// (consideredLake / consideredOcean) plus vanilla's own isWaterBiome, so
    /// a pool holding both Ocean and RBU_ToxicLake resolves the lake to the
    /// toxic lake, never to the ocean.
    /// </summary>
    [HarmonyPatch(typeof(WorldGenStep_Lakes), "GenerateFresh")]
    internal static class Patch_LakesInPool
    {
        private static void Postfix(string seed, PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active || layer == null) return;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return;
            string layerTag = RBU_BiomeDistribution.LayerTag(layer);
            List<RBUWeightedDef> pool = RBU_BiomePlanner.PoolFor(world, layerTag);
            if (pool == null) return;

            BiomeDef lake = BiomeDefOf.Lake;
            bool lakeAllowed = false;
            BiomeDef lakeRole = null;
            float lakeRoleWeight = -1f;
            BiomeDef anyWater = null;
            float anyWaterWeight = -1f;
            string weightScope = "BIOME:" + (world.DefName ?? string.Empty) + ":" + layerTag;

            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(entry.DefName);
                if (!RBU_BiomePlanner.IsEligible(def, entry.DefName, layer, world, layerTag)) continue;
                float weight = RBUTypeCatalog.WeightFor(entry, RBUWorldGenContext.TargetPlanetId, weightScope);
                if (weight <= 0f) continue;

                if (def == lake) lakeAllowed = true;
                // A lake-role biome is the semantically correct replacement for
                // a vanilla Lake; a plain ocean is only a last resort, because
                // an inland puddle should not become open sea.
                if (RBU_WaterRoleUtility.IsLakeLike(def))
                {
                    if (weight > lakeRoleWeight)
                    {
                        lakeRole = def;
                        lakeRoleWeight = weight;
                    }
                }
                else if (def.isWaterBiome && weight > anyWaterWeight)
                {
                    anyWater = def;
                    anyWaterWeight = weight;
                }
            }
            // Lake itself is in the pool: vanilla's choice is already legal.
            if (lakeAllowed) return;

            BiomeDef replacement = lakeRole ?? anyWater;
            // No water biome in this pool at all: leave the lakes alone. A
            // non-water substitute would break WaterCovered and every coastal
            // check that depends on it, which is worse than an out-of-pool lake.
            if (replacement == null || replacement == lake) return;

            int replaced = 0;
            foreach (Tile tile in layer.Tiles)
            {
                if (tile.PrimaryBiome != lake) continue;
                tile.PrimaryBiome = replacement;
                replaced++;
            }
            if (replaced > 0)
                RBULog.Dev("RBU worldgen: remapped " + replaced + " lake tiles to " +
                           replacement.defName + " on " + layerTag + ".");
        }
    }
}
