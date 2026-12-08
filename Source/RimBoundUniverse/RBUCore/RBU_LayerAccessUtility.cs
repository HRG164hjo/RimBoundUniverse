using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.15: make the atmosphere shell usable on worlds generated before the
    /// Factions world-gen step was added. Mirror Orbit's world objects onto the
    /// matching atmosphere tiles (same tile id, same direction). Idempotent:
    /// existing objects of the same def on the same tile are left alone.
    /// </summary>
    public static class RBU_LayerAccessUtility
    {
        public static void MirrorOrbitObjectsToAtmosphere()
        {
            WorldGrid grid = Find.WorldGrid;
            if (grid == null || Find.WorldObjects == null || grid.PlanetLayers == null) return;

            PlanetLayer orbit = null;
            PlanetLayer atmosphere = null;
            foreach (PlanetLayer layer in grid.PlanetLayers.Values)
            {
                string defName = layer != null && layer.Def != null ? layer.Def.defName : string.Empty;
                if (string.Equals(defName, "Orbit", System.StringComparison.Ordinal)) orbit = layer;
                else if (string.Equals(defName, "RBU_Atmosphere", System.StringComparison.Ordinal)) atmosphere = layer;
            }
            if (orbit == null || atmosphere == null) return;

            List<WorldObject> orbitObjects = Find.WorldObjects.AllWorldObjectsOnLayer(orbit);
            if (orbitObjects == null || orbitObjects.Count == 0) return;

            int mirrored = 0;
            for (int i = 0; i < orbitObjects.Count; i++)
            {
                WorldObject source = orbitObjects[i];
                if (source == null || !source.Tile.Valid || source.def == null) continue;
                int tileId = source.Tile.tileId;
                if (tileId < 0 || tileId >= atmosphere.TilesCount) continue;

                PlanetTile target = new PlanetTile(tileId, atmosphere);
                if (Find.WorldObjects.AnyWorldObjectAt(target, source.def)) continue;

                WorldObject copy = WorldObjectMaker.MakeWorldObject(source.def);
                copy.Tile = target;
                copy.SetFaction(source.Faction);
                INameableWorldObject sourceNamed = source as INameableWorldObject;
                INameableWorldObject copyNamed = copy as INameableWorldObject;
                if (sourceNamed != null && copyNamed != null)
                    copyNamed.Name = sourceNamed.Name;
                Find.WorldObjects.Add(copy);
                mirrored++;
            }
            if (mirrored > 0)
                RBULog.Dev("RBU atmosphere access: mirrored " + mirrored + " orbit world object(s).");
        }
    }
}
