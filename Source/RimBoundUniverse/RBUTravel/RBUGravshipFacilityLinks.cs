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

        private static Map pendingEngineSyncMap;
        private static string pendingEngineSyncReason;

        /// <summary>
        /// Called when an engine is spawned/removed. Defers to the end of the
        /// current long event (immediate during normal play) so map loading is
        /// never touched mid-init, and coalesces multiple changes into one
        /// relink/sync pass.
        /// </summary>
        internal static void ScheduleEngineSetSync(Map map, string reason)
        {
            if (map == null || map.Disposed) return;
            pendingEngineSyncMap = map;
            pendingEngineSyncReason = reason;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                Map target = pendingEngineSyncMap;
                if (target == null || target.Disposed) return;
                string why = pendingEngineSyncReason;
                pendingEngineSyncMap = null;
                pendingEngineSyncReason = null;
                try
                {
                    RBUGravEngineSet.InvalidateCache();
                    RelinkAll(target, why);
                    RBUGravEngineSet.SyncPrimaryReferences(target);
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not sync grav engine facility structure: " + ex.Message);
                }
            });
        }

        /// <summary>
        /// Re-link every facility and every engine on the map, then invalidate
        /// the engine-side component cache. Returns how many engines had their
        /// link count repaired.
        /// </summary>
        internal static int RelinkAll(Map map, string reason = null)
        {
            if (map == null) return 0;
            RBUGravEngineSet.InvalidateCache();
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
            RBUGravEngineSet.InvalidateCache();
            return repaired;
        }

        /// <summary>
        /// v7.21: force <c>GravshipComponents</c> to re-enumerate on next read.
        /// L1 also forces the aggregated substructure (support stats + engine
        /// array changed) and missing-component caches to refresh.
        /// </summary>
        internal static void InvalidateCache(Building_GravEngine engine)
        {
            if (engine == null) return;
            try
            {
                engine.ForceSubstructureDirty();
            }
            catch (Exception)
            {
                GravshipComponentsDirtyField?.SetValue(engine, true);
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
