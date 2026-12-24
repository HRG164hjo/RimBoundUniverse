using System;
using System.Collections.Generic;
using System.Reflection;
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
    ///
    /// With Layered Atmosphere and Orbit active, RBU_Atmosphere is the LAO
    /// atmosphere layer instead: its world objects are LAO's atmospheric
    /// generated locations (floating islands), not mirrored orbit objects.
    /// </summary>
    public static class RBU_LayerAccessUtility
    {
        private const string LaoAtmosphereDefName = "LAO_Atmosphere";

        public static void MirrorOrbitObjectsToAtmosphere()
        {
            WorldGrid grid = Find.WorldGrid;
            if (grid == null || Find.WorldObjects == null || grid.PlanetLayers == null) return;

            PlanetLayer orbit = null;
            PlanetLayer atmosphere = null;
            foreach (PlanetLayer layer in grid.PlanetLayers.Values)
            {
                string defName = layer != null && layer.Def != null ? layer.Def.defName : string.Empty;
                if (string.Equals(defName, "Orbit", StringComparison.Ordinal)) orbit = layer;
                else if (string.Equals(defName, "RBU_Atmosphere", StringComparison.Ordinal)) atmosphere = layer;
            }
            if (orbit == null || atmosphere == null) return;

            List<WorldObject> orbitObjects = Find.WorldObjects.AllWorldObjectsOnLayer(orbit);
            if (orbitObjects == null) orbitObjects = new List<WorldObject>();

            if (DefDatabase<WorldObjectDef>.GetNamedSilentFail(LaoAtmosphereDefName) != null)
            {
                RemoveMirroredOrbitObjects(atmosphere, orbitObjects);
                EnsureAtmosphereGeneratedLocations(atmosphere);
                return;
            }

            if (orbitObjects.Count == 0) return;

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

        private static void RemoveMirroredOrbitObjects(PlanetLayer atmosphere, List<WorldObject> orbitObjects)
        {
            if (atmosphere == null || orbitObjects == null || orbitObjects.Count == 0) return;
            HashSet<string> orbitKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < orbitObjects.Count; i++)
            {
                WorldObject source = orbitObjects[i];
                if (source == null || source.def == null || !source.Tile.Valid) continue;
                orbitKeys.Add(source.def.defName + "@" + source.Tile.tileId);
            }
            if (orbitKeys.Count == 0) return;

            List<WorldObject> atmosphereObjects = Find.WorldObjects.AllWorldObjectsOnLayer(atmosphere);
            if (atmosphereObjects == null || atmosphereObjects.Count == 0) return;
            List<WorldObject> remove = new List<WorldObject>();
            for (int i = 0; i < atmosphereObjects.Count; i++)
            {
                WorldObject obj = atmosphereObjects[i];
                if (obj == null || obj.def == null || !obj.Tile.Valid) continue;
                if (obj.isGeneratedLocation) continue;
                if (obj is MapParent mapParent && mapParent.HasMap) continue;
                if (!orbitKeys.Contains(obj.def.defName + "@" + obj.Tile.tileId)) continue;
                remove.Add(obj);
            }
            for (int i = 0; i < remove.Count; i++)
                Find.WorldObjects.Remove(remove[i]);
            if (remove.Count > 0)
                RBULog.Dev("RBU atmosphere access: removed " + remove.Count +
                           " mirrored orbit world object(s) for LAO atmosphere.");
        }

        private static void EnsureAtmosphereGeneratedLocations(PlanetLayer atmosphere)
        {
            if (atmosphere == null || Find.World == null) return;
            try
            {
                WorldComponent_LocationGenerator generator =
                    Find.World.GetComponent<WorldComponent_LocationGenerator>();
                if (generator == null) return;
                List<WorldObject> objects = Find.WorldObjects.AllWorldObjectsOnLayer(atmosphere);
                if (objects != null)
                {
                    for (int i = 0; i < objects.Count; i++)
                    {
                        if (objects[i] != null && objects[i].isGeneratedLocation) return;
                    }
                }
                MethodInfo method = typeof(WorldComponent_LocationGenerator).GetMethod(
                    "GenerateUntilTarget", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(PlanetLayer) }, null);
                if (method != null) method.Invoke(generator, new object[] { atmosphere });
            }
            catch (Exception)
            {
            }
        }
    }
}
