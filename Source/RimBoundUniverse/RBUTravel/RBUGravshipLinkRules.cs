using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// L1 multi-engine centralization rules.
    ///
    /// The primary engine is the single effective grav engine of a ship:
    ///   * every CompGravshipFacility links to it (secondary engines keep no
    ///     gravship facility links);
    ///   * a facility's distance is satisfied by ANY engine of the drive array,
    ///     while the link itself belongs to the primary;
    ///   * the per-facility-def maxSimultaneous cap is multiplied by the engine
    ///     count, matching what separate engines used to provide in aggregate.
    ///
    /// Only active after RBU_AdvancedGravJump and only for player-owned engines;
    /// a single engine keeps vanilla behaviour untouched.
    /// </summary>
    internal static class RBUGravshipLinkRules
    {
        internal static bool TryGetCentralizedEngines(Building_GravEngine engine, out List<Building_GravEngine> engines)
        {
            engines = null;
            if (engine == null || engine.Map == null || engine.Faction != Faction.OfPlayer) return false;
            if (!RBUGravEngineSet.AdvancedDone) return false;
            List<Building_GravEngine> list = RBUGravEngineSet.CollectCached(engine.Map);
            if (list == null || list.Count <= 1) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == engine)
                {
                    engines = list;
                    return true;
                }
            }
            return false;
        }

        internal static bool TryGetCentralizedEngines(Map map, out List<Building_GravEngine> engines)
        {
            engines = null;
            if (map == null || !RBUGravEngineSet.AdvancedDone) return false;
            List<Building_GravEngine> list = RBUGravEngineSet.CollectCached(map);
            if (list == null || list.Count <= 1) return false;
            engines = list;
            return true;
        }

        internal static int EffectiveMaxSimultaneous(CompProperties_Facility props, int engineCount)
        {
            if (props == null || props.maxSimultaneous <= 0 || engineCount <= 0) return 0;
            long cap = (long)props.maxSimultaneous * engineCount;
            return cap > int.MaxValue ? int.MaxValue : (int)cap;
        }

        internal static bool IsGravshipFacilityDef(ThingDef def)
        {
            return def != null && def.GetCompProperties<CompProperties_GravshipFacility>() != null;
        }

        private static Vector3 EngineCenter(Building_GravEngine engine)
        {
            return GenThing.TrueCenter(engine.Position, engine.Rotation, engine.def.size, engine.def.Altitude);
        }

        internal static float DistanceToEngineSquared(Building_GravEngine engine,
            ThingDef facilityDef, IntVec3 facilityPos, Rot4 facilityRot)
        {
            if (engine == null || facilityDef == null) return float.MaxValue;
            Vector3 a = EngineCenter(engine);
            Vector3 b = GenThing.TrueCenter(facilityPos, facilityRot, facilityDef.size, facilityDef.Altitude);
            return (a - b).sqrMagnitude;
        }

        internal static Building_GravEngine NearestEngine(List<Building_GravEngine> engines,
            ThingDef facilityDef, IntVec3 facilityPos, Rot4 facilityRot)
        {
            if (engines == null) return null;
            Building_GravEngine best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                if (engine == null || !engine.Spawned || engine.Map == null) continue;
                float distance = DistanceToEngineSquared(engine, facilityDef, facilityPos, facilityRot);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = engine;
                }
            }
            return best;
        }

        internal static float DistanceToNearestEngineSquared(List<Building_GravEngine> engines,
            ThingDef facilityDef, IntVec3 facilityPos, Rot4 facilityRot)
        {
            Building_GravEngine nearest = NearestEngine(engines, facilityDef, facilityPos, facilityRot);
            return nearest == null
                ? float.MaxValue
                : DistanceToEngineSquared(nearest, facilityDef, facilityPos, facilityRot);
        }

        private static bool HasLineOfSight(Building_GravEngine engine, ThingDef facilityDef,
            IntVec3 facilityPos, Rot4 facilityRot, Map map)
        {
            if (engine == null || facilityDef == null || map == null) return false;
            CellRect startRect = GenAdj.OccupiedRect(engine.Position, engine.Rotation, engine.def.size);
            CellRect endRect = GenAdj.OccupiedRect(facilityPos, facilityRot, facilityDef.size);
            for (int z = startRect.minZ; z <= startRect.maxZ; z++)
            {
                for (int x = startRect.minX; x <= startRect.maxX; x++)
                {
                    for (int ez = endRect.minZ; ez <= endRect.maxZ; ez++)
                    {
                        for (int ex = endRect.minX; ex <= endRect.maxX; ex++)
                        {
                            if (GenSight.LineOfSight(new IntVec3(x, 0, z), new IntVec3(ex, 0, ez),
                                    map, startRect, endRect))
                                return true;
                        }
                    }
                }
            }
            return false;
        }

        internal static bool CanPotentiallyLink(Building_GravEngine primary, ThingDef facilityDef,
            IntVec3 facilityPos, Rot4 facilityRot, List<Building_GravEngine> engines, Thing facilityToIgnore = null)
        {
            if (primary == null || facilityDef == null || engines == null || engines.Count == 0) return false;
            CompProperties_Facility props = facilityDef.GetCompProperties<CompProperties_Facility>();
            if (props == null) return false;
            // Engine parents are never medical beds; a medical-bed-only facility
            // therefore cannot link to them.
            if (props.canLinkToMedBedsOnly) return false;

            Building_GravEngine nearest = NearestEngine(engines, facilityDef, facilityPos, facilityRot);
            if (nearest == null) return false;
            Map map = nearest.Map;
            if (map == null) return false;
            if (!CompAffectedByFacilities.CanPotentiallyLinkTo_Static(
                    facilityDef, facilityPos, facilityRot,
                    nearest.def, nearest.Position, nearest.Rotation, map))
                return false;
            if (props.requiresLOS && !HasLineOfSight(nearest, facilityDef, facilityPos, facilityRot, map))
                return false;

            int cap = EffectiveMaxSimultaneous(props, engines.Count);
            if (cap <= 0) return false;
            int count = 0;
            CompAffectedByFacilities affected = primary.TryGetComp<CompAffectedByFacilities>();
            List<Thing> linked = affected != null ? affected.LinkedFacilitiesListForReading : null;
            if (linked != null)
            {
                for (int i = 0; i < linked.Count; i++)
                {
                    Thing thing = linked[i];
                    if (thing == null || thing == facilityToIgnore) continue;
                    if (thing.def == facilityDef) count++;
                }
            }
            return count < cap;
        }

        internal static bool CanLink(CompAffectedByFacilities engineAffected, Building_GravEngine engine,
            Thing facility, List<Building_GravEngine> engines)
        {
            if (engineAffected == null || engine == null || facility == null || engines == null) return false;
            if (engines[0] != engine) return false;
            if (!facility.Spawned || facility.Map != engine.Map) return false;
            CompGravshipFacility grav = facility.TryGetComp<CompGravshipFacility>();
            if (grav == null || !grav.CanLink()) return false;
            List<Thing> linked = engineAffected.LinkedFacilitiesListForReading;
            if (linked != null && linked.Contains(facility)) return false;
            return CanPotentiallyLink(engine, facility.def, facility.Position, facility.Rotation,
                engines, facility);
        }

        internal static List<Thing> DesiredFacilityThings(Building_GravEngine primary,
            List<Building_GravEngine> engines)
        {
            List<Thing> result = new List<Thing>();
            if (primary == null || primary.Map == null || engines == null) return result;
            CompProperties_AffectedByFacilities props =
                primary.def.GetCompProperties<CompProperties_AffectedByFacilities>();
            if (props == null || props.linkableFacilities == null) return result;

            HashSet<ThingDef> seenDefs = new HashSet<ThingDef>();
            for (int d = 0; d < props.linkableFacilities.Count; d++)
            {
                ThingDef def = props.linkableFacilities[d];
                if (def == null || !seenDefs.Add(def)) continue;
                List<Thing> candidates = primary.Map.listerThings.ThingsOfDef(def);
                for (int i = 0; i < candidates.Count; i++)
                {
                    Thing thing = candidates[i];
                    if (thing == null || !thing.Spawned || thing.Map != primary.Map) continue;
                    if (thing.TryGetComp<CompGravshipFacility>() == null) continue;
                    result.Add(thing);
                }
            }
            result.Sort(delegate(Thing a, Thing b)
            {
                float da = DistanceToNearestEngineSquared(engines, a.def, a.Position, a.Rotation);
                float db = DistanceToNearestEngineSquared(engines, b.def, b.Position, b.Rotation);
                int cmp = da.CompareTo(db);
                return cmp != 0 ? cmp : a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            return result;
        }

        internal static void RebuildEngineLinks(CompAffectedByFacilities engineAffected,
            Building_GravEngine engine, List<Building_GravEngine> engines)
        {
            if (engineAffected == null || engine == null || engines == null) return;
            List<Thing> linked = engineAffected.LinkedFacilitiesListForReading;
            if (linked != null && linked.Count > 0)
            {
                List<Thing> stale = new List<Thing>(linked);
                for (int i = 0; i < stale.Count; i++)
                {
                    Thing facility = stale[i];
                    if (facility == null) continue;
                    CompFacility comp = facility.TryGetComp<CompFacility>();
                    if (comp != null && comp.LinkedBuildings != null &&
                        comp.LinkedBuildings.Contains(engine))
                        comp.Notify_LinkRemoved(engine);
                }
                linked.Clear();
            }
            if (engines[0] != engine) return;

            List<Thing> desired = DesiredFacilityThings(engine, engines);
            if (linked == null) return;
            for (int i = 0; i < desired.Count; i++)
            {
                Thing thing = desired[i];
                CompGravshipFacility grav = thing.TryGetComp<CompGravshipFacility>();
                if (grav == null || !grav.CanLink()) continue;
                if (!CanLink(engineAffected, engine, thing, engines)) continue;
                linked.Add(thing);
                if (grav.LinkedBuildings != null && grav.LinkedBuildings.Contains(engine))
                {
                    if (grav.engine == null) grav.engine = engine;
                    continue; // already linked on the facility side
                }
                grav.Notify_NewLink(engine);
            }
        }
    }
}
