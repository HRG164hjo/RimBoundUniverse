using System;
using System.Collections.Generic;
using System.Globalization;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.9: parses &lt;weightRange&gt;(min,max)&lt;/weightRange&gt; and turns
    /// it into one deterministic, per-owner weight. The owner is a star system
    /// for allowedWorldTypes and a planet/moon id for biome pools, so every
    /// entry keeps a stable weight for the whole star/planet instead of
    /// changing from tile to tile.
    /// </summary>
    public static class RBUWeightRange
    {
        private static readonly char[] Separators = { ',', '，', ';', '；', ' ', '\t' };

        public static bool TryParse(string text, out float min, out float max)
        {
            min = 0f;
            max = 0f;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            if (s.Length >= 2 && s[0] == '(' && s[s.Length - 1] == ')')
                s = s.Substring(1, s.Length - 2).Trim();
            string[] parts = s.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) return false;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out min)) return false;
            if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out max)) return false;
            if (float.IsNaN(min) || float.IsNaN(max) || float.IsInfinity(min) || float.IsInfinity(max)) return false;
            if (max < min)
            {
                float tmp = min;
                min = max;
                max = tmp;
            }
            min = Math.Max(0f, min);
            max = Math.Max(0f, max);
            return true;
        }

        /// <summary>Stable 0..1 fraction of a 64-bit hash.</summary>
        public static float Hash01(ulong hash)
        {
            return (float)((hash >> 11) * (1.0 / 9007199254740992.0));
        }
    }

    /// <summary>
    /// Verse-free mirror of RimWorld.TechLevel so the headless harness can
    /// verify min-tech rules without loading the game assemblies.
    /// </summary>
    public enum RBUTechLevel : byte
    {
        Undefined = 0,
        Animal = 1,
        Neolithic = 2,
        Medieval = 3,
        Industrial = 4,
        Spacer = 5,
        Ultra = 6,
        Archotech = 7
    }

    public enum RBUWorldKind : byte
    {
        Any = 0,
        Planet = 1,
        Moon = 2
    }

    public sealed class RBUWeightedDef
    {
        public string DefName;
        /// <summary>Fixed weight, or the midpoint of a declared range.</summary>
        public float Weight;
        public float MinWeight;
        public float MaxWeight;
        public bool HasWeightRange;

        public RBUWeightedDef() { }

        public RBUWeightedDef(string defName, float weight)
        {
            DefName = defName;
            Weight = Math.Max(0f, weight);
        }

        public RBUWeightedDef(string defName, float weight, float min, float max)
            : this(defName, weight)
        {
            MinWeight = Math.Min(min, max);
            MaxWeight = Math.Max(min, max);
            HasWeightRange = true;
        }

        /// <summary>Resolved weight for one star/planet. Ranged entries are
        /// drawn once from the owner's seed; legacy fixed entries are unchanged.</summary>
        public float WeightFor(ulong seed)
        {
            if (!HasWeightRange) return Weight;
            // Hash first: callers may pass a seed that is itself a small
            // integer, and the top 53 bits of those would all be zero.
            float t = RBUWeightRange.Hash01(UniverseIds.Hash64(seed));
            float span = MaxWeight - MinWeight;
            return span <= 0f ? MinWeight : MinWeight + t * span;
        }

        /// <summary>Static membership test: a range that can roll above zero
        /// keeps the def in the allowed pool even if this owner rolled zero.</summary>
        public bool CanHaveWeight
        {
            get { return HasWeightRange ? MaxWeight > 0f : Weight > 0f; }
        }
    }

    /// <summary>Pure-data form of RBU_StarTypeDef.</summary>
    public sealed class RBUStarTypeData
    {
        public string DefName;
        public string Label;
        public float SelectionWeight = 1f;
        public float IconR = 1f;
        public float IconG = 1f;
        public float IconB = 1f;
        public float IconA = 1f;
        public string IconPath;
        /// <summary>v4.7: small icon for the universe-level star map; falls back to IconPath.</summary>
        public string TinyIconPath;
        public int TemperatureShift;
        public int RainfallShift;
        public float Pollution = 0.05f;
        public float LightGlow = 1f;
        public bool Dark;
        public readonly List<string> GameConditionDefs = new List<string>();
        public readonly List<RBUWeightedDef> AllowedWorldTypes = new List<RBUWeightedDef>();
        /// <summary>v6.27: fixed-type chance for Planet bodies.</summary>
        public float FixedPlanetChance = 1f;

        /// <summary>v6.27: fixed-type chance for Moon bodies.</summary>
        public float FixedMoonChance = 1f;

        public float EffectiveFixedWorldTypeChance
        {
            get { return EffectiveFixedChance(RBUWorldKind.Planet); }
        }

        public float EffectiveFixedChance(RBUWorldKind kind)
        {
            return RBUTypeCatalog.Clamp01(kind == RBUWorldKind.Moon ? FixedMoonChance : FixedPlanetChance);
        }
    }

    /// <summary>Pure-data form of RBU_WorldTypeDef.</summary>
    public sealed class RBUWorldTypeData
    {
        public string DefName;
        public string Label;
        public RBUWorldKind WorldKind = RBUWorldKind.Any;
        public int Tier;
        public bool Habitable;

        /// <summary>
        /// v7.45: true when the body is airless on EVERY PlanetLayer, meaning
        /// &lt;habitable&gt;false&lt;/habitable&gt;.
        ///
        /// v7.44 derived this from the layer chain (a declared RBU_Atmosphere
        /// meant "has air"), because RBU_World_Volcanic and RBU_World_Desert
        /// declared false while requiring RBU_Atmosphere. v7.45 settles that by
        /// authoring instead: those two are now habitable=true (Volcanic also
        /// moved to RBU_VacuumAtmosphere), so the flag and the layer chain agree
        /// and the flag can be trusted directly again. See
        /// RBU_BiomePlanner for the forced rewrite this drives.
        ///
        /// A world type that omits the element keeps the C# default of true, so
        /// vanilla-style and third-party worlds are unaffected.
        /// </summary>
        public bool IsAirless
        {
            get { return !Habitable; }
        }

        public string IconPath;
        /// <summary>v7.47: optional icon tint from RBU_WorldTypeDef.iconColor; false means the XML element was omitted.</summary>
        public bool HasIconColor;
        public float IconR = 1f;
        public float IconG = 1f;
        public float IconB = 1f;
        public float IconA = 1f;
        public readonly List<RBUWeightedDef> AllowedBiomes = new List<RBUWeightedDef>();
        /// <summary>
        /// v6.5: biome pool per PlanetLayer tag. An entry with an empty list is
        /// an explicit "vanilla default" declaration for that layer.
        /// </summary>
        public readonly Dictionary<string, List<RBUWeightedDef>> AllowedBiomesByLayer =
            new Dictionary<string, List<RBUWeightedDef>>(StringComparer.Ordinal);
        public readonly List<string> BannedBiomes = new List<string>();
        /// <summary>
        /// v7.35: null means "roll the layout from the planet seed"
        /// (RBU_BiomeDistribution.ChooseMode). A value pins it.
        /// </summary>
        public RBU_BiomeDistributionMode? ForcedWorldGenMode;
        public int TemperatureOffsetMin;
        public int TemperatureOffsetMax;
        public int RainfallShift;
        /// <summary>Null means Archotech. Animal is the default (least restrictive).</summary>
        public RBUTechLevel? MinTechLevelHabitat = RBUTechLevel.Animal;
        public readonly List<string> DisallowedFactions = new List<string>();
        public readonly List<string> ForcedFactions = new List<string>();
        public readonly List<string> RequiredPlanetLayers = new List<string>();
        public float LightMultiplier = 1f;
        public bool DarkLightExempt;
        public bool LandmarkDarkLightExempt;
        public readonly List<string> GameConditionDefs = new List<string>();

        public RBUTechLevel EffectiveMinTechLevel
        {
            get
            {
                RBUTechLevel? level = MinTechLevelHabitat;
                if (!level.HasValue) return RBUTechLevel.Archotech;
                return level.Value == RBUTechLevel.Undefined ? RBUTechLevel.Animal : level.Value;
            }
        }
    }
}
