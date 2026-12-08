using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.21: rebuild grav-engine &lt;-&gt; facility links on BOTH sides.
    ///
    /// Vanilla keeps the link twice:
    ///   * <c>CompAffectedByFacilities.linkedFacilities</c> (engine side),
    ///   * <c>CompFacility.linkedBuildings</c> (facility side),
    /// and rebuilds each side separately, in PostSpawnSetup / PostMapInit.
    ///
    /// <c>Building_GravEngine.GravshipComponents</c> - which TotalFuel/MaxFuel
    /// and therefore every RBU fuel test read - uses ONLY the engine side, and
    /// caches it behind <c>gravshipComponentsDirty</c>. After an RBU jump the
    /// hull is placed onto a freshly generated map, so the two sides can
    /// disagree: the facility found its engine while the engine never
    /// enumerated its fuel facilities. TotalFuel and MaxFuel then both come out
    /// 0 and "all engines full" fails with "fuel is not full", which is exactly
    /// the reported symptom.
    ///
    /// Relinking is safe and idempotent: Notify_ThingChanged() unlinks and
    /// rescans on the engine side, CompFacility re-links the facility side.
    /// Each engine's cached component list is invalidated so the next read
    /// re-enumerates.
    /// </summary>
    internal static class RBUGravshipFacilityLinks
    {
        private static readonly FieldInfo LinkedFacilitiesField =
            AccessTools.Field(typeof(CompAffectedByFacilities), "linkedFacilities");
        private static readonly FieldInfo GravshipComponentsDirtyField =
            AccessTools.Field(typeof(Building_GravEngine), "gravshipComponentsDirty");
        private static readonly MethodInfo LinkToNearbyBuildings =
            AccessTools.Method(typeof(CompFacility), "LinkToNearbyBuildings");

        /// <summary>
        /// Re-link every facility and every engine on the map, then invalidate
        /// the engine-side component cache. Returns how many engines had their
        /// link count repaired.
        /// </summary>
        internal static int RelinkAll(Map map, string reason = null)
        {
            if (map == null) return 0;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);

            // Facilities first: this is the direction vanilla already has
            // (each facility finds its engine) and it also repopulates the
            // engine side through Notify_NewLink.
            if (LinkToNearbyBuildings != null)
            {
                List<Thing> all = map.listerThings.AllThings;
                for (int i = 0; i < all.Count; i++)
                {
                    Thing thing = all[i];
                    if (thing == null || !thing.Spawned) continue;
                    CompFacility facility = thing.TryGetComp<CompFacility>();
                    if (!(facility is CompGravshipFacility)) continue;
                    try { LinkToNearbyBuildings.Invoke(facility, null); }
                    catch (Exception ex)
                    {
                        RBULog.Warning("[RBU] Could not re-link facility " + thing + ": " + ex.Message);
                    }
                }
            }

            // Then the engine side, which is the one TotalFuel/MaxFuel read.
            int repaired = 0;
            if (engines != null)
            {
                for (int i = 0; i < engines.Count; i++)
                {
                    Building_GravEngine engine = engines[i];
                    if (engine == null || !engine.Spawned || engine.Map != map) continue;
                    CompAffectedByFacilities comp = engine.TryGetComp<CompAffectedByFacilities>();
                    if (comp == null) continue;
                    int before = LinkCount(comp);
                    try { comp.Notify_ThingChanged(); }
                    catch (Exception ex)
                    {
                        RBULog.Warning("[RBU] Could not re-link engine " + engine + ": " + ex.Message);
                        continue;
                    }
                    InvalidateCache(engine);
                    int after = LinkCount(comp);
                    if (after != before)
                    {
                        repaired++;
                        RBULog.Message("[RBU] Re-linked " + before + " -> " + after +
                                       " facility(s) on " + engine.LabelCap +
                                       (string.IsNullOrEmpty(reason) ? "." : " (" + reason + ")."));
                    }
                }
            }
            return repaired;
        }

        /// <summary>
        /// v7.21: force <c>GravshipComponents</c> to re-enumerate on next read.
        /// A stale list alone is enough to report 0 fuel on a full ship.
        /// </summary>
        internal static void InvalidateCache(Building_GravEngine engine)
        {
            if (engine == null) return;
            try
            {
                GravshipComponentsDirtyField?.SetValue(engine, true);
            }
            catch (Exception)
            {
                // Purely a cache: failing to reset it only costs a rescan.
            }
        }

        internal static void InvalidateAllCaches(Map map)
        {
            if (map == null) return;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
            if (engines == null) return;
            for (int i = 0; i < engines.Count; i++) InvalidateCache(engines[i]);
        }

        /// <summary>How many facilities an engine currently has linked.</summary>
        internal static int LinkCount(CompAffectedByFacilities comp)
        {
            if (comp == null || LinkedFacilitiesField == null) return -1;
            try
            {
                object value = LinkedFacilitiesField.GetValue(comp);
                return value is List<Thing> list ? list.Count : -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        /// <summary>Diagnostic: per-engine linked facility count.</summary>
        internal static string Describe(Map map)
        {
            if (map == null) return "no map";
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
            if (engines == null || engines.Count == 0) return "no engines";
            List<string> parts = new List<string>();
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                CompAffectedByFacilities comp = engine == null ? null : engine.TryGetComp<CompAffectedByFacilities>();
                parts.Add((engine == null ? "null" : engine.LabelCap.ToString()) + "=" + LinkCount(comp));
            }
            return string.Join(", ", parts);
        }
    }
}
