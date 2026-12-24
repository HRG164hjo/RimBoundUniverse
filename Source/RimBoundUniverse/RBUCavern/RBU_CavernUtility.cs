using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// Shared helpers for the RBU underground PlanetLayer (v5.5).
    ///
    /// Design summary (see docs 3.3.1): the cavern layer is a second
    /// <see cref="SurfaceLayer"/> concentric with the root surface layer. From
    /// v5.5 it is deliberately SMALLER than the surface (LAO-style): the radius
    /// is scaled by <see cref="RadiusFactor"/> and the camera altitude offset is
    /// shifted by the same delta, so the world camera keeps the exact same
    /// framing as the surface while looking at an inner globe. Vanilla
    /// WorldCameraDriver measures altitude as an absolute distance from the
    /// layer origin and applies <c>PlanetLayer.extraCameraAltitude</c> on top
    /// (WorldCameraDriver.cs:415-433), which is what makes a smaller sphere
    /// usable without touching the camera code.
    ///
    /// Tiles stay 1:1: WorldGrid.RegisterPlanetLayer gives every non-surface
    /// layer the surface's viewCenter and viewAngle (WorldGrid.cs:186-194), and
    /// PlanetLayer.Subdivide/ShouldDiscardGeneratedTile only depend on
    /// subdivisions + viewAngle, never on radius. So tile id N on the surface
    /// and tile id N in the caves point in the same direction.
    /// </summary>
    public static class RBU_CavernUtility
    {
        public const string LayerDefName = "RBU_Caverns";
        public const string SettingsDefName = "RBU_CavernsSettings";
        public const string GenStepDefName = "RBU_CavernTerrain";
        public const string SetupTag = "RBU_Caverns";

        public const string RockBiomeName = "RBU_CavernRock";
        public const string MossBiomeName = "RBU_CavernMoss";
        public const string LakeBiomeName = "RBU_CavernSoaken";

        public const string MapGeneratorDefName = "RBU_CavernMap";
        public const string MapParentDefName = "RBU_CavernMapParent";
        /// <summary>v6.11: both ends of a drilled shaft are Camp maps that stay
        /// alive even when nobody is present.</summary>
        public const string CampDefName = "RBU_CavernCamp";
        public const string ShaftDownDefName = "RBU_CavernShaftDown";
        public const string ShaftUpDefName = "RBU_CavernShaftUp";

        /// <summary>Cavern radius as a fraction of the surface radius. 0.86
        /// reads as a visibly smaller inner globe while keeping the same tile
        /// granularity and the same camera framing.</summary>
        public const float RadiusFactor = 0.75f;
        /// <summary>v6.30: keep the inner globe usable even on a minimum-size
        /// 40-radius body (40 * 0.75 = 30).</summary>
        public const float MinRadius = 30f;

        private static BiomeDef rockBiome;
        private static BiomeDef mossBiome;
        private static BiomeDef lakeBiome;

        public static bool IsCavernLayer(PlanetLayer layer)
        {
            return layer != null && layer.Def != null &&
                   string.Equals(layer.Def.defName, LayerDefName, StringComparison.Ordinal);
        }

        public static bool IsSurfaceLayer(PlanetLayer layer)
        {
            if (layer == null) return false;
            if (layer.IsRootSurface) return true;
            return layer.Def != null &&
                   string.Equals(layer.Def.defName, "Surface", StringComparison.Ordinal);
        }

        public static bool IsCavernTile(PlanetTile tile)
        {
            return tile.Valid && IsCavernLayer(tile.Layer);
        }

        /// <summary>
        /// v5.5: the underground is drill-only. Nothing may be launched into or
        /// out of it by gravship or transport pods; the only doors are the
        /// <see cref="Building_RBUCavernShaft"/> buildings.
        /// </summary>
        public static bool IsDrillOnlyLayer(PlanetLayer layer)
        {
            return IsCavernLayer(layer);
        }

        public static bool IsDrillOnlyTile(PlanetTile tile)
        {
            return tile.Valid && IsDrillOnlyLayer(tile.Layer);
        }

        public static float CavernRadiusFor(float surfaceRadius)
        {
            float radius = surfaceRadius * RadiusFactor;
            return radius < MinRadius ? MinRadius : radius;
        }

        /// <summary>Camera offset that keeps the cavern globe framed exactly like
        /// the surface: the vanilla camera sits at an absolute distance from the
        /// origin, so shrinking the radius by d must lower the camera by d.</summary>
        public static float CameraAltitudeOffsetFor(float surfaceRadius)
        {
            return CavernRadiusFor(surfaceRadius) - surfaceRadius;
        }

        public static bool TryGetCavernLayer(out PlanetLayer layer)
        {
            layer = null;
            if (Find.World == null || Find.WorldGrid == null) return false;
            return Find.WorldGrid.TryGetLayerByTag(SetupTag, out layer) && layer != null;
        }

        public static bool TryGetSurfaceLayer(out PlanetLayer layer)
        {
            layer = null;
            if (Find.World == null || Find.WorldGrid == null) return false;
            layer = Find.WorldGrid.Surface;
            return layer != null;
        }

        /// <summary>
        /// Surface tile -> the cavern tile straight below it. Same tile id
        /// whenever the grids line up (they always do, see the class doc); the
        /// closest-tile query is only a safety net for hand-edited layer sizes.
        /// </summary>
        public static PlanetTile CavernTileFor(PlanetTile surfaceTile)
        {
            PlanetLayer cavern;
            if (!TryGetCavernLayer(out cavern)) return PlanetTile.Invalid;
            if (!surfaceTile.Valid) return PlanetTile.Invalid;
            if (surfaceTile.tileId >= 0 && surfaceTile.tileId < cavern.TilesCount)
                return new PlanetTile(surfaceTile.tileId, cavern);
            return cavern.GetClosestTile_NewTemp(surfaceTile);
        }

        public static PlanetTile SurfaceTileFor(PlanetTile cavernTile)
        {
            PlanetLayer surface;
            if (!TryGetSurfaceLayer(out surface)) return PlanetTile.Invalid;
            if (!cavernTile.Valid) return PlanetTile.Invalid;
            if (cavernTile.tileId >= 0 && cavernTile.tileId < surface.TilesCount)
                return new PlanetTile(cavernTile.tileId, surface);
            return surface.GetClosestTile_NewTemp(cavernTile);
        }

        /// <summary>
        /// Drilling must never strand the player inside solid rock, so a cavern
        /// tile that was impassable becomes a mountain tile of the cavern biome
        /// when the drill reaches it. If that tile is not already part of the
        /// tunnel network, the shortest chain of tiles towards the nearest
        /// passable tile is opened as well, so caravans can walk in and out.
        /// </summary>
        public static void OpenCavernTile(PlanetTile cavernTile)
        {
            if (!IsCavernTile(cavernTile)) return;
            PlanetLayer layer = cavernTile.Layer;
            Tile tile = Find.WorldGrid[cavernTile];
            if (tile == null) return;

            bool changed = false;
            if (tile.hilliness == Hilliness.Impassable)
            {
                tile.hilliness = Hilliness.Mountainous;
                changed = true;
            }
            if (tile.PrimaryBiome == null || tile.PrimaryBiome.impassable)
            {
                tile.PrimaryBiome = MossBiome(layer);
                changed = true;
            }
            if (!changed) return;

            if (PathGrid != null) PathGrid.RecalculateLayerPerceivedPathCosts(layer);
            ConnectToTunnelNetwork(cavernTile, layer);
        }

        private static WorldPathGrid PathGrid =>
            Find.World != null ? Find.World.pathGrid : null;

        private static void ConnectToTunnelNetwork(PlanetTile start, PlanetLayer layer)
        {
            if (PathGrid == null) return;
            int count = layer.TilesCount;
            if (count <= 0) return;
            if (!PathGrid.Passable(start)) return;

            bool[] seen = new bool[count];
            int[] parent = new int[count];
            for (int i = 0; i < count; i++) parent[i] = -1;

            Queue<PlanetTile> queue = new Queue<PlanetTile>();
            queue.Enqueue(start);
            seen[start.tileId] = true;

            List<PlanetTile> neighbours = new List<PlanetTile>();
            int guard = 0;
            while (queue.Count > 0 && guard++ < count)
            {
                PlanetTile current = queue.Dequeue();
                if (current != start && PathGrid.Passable(current))
                {
                    // Walk back and open every tile on the chain.
                    PlanetTile walk = current;
                    int safety = 0;
                    while (walk.Valid && walk != start && safety++ < count)
                    {
                        Tile t = Find.WorldGrid[walk];
                        if (t != null && t.hilliness == Hilliness.Impassable)
                        {
                            t.hilliness = Hilliness.Mountainous;
                            if (t.PrimaryBiome == null || t.PrimaryBiome.impassable)
                                t.PrimaryBiome = MossBiome(layer);
                        }
                        int p = parent[walk.tileId];
                        if (p < 0 || p == walk.tileId) break;
                        walk = new PlanetTile(p, layer);
                    }
                    PathGrid.RecalculateLayerPerceivedPathCosts(layer);
                    return;
                }

                neighbours.Clear();
                layer.GetTileNeighbors(current, neighbours);
                for (int i = 0; i < neighbours.Count; i++)
                {
                    PlanetTile n = neighbours[i];
                    if (!n.Valid || seen[n.tileId]) continue;
                    seen[n.tileId] = true;
                    parent[n.tileId] = current.tileId;
                    queue.Enqueue(n);
                }
            }
        }

        /// <summary>
        /// Only the selected layer renders and receives raycasts. The cavern
        /// globe sits inside the surface globe, so leaving the outer shells
        /// visible while underground would simply hide the caves behind the
        /// planet - hence the underground hides every other layer, and the
        /// underground itself is hidden whenever it is not the selected layer.
        /// Every layer that is not part of the pair keeps vanilla behaviour.
        /// </summary>
        public static bool CoincidentPairAllows(PlanetLayer layer)
        {
            if (layer == null) return true;
            bool layerIsCavern = IsCavernLayer(layer);

            // PlanetLayer.Selected dereferences Find.World; keep the caves hidden
            // rather than throwing when no world exists yet.
            if (Find.World == null) return !layerIsCavern;

            PlanetLayer selected = PlanetLayer.Selected;
            if (selected == layer) return true;
            if (layerIsCavern) return false;
            // Other mod layers that sit INSIDE the cavern sphere do not occlude
            // it; only outer shells would. Non-cavern selections never hide
            // other mod layers.
            if (IsCavernLayer(selected)) return layer.Radius < selected.Radius;
            return true;
        }

        public static void ResolveCoincidentVisibility(PlanetLayer layer, ref bool visible)
        {
            if (!visible) return;
            if (!CoincidentPairAllows(layer)) visible = false;
        }

        public static void ResolveCoincidentRaycastable(PlanetLayer layer, ref bool raycastable)
        {
            if (!raycastable) return;
            if (!CoincidentPairAllows(layer)) raycastable = false;
        }

        public static BiomeDef RockBiome(PlanetLayer layer)
        {
            if (rockBiome == null) rockBiome = DefDatabase<BiomeDef>.GetNamedSilentFail(RockBiomeName);
            return rockBiome ?? FallbackBiome(layer);
        }

        public static BiomeDef MossBiome(PlanetLayer layer)
        {
            if (mossBiome == null) mossBiome = DefDatabase<BiomeDef>.GetNamedSilentFail(MossBiomeName);
            return mossBiome ?? FallbackBiome(layer);
        }

        public static BiomeDef LakeBiome(PlanetLayer layer)
        {
            if (lakeBiome == null) lakeBiome = DefDatabase<BiomeDef>.GetNamedSilentFail(LakeBiomeName);
            return lakeBiome ?? FallbackBiome(layer);
        }

        private static BiomeDef FallbackBiome(PlanetLayer layer)
        {
            if (layer != null && layer.Def != null) return layer.Def.DefaultBiome;
            return BiomeDefOf.TemperateForest;
        }

        /// <summary>Clears the cached biome lookups (used by dev verification).</summary>
        public static void ResetBiomeCache()
        {
            rockBiome = null;
            mossBiome = null;
            lakeBiome = null;
        }
    }
}
