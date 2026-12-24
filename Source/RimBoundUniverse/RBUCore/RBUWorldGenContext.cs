using System;
using System.Collections.Generic;
using System.Globalization;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Static bridge that tells the world-generation patches which RBU planet is
    /// currently being generated. World generation runs on a fresh Game with
    /// Current.CreatingWorld, so this is the only reliable way to carry the
    /// target planet's deterministic profile into WorldGenStep_Terrain.
    ///
    /// Every field is cleared by the GenerateWorld postfix so ordinary
    /// (non-RBU) world generation is never affected.
    ///
    /// v3.5 carries the physical planet size (radius/subdivisions) and terrain
    /// variety knobs in addition to the older seed/biome fields.
    /// </summary>
    public static class RBUWorldGenContext
    {
        public static bool Active;
        public static string TargetPlanetId;
        public static string SeedString;
        public static float PlanetCoverage = 1f;
        public static float PlanetRadius = 100f;
        public static int PlanetSubdivisions = 10;
        public static string PlanetSizeClass = "Medium";

        /// <summary>
        /// v7.44: map edge length derived from PlanetSizeClass, or 0 for "use
        /// vanilla". Cached here because the map size is needed during
        /// Game.InitNewGame, which runs long after the generation context that
        /// originally knew the size class has been reset.
        /// </summary>
        public static int MapSizeOverride;

        /// <summary>
        /// v7.44: MapSizeOverride that SURVIVES Reset.
        ///
        /// Order matters: Patch_WorldGeneration.Postfix calls Reset() as soon as
        /// the world sphere is built, and Map.InitNewGame (which reads the map
        /// size) runs afterwards. Storing the value in a field Reset clears would
        /// lose it every single time, so this one is deliberately not reset -
        /// it is consumed by RBU_MapSizeRules and refreshed on each Begin().
        /// </summary>
        public static int PendingMapSize;
        public static float SeaLevelShift;
        public static float TerrainVariation;
        public static int TerrainSeed;
        public static int TemperatureOffset;
        public static string BiomePreference;

        // --- v3.9 typed-world generation parameters -----------------------------------
        public static string StarTypeDefName;
        public static string WorldTypeDefName;
        /// <summary>Final OverallRainfall ordinal injected into GenerateWorld; -1 = do not override.</summary>
        public static int OverallRainfall = -1;
        /// <summary>Final OverallTemperature ordinal injected into GenerateWorld; -1 = do not override.</summary>
        public static int OverallTemperature = -1;
        /// <summary>Final pollution fraction injected into GenerateWorld; &lt;0 = do not override.</summary>
        public static float Pollution = -1f;
        public static bool Dark;
        public static readonly List<string> RequiredPlanetLayers = new List<string>();
        /// <summary>
        /// Snapshot kept after GenerateWorld resets the active context.
        /// MapGenerator.GenerateMap runs BEFORE GameComponent.StartedNewGame, so
        /// the RBU anchor is not available yet when permanent conditions are
        /// injected. This snapshot is only used by that narrow map-gen window.
        /// </summary>
        public static string LastStarTypeDefName;
        public static string LastWorldTypeDefName;
        public static string LastTargetPlanetId;
        /// <summary>
        /// v4.6: RBU catalog DisplayName snapshot. WITab_Planet can be inspected
        /// after world generation but before StartedNewGame/LoadedGame creates
        /// the anchor, so the name needs the same map-gen fallback as the class.
        /// </summary>
        public static string LastDisplayName;
        /// <summary>Current world's catalog name; copied into LastDisplayName by RememberTypeData.</summary>
        public static string DisplayName;
        /// <summary>True only between an RBU world generation and its map generation.</summary>
        public static bool MapGenTypePending;
        /// <summary>v3.8: moon worlds use one atmosphere/vacuum shell instead
        /// of the three planet atmosphere layers.</summary>
        public static bool IsMoon;
        public static bool Vacuum;
        public static int MoonIndex = -1;
        public static string ParentPlanetId;
        /// <summary>
        /// Probability that a climate-valid tile is nudged toward the catalog's
        /// preferred biome, but never a hard override.
        /// </summary>
        public static double BiomeBias;
        /// <summary>v6.5: seeded layout mode, fixed for the whole planet.</summary>
        public static RBU_BiomeDistributionMode BiomeMode = RBU_BiomeDistributionMode.VanillaPure;

        private static void ApplyTypeData(string starDefName, string worldDefName,
            int rainfall, int temperature, float pollution)
        {
            StarTypeDefName = starDefName ?? string.Empty;
            WorldTypeDefName = worldDefName ?? string.Empty;
            OverallRainfall = RBUTypeCatalog.Clamp(rainfall, 0, 6);
            OverallTemperature = RBUTypeCatalog.Clamp(temperature, 0, 6);
            Pollution = RBUTypeCatalog.Clamp01(pollution);

            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(StarTypeDefName);
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(WorldTypeDefName);
            Dark = star != null && star.Dark;
            // v7.45: <habitable>false</habitable> is the authority and means the
            // whole body is airless, so this is a straight flag read again.
            // profile.Habitable is only the per-moon random roll that decides
            // WHICH world type a moon rolls - once a type is chosen, its own
            // declaration governs. RBU_BiomePlanner uses the same property to
            // force every layer's biome to vacuum, so the terrain and this flag
            // cannot disagree.
            if (world != null)
                Vacuum = world.IsAirless;
            RequiredPlanetLayers.Clear();
            if (world != null && world.RequiredPlanetLayers.Count > 0)
                RequiredPlanetLayers.AddRange(world.RequiredPlanetLayers);
            else if (IsMoon)
            {
                // Legacy moons predate RBU_WorldTypeDef. Keep the v3.8 single
                // shell chain instead of silently dropping their layer access.
                RequiredPlanetLayers.Add("Surface");
                RequiredPlanetLayers.Add(Vacuum ? "RBU_VacuumAtmosphere" : "RBU_Atmosphere");
                RequiredPlanetLayers.Add("Orbit");
            }
            else
                RequiredPlanetLayers.Add("Surface");
        }

        private static void RememberTypeData()
        {
            // Deliberately not cleared by Reset(): see LastStarTypeDefName.
            LastStarTypeDefName = StarTypeDefName;
            LastWorldTypeDefName = WorldTypeDefName;
            LastTargetPlanetId = TargetPlanetId;
            LastDisplayName = DisplayName;
            MapGenTypePending = true;
        }

        /// <summary>One-shot gate for the map-generation condition injector.</summary>
        public static bool ConsumeMapGenTypePending()
        {
            bool value = MapGenTypePending;
            MapGenTypePending = false;
            return value;
        }

        /// <summary>
        /// Drop the post-generation snapshots. Called when a different save is
        /// loaded or a generation trip fails, so last session's world type /
        /// display name / pending conditions can never leak into another game.
        /// </summary>
        public static void ClearSnapshots()
        {
            LastStarTypeDefName = null;
            LastWorldTypeDefName = null;
            LastTargetPlanetId = null;
            LastDisplayName = null;
            MapGenTypePending = false;
        }

        /// <summary>Type names visible to the map-generation-only injector.</summary>
        public static string MapGenStarTypeDefName
        {
            get { return Active ? StarTypeDefName : LastStarTypeDefName; }
        }

        /// <summary>Type names visible to the map-generation-only injector.</summary>
        public static string MapGenWorldTypeDefName
        {
            get { return Active ? WorldTypeDefName : LastWorldTypeDefName; }
        }

        /// <summary>v4.6: catalog name visible to WITab_Planet before the anchor exists.</summary>
        public static string MapGenDisplayName
        {
            get { return Active ? DisplayName : LastDisplayName; }
        }

        public static void Begin(PlanetProfile profile)
        {
            if (profile == null)
            {
                Reset();
                return;
            }
            Active = true;
            IsMoon = false;
            Vacuum = false;
            MoonIndex = -1;
            ParentPlanetId = null;
            TargetPlanetId = profile.PlanetId;
            SeedString = profile.SeedString;
            DisplayName = profile.DisplayName;
            // Full sphere always: partial coverage is what forces RimWorld's
            // ConvertToIsland and produces a single artificial continent.
            PlanetCoverage = 1f;
            PlanetRadius = profile.PlanetRadius > 0f ? profile.PlanetRadius : 100f;
            PlanetSubdivisions = profile.PlanetSubdivisions > 0 ? profile.PlanetSubdivisions : 10;
            PlanetSizeClass = string.IsNullOrEmpty(profile.PlanetSizeClass) ? "Medium" : profile.PlanetSizeClass;
            // v7.44: resolve the map edge now, while the size class is known.
            // Game.InitNewGame runs after this context is reset, so it cannot
            // look the size class up again.
            MapSizeOverride = RBU_MapSizeRules.ForBody(PlanetSizeClass, RBUWorldKind.Planet);
            PendingMapSize = MapSizeOverride;
            SeaLevelShift = profile.SeaLevelShift;
            TerrainVariation = profile.TerrainVariation;
            TerrainSeed = profile.TerrainSeed;
            TemperatureOffset = profile.TemperatureOffset;
            BiomePreference = profile.BiomePreference;
            BiomeBias = profile.PrimaryBiomePercent >= 0
                ? BiasFromPercent(profile.PrimaryBiomePercent)
                : ParsePrimaryWeight(profile.BiomeDistribution);
            ApplyTypeData(profile.StarTypeDefName, profile.WorldTypeDefName,
                profile.Rainfall, profile.TemperatureSetting, profile.Pollution);
            RBUVacuumState.Apply(Vacuum);
            BiomeMode = RBU_BiomeDistribution.ChooseMode(
                RBUTypeCatalog.ResolveWorld(profile.WorldTypeDefName), profile.PlanetId);
            RBULog.Dev("RBU biome mode: " + BiomeMode + " (" + WorldTypeDefName + ")");
            RememberTypeData();
        }

        /// <summary>v3.8 bridge for moon world generation.</summary>
        public static void Begin(MoonProfile profile)
        {
            if (profile == null)
            {
                Reset();
                return;
            }
            Active = true;
            IsMoon = true;
            Vacuum = !profile.Habitable;
            MoonIndex = profile.Index;
            ParentPlanetId = profile.ParentPlanetId;
            TargetPlanetId = profile.MoonId;
            SeedString = profile.SeedString;
            DisplayName = profile.DisplayName;
            PlanetCoverage = 1f;
            PlanetRadius = profile.Radius > 0f ? profile.Radius : 50f;
            PlanetSubdivisions = profile.Subdivisions > 0 ? profile.Subdivisions : 8;
            PlanetSizeClass = string.IsNullOrEmpty(profile.SizeClass) ? "Medium Moon" : profile.SizeClass;
            MapSizeOverride = RBU_MapSizeRules.ForBody(PlanetSizeClass, RBUWorldKind.Moon);
            PendingMapSize = MapSizeOverride;
            SeaLevelShift = profile.SeaLevelShift;
            TerrainVariation = profile.TerrainVariation;
            TerrainSeed = profile.TerrainSeed;
            TemperatureOffset = profile.TemperatureOffset;
            BiomePreference = profile.BiomePreference;
            if (Vacuum && (string.IsNullOrEmpty(BiomePreference) ||
                           string.Equals(BiomePreference, RBUDefNames.VacuumRegolith, StringComparison.Ordinal)))
                BiomePreference = MoonSizeRules.VacuumBiome;
            // Vacuum worlds must be pinned to their own biome; habitable moons
            // keep the same gentle bias used for planets.
            BiomeBias = Vacuum ? 1.0 : 0.35;
            ApplyTypeData(profile.StarTypeDefName, profile.WorldTypeDefName,
                profile.Rainfall, profile.TemperatureSetting, profile.Pollution);
            RBUVacuumState.Apply(Vacuum);
            BiomeMode = RBU_BiomeDistribution.ChooseMode(
                RBUTypeCatalog.ResolveWorld(profile.WorldTypeDefName), profile.MoonId);
            RBULog.Dev("RBU biome mode: " + BiomeMode + " (" + WorldTypeDefName + ")");
            RememberTypeData();
        }

        public static void Reset()
        {
            Active = false;
            TargetPlanetId = null;
            SeedString = null;
            DisplayName = null;
            PlanetCoverage = 1f;
            PlanetRadius = 100f;
            PlanetSubdivisions = 10;
            PlanetSizeClass = "Medium";
            MapSizeOverride = 0;
            SeaLevelShift = 0f;
            TerrainVariation = 0f;
            TerrainSeed = 0;
            TemperatureOffset = 0;
            BiomePreference = null;
            BiomeBias = 0.0;
            BiomeMode = RBU_BiomeDistributionMode.VanillaPure;
            IsMoon = false;
            Vacuum = false;
            MoonIndex = -1;
            ParentPlanetId = null;
            StarTypeDefName = null;
            WorldTypeDefName = null;
            OverallRainfall = -1;
            OverallTemperature = -1;
            Pollution = -1f;
            Dark = false;
            RequiredPlanetLayers.Clear();
        }

        /// <summary>UI-only selection used by faction rules; does not activate worldgen patches.</summary>
        public static void SetPreview(PlanetProfile profile)
        {
            if (profile == null) return;
            StarTypeDefName = profile.StarTypeDefName ?? string.Empty;
            WorldTypeDefName = profile.WorldTypeDefName ?? string.Empty;
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(StarTypeDefName);
            Dark = star != null && star.Dark;
        }

        /// <summary>UI-only selection for moons.</summary>
        public static void SetPreview(MoonProfile profile)
        {
            if (profile == null) return;
            StarTypeDefName = profile.StarTypeDefName ?? string.Empty;
            WorldTypeDefName = profile.WorldTypeDefName ?? string.Empty;
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(StarTypeDefName);
            Dark = star != null && star.Dark;
        }

        /// <summary>
        /// v7.3: generation reads the numeric primary share; the display string
        /// is only a legacy fallback for profiles written before the field.
        /// </summary>
        private static double BiasFromPercent(int percent)
        {
            return Math.Min(0.45, Math.Max(0.20, (percent - 25) / 100.0));
        }

        /// <summary>
        /// Legacy fallback: "Tropical rainforest 65%, Cold bog 21%, ..." -> 0.40 bias.
        /// The catalog primary weight is 45..70%; subtracting 25 leaves a
        /// gentle 0.20..0.45 preference instead of a hard override.
        /// </summary>
        private static double ParsePrimaryWeight(string distribution)
        {
            if (string.IsNullOrEmpty(distribution)) return 0.35;
            string[] parts = distribution.Split(new[] { '%' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return 0.35;
            string digits = string.Empty;
            for (int i = parts[0].Length - 1; i >= 0; i--)
            {
                if (char.IsDigit(parts[0][i])) digits = parts[0][i] + digits;
                else if (digits.Length > 0) break;
            }
            int weight;
            if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out weight)) return 0.35;
            return BiasFromPercent(weight);
        }
    }
}
