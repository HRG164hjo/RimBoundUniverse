namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.4: single place for Def/layer names that appear in more than one
    /// source file. Literal UI labels stay in their own files; these are the
    /// identifiers that must agree with XML or the mod silently breaks when a
    /// def is renamed.
    /// </summary>
    public static class RBUDefNames
    {
        // Planet layers (PlanetLayerDef defName / scenario tags).
        public const string SurfaceLayer = "Surface";
        public const string OrbitLayer = "Orbit";
        public const string CavernsLayer = "RBU_Caverns";

        // Biomes referenced by name in generation rules.
        public const string TemperateForest = "TemperateForest";
        public const string VacuumRegolith = "RBU_VacuumRegolith";
        public const string RockyMoonZone = "RBU_RockyMoonZone";
        public const string SandyMoonZone = "RBU_SandyMoonZone";
        public const string CavernRock = "RBU_CavernRock";
        public const string CavernMoss = "RBU_CavernMoss";
        public const string CavernSoaken = "RBU_CavernSoaken";

        // World types referenced by generation/fallback code.
        public const string MoonVacuum = "RBU_Moon_Vacuum";
        public const string MoonTemperate = "RBU_Moon_Temperate";
    }
}
