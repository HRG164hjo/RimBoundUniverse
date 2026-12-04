using System;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// v4.0: shared worker for RBU lunar surface zones. It keeps all three
    /// moon biomes off ordinary planets while allowing them on the current
    /// single atmosphere/vacuum shell definitions (plus legacy names still
    /// present in old saves).
    ///
    /// v4.4: the score is now gated by RBU_BiomeIsolationUtility. Previously it
    /// returned 100f on every Surface tile, so the three moon zones won
    /// BiomeFrom's highest-score competition on EVERY planet - including the
    /// grass world that was observed as 94% RBU_RockyMoonZone in its save.
    /// Now a moon zone scores positively only while an active RBU WorldType
    /// declares it (e.g. RBU_Moon_Vacuum), and -100f everywhere else.
    /// </summary>
    public class BiomeWorker_RBUMoonZone : BiomeWorker
    {
        public override bool CanPlaceOnLayer(BiomeDef biome, PlanetLayer layer)
        {
            if (layer == null || layer.Def == null) return false;
            string name = layer.Def.defName ?? string.Empty;
            return string.Equals(name, "Surface", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_Atmosphere", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_VacuumAtmosphere", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_MoonAtmosphere", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_MoonVacuum", StringComparison.Ordinal);
        }

        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            return RBU_BiomeIsolationUtility.GateScore(biome, 100f);
        }
    }
}
