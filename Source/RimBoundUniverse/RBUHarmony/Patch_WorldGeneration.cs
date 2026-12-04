using System;
using System.Reflection;
using HarmonyLib;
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
        /// Bias the biome toward the catalog's preferred biome, but only where
        /// the vanilla scorer says it can actually exist. The old hard override
        /// produced a single biome on every tile and was the cause of the
        /// "only tropical rainforest" world observed in Testfaction.
        /// </summary>
        private static void Postfix(ref BiomeDef __result, Tile ws, PlanetTile tile, PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active) return;

            // v4.4 isolation first: a managed RBU biome may never win on a
            // WorldType that does not declare it, regardless of bias settings.
            // Replace an out-of-scope winner with the world's preferred biome
            // (which is always picked from allowedBiomes) when possible.
            if (RBU_BiomeIsolationUtility.IsManaged(__result) &&
                !RBU_BiomeIsolationUtility.IsAllowedNow(__result))
            {
                BiomeDef inScope = DefDatabase<BiomeDef>.GetNamedSilentFail(RBUWorldGenContext.BiomePreference);
                if (inScope != null && inScope != __result && RBU_BiomeIsolationUtility.IsAllowedNow(inScope))
                    __result = inScope;
                // No valid in-scope replacement: leave the vanilla winner. The
                // worker-level gate already returns -100f for managed biomes so
                // this path is only a defensive backstop.
            }

            if (RBUWorldGenContext.Vacuum && string.IsNullOrEmpty(RBUWorldGenContext.BiomePreference))
                RBUWorldGenContext.BiomePreference = MoonSizeRules.VacuumBiome;
            if (RBUWorldGenContext.BiomeBias <= 0.0) return;
            if (string.IsNullOrEmpty(RBUWorldGenContext.BiomePreference)) return;
            RBUWorldTypeData worldType = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (worldType != null && worldType.BannedBiomes.Contains(RBUWorldGenContext.BiomePreference)) return;

            BiomeDef preferred = DefDatabase<BiomeDef>.GetNamedSilentFail(RBUWorldGenContext.BiomePreference);
            if (preferred == null)
            {
                RBULog.Warning("RBU biome preference not found: " + RBUWorldGenContext.BiomePreference);
                return;
            }
            if (!preferred.implemented || !preferred.generatesNaturally ||
                !preferred.Worker.CanPlaceOnLayer(preferred, layer)) return;
            if (preferred.Worker.GetScore(preferred, ws, tile) <= 0f) return;

            // v4.4: never let a managed RBU biome leak into a WorldType that
            // does not declare it. The moon-zone worker already gates itself,
            // but RBU_Garden (and any future RBU biome) uses a vanilla worker
            // and would otherwise score normally on every temperate planet.
            // If the vanilla winner is out of scope, fall back to the world's
            // preferred biome when that is in scope; otherwise leave the
            // vanilla result untouched.
            if (RBU_BiomeIsolationUtility.IsManaged(__result) &&
                !RBU_BiomeIsolationUtility.IsAllowedNow(__result))
            {
                if (RBU_BiomeIsolationUtility.IsAllowedNow(preferred)) __result = preferred;
                return;
            }

            ulong rollSeed = UniverseIds.Hash64("RBU:BIOME:" + (RBUWorldGenContext.TargetPlanetId ?? string.Empty) +
                                               ":" + RBUWorldGenContext.BiomePreference + ":" + tile.tileId);
            double roll = (rollSeed % 10000UL) / 10000.0;
            if (roll < RBUWorldGenContext.BiomeBias) __result = preferred;

            // v5.0: final guard - a tile's biome must belong to the WorldType's
            // allowed list. The vanilla scorer ignores allowedBiomes entirely,
            // so without this an RBU world could grow Desert/Tundra/etc. even
            // when only Grasslands/Ocean/Lake are permitted. Replace an
            // out-of-list winner with a deterministic weighted pick from the
            // allowed set, but only if that pick can actually exist on this
            // layer/climate; otherwise keep the vanilla winner to avoid an
            // uninhabitable or misplaced biome.
            if (worldType != null && worldType.AllowedBiomes.Count > 0)
            {
                bool inList = RBUTypeCatalog.IsAllowedBiome(worldType, __result != null ? __result.defName : null);
                if (!inList && !RBU_BiomeIsolationUtility.IsManaged(__result))
                {
                    ulong pickHash = UniverseIds.Hash64("RBU:ALLOWEDBIOME:" +
                        (RBUWorldGenContext.TargetPlanetId ?? string.Empty) + ":" + tile.tileId);
                    string pickName = RBUTypeCatalog.PickAllowedBiomeByHash(worldType, pickHash, 0);
                    BiomeDef pick = !string.IsNullOrEmpty(pickName)
                        ? DefDatabase<BiomeDef>.GetNamedSilentFail(pickName) : null;
                    if (pick != null && pick.implemented && pick.generatesNaturally &&
                        pick.Worker.CanPlaceOnLayer(pick, layer) &&
                        pick.Worker.GetScore(pick, ws, tile) > 0f &&
                        RBU_BiomeIsolationUtility.IsAllowedNow(pick))
                        __result = pick;
                }
            }
        }
    }
}
