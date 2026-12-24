using System.Collections.Generic;
using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public sealed class GameCondition_RBUDark : GameCondition
    {
        public override int TransitionTicks => 0;

        public override float SkyTargetLerpFactor(Map map)
        {
            return 1f;
        }

        public override SkyTarget? SkyTarget(Map map)
        {
            if (!RBUDarkness.IsDark(map)) return null;
            return new SkyTarget(0f, GameCondition_NoSunlight.EclipseSkyColors, 1f, 0f);
        }
    }
    public static class RBUDarkness
    {
        private static Map cachedMap;
        private static int cachedTick = -1;
        private static bool cachedDark;
        private static readonly Dictionary<BiomeDef, RBU_LightExtension> BiomeCache =
            new Dictionary<BiomeDef, RBU_LightExtension>();
        public static bool IsDark(Map map)
        {
            if (map == null) return false;
            int tick = GenTicks.TicksGame;
            if (ReferenceEquals(map, cachedMap) && tick == cachedTick)
                return cachedDark;
            bool dark = ComputeIsDark(map);
            cachedMap = map;
            cachedTick = tick;
            cachedDark = dark;
            return dark;
        }
        private static bool ComputeIsDark(Map map)
        {
            if (RBU_CavernUtility.IsCavernTile(map.Tile)) return true;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null) return false;
            PlanetDocument doc = anchor.Moon ?? anchor.Planet;
            if (doc == null) return false;
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(doc.StarTypeDefName);
            if (star == null || !star.Dark) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(doc.WorldTypeDefName);
            if (world != null && world.DarkLightExempt) return false;
            if (world != null && world.LandmarkDarkLightExempt && HasExemptLandmark(map)) return false;
            if (HasExemptBiome(map)) return false;
            return true;
        }
        public static float NaturalLightMultiplier(Map map)
        {
            if (map == null) return 1f;
            if (RBU_CavernUtility.IsCavernTile(map.Tile)) return 0f;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null) return 1f;
            PlanetDocument doc = anchor.Moon ?? anchor.Planet;
            if (doc == null) return 1f;
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(doc.StarTypeDefName);
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(doc.WorldTypeDefName);
            float value = star != null ? star.LightGlow : 1f;
            if (world != null) value *= world.LightMultiplier;
            return RBUTypeCatalog.Clamp01(value);
        }
        private static bool HasExemptBiome(Map map)
        {
            BiomeDef biome = map.Biome;
            if (biome == null) return false;
            RBU_LightExtension ext;
            if (BiomeCache.TryGetValue(biome, out ext)) return ext != null && ext.allowNaturalLightInDark;
            ext = biome.GetModExtension<RBU_LightExtension>();
            BiomeCache[biome] = ext;
            return ext != null && ext.allowNaturalLightInDark;
        }
        private static bool HasExemptLandmark(Map map)
        {
            if (!ModsConfig.OdysseyActive) return false;
            Landmark landmark = Find.World != null ? Find.World.landmarks[map.Tile] : null;
            if (landmark == null || landmark.def == null) return false;
            RBU_LightExtension ext = landmark.def.GetModExtension<RBU_LightExtension>();
            return ext != null && ext.allowNaturalLightInDark;
        }
    }
}
