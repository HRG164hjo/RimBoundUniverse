// Disabled in v7.0.14.
//
// Removing the temporary player Settlement after Game.InitNewGame calls
// MapParent.PostRemove -> Game.DeinitAndRemoveMap(Map), which disposes the map
// that was just generated and leaves Find.CurrentMap pointing at a dead map.
// The world-map settlement marker therefore stays until a safe map-parent
// handoff is implemented.
