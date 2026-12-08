using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// Dark-star lighting. The condition itself is permanent and uses the
    /// vanilla SkyTarget path so GlowGrid, solar panels and mood all see the
    /// same zero natural light value.
    /// </summary>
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

    /// <summary>Runtime lookup shared by the condition and the SkyManager guard.</summary>
    public static class RBUDarkness
    {
        public static bool IsDark(Map map)
        {
            if (map == null) return false;
            // v5.4: maps generated on the RBU_Caverns layer are underground and
            // never receive natural light, regardless of the parent star.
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
            if (map.Biome == null) return false;
            RBU_LightExtension ext = map.Biome.GetModExtension<RBU_LightExtension>();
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
