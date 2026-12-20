// v6.18: this targeted Forsaken-only biome-mode patch was removed.
// The generic fix lives in RBU_BiomePlanner.Choose: ClimateNormal (named
// ClimateScore before v7.35) gives zero/low-but-possible biome worker scores
// a baseline from the declared world-type weight, which covers all mod biome
// pools without world-name special cases.
