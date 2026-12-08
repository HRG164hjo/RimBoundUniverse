// v6.18: this targeted Forsaken-only biome-mode patch was removed.
// The generic fix now lives in RBU_BiomePlanner.Choose: ClimateScore gives
// zero/low-but-possible biome worker scores a fallback from the declared
// world-type weight, which covers all mod biome pools without world-name
// special cases.
