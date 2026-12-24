using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Multi-engine view over a single gravship. Vanilla and VGE assume one
    /// Building_GravEngine per ship (Gravship.Engine, GravEngineTracker,
    /// CompGravshipFacility.engine), so RBU keeps the first engine as primary
    /// and treats every other engine as an aggregated extension.
    ///
    /// Engine detection uses thingClass assignability instead of a defName list,
    /// which covers the vanilla GravEngine and VGE's gravjumper/gravhulk without
    /// a compile-time dependency on VGE.
    /// </summary>
    public static class RBUGravEngineSet
    {
        private const string VgePackageId = "vanillaexpanded.gravship";
        private const string Vge2PackageId = "vanillaexpanded.gravship2";
        private static List<ThingDef> cachedEngineDefs;
        private static Map cachedCacheMap;
        private static int cachedCacheTick = -1;
        private static List<Building_GravEngine> cachedEngines;
        private static HashSet<IntVec3> cachedShipCells;

        public static bool VgeActive { get { return ModsConfig.IsActive(VgePackageId); } }
        public static bool Vge2Active { get { return ModsConfig.IsActive(Vge2PackageId); } }

        public static bool AdvancedDone { get { return IsFinished("RBU_AdvancedGravJump"); } }
        public static bool InterstellarDone { get { return IsFinished("RBU_InterstellarGravJump"); } }

        // v7.4: gizmos ask every repaint; keep the def handles instead of
        // hashing def names in DefDatabase each time.
        private static ResearchProjectDef advancedDef;
        private static ResearchProjectDef interstellarDef;
        private static bool researchResolved;

        private static bool IsFinished(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return false;
            if (!researchResolved)
            {
                researchResolved = true;
                advancedDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_AdvancedGravJump");
                interstellarDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_InterstellarGravJump");
            }
            ResearchProjectDef def = string.Equals(defName, "RBU_AdvancedGravJump", StringComparison.Ordinal)
                ? advancedDef
                : string.Equals(defName, "RBU_InterstellarGravJump", StringComparison.Ordinal)
                    ? interstellarDef
                    : DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName);
            // A lookup that happened before DefDatabase was ready must not stick.
            if (def == null) def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName);
            return def != null && def.IsFinished;
        }

        public static bool IsEngineDef(ThingDef def)
        {
            if (def == null || def.thingClass == null) return false;
            return typeof(Building_GravEngine).IsAssignableFrom(def.thingClass);
        }

        public static bool IsEngine(Thing thing)
        {
            if (thing == null) return false;
            Thing inner = thing.GetInnerIfMinified();
            return inner is Building_GravEngine && inner.Spawned;
        }

        /// <summary>
        /// Engine defs are static after database load. Caching them avoids
        /// walking every ThingDef on every gizmo rebuild.
        /// </summary>
        private static List<ThingDef> EngineDefs()
        {
            if (cachedEngineDefs != null) return cachedEngineDefs;
            cachedEngineDefs = new List<ThingDef>();
            List<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
                if (IsEngineDef(all[i])) cachedEngineDefs.Add(all[i]);
            RBULog.Dev("[RBU] Cached " + cachedEngineDefs.Count + " grav engine def(s).");
            return cachedEngineDefs;
        }

        /// <summary>Persisted primary marker. Missing comp means legacy save.</summary>
        public static CompRBUGravEnginePrimary PrimaryComp(Building_GravEngine engine)
        {
            return engine == null ? null : engine.TryGetComp<CompRBUGravEnginePrimary>();
        }

        public static bool IsPrimary(Building_GravEngine engine)
        {
            CompRBUGravEnginePrimary comp = PrimaryComp(engine);
            return comp != null && comp.IsPrimary;
        }

        /// <summary>
        /// Deterministic order: the marked primary first; if zero or several
        /// markers exist, fall back to lowest ThingID and normalize the flags.
        /// This also implements "first built engine is primary" and automatic
        /// succession when the primary is removed, destroyed or uninstalled.
        /// </summary>
        public static List<Building_GravEngine> Collect(Map map)
        {
            List<Building_GravEngine> result = new List<Building_GravEngine>();
            if (map == null) return result;
            // ThingsOfDef is indexed by def; scanning AllThings here made every
            // console gizmo rebuild walk thousands of unrelated map objects.
            List<ThingDef> defs = EngineDefs();
            for (int d = 0; d < defs.Count; d++)
            {
                List<Thing> candidates = map.listerThings.ThingsOfDef(defs[d]);
                for (int i = 0; i < candidates.Count; i++)
                {
                    Thing thing = candidates[i];
                    if (thing == null || thing.Faction != Faction.OfPlayer) continue;
                    Building_GravEngine engine = thing as Building_GravEngine;
                    if (engine == null || !engine.Spawned || engine.Destroyed) continue;
                    result.Add(engine);
                }
            }
            result.Sort(delegate (Building_GravEngine a, Building_GravEngine b)
            {
                return a.thingIDNumber.CompareTo(b.thingIDNumber);
            });

            if (result.Count > 0)
            {
                Building_GravEngine marked = null;
                int markedCount = 0;
                for (int i = 0; i < result.Count; i++)
                {
                    if (!IsPrimary(result[i])) continue;
                    markedCount++;
                    marked = result[i];
                }
                if (markedCount == 1 && marked != null)
                {
                    result.Remove(marked);
                    result.Insert(0, marked);
                }
                else
                {
                    for (int i = 0; i < result.Count; i++)
                    {
                        CompRBUGravEnginePrimary comp = PrimaryComp(result[i]);
                        if (comp != null) comp.IsPrimary = false;
                    }
                    CompRBUGravEnginePrimary first = PrimaryComp(result[0]);
                    if (first != null) first.IsPrimary = true;
                }
            }
            return result;
        }

        public static Building_GravEngine Primary(Map map)
        {
            List<Building_GravEngine> engines = CollectCached(map);
            return engines.Count == 0 ? null : engines[0];
        }

        /// <summary>v7.4: gizmo-friendly alias; reuses this tick's engine scan.</summary>
        public static Building_GravEngine PrimaryCached(Map map)
        {
            List<Building_GravEngine> engines = CollectCached(map);
            return engines == null || engines.Count == 0 ? null : engines[0];
        }

        /// <summary>
        /// Promote one engine to primary and immediately reconcile every
        /// single-engine assumption: facility links, VGE tracker and the
        /// in-flight Gravship.Engine reference.
        /// </summary>
        public static void SetPrimary(Building_GravEngine engine)
        {
            if (engine == null || engine.Map == null) return;
            Map map = engine.Map;
            List<Building_GravEngine> engines = Collect(map);
            if (!engines.Contains(engine)) return;

            for (int i = 0; i < engines.Count; i++)
            {
                CompRBUGravEnginePrimary comp = PrimaryComp(engines[i]);
                if (comp != null) comp.IsPrimary = engines[i] == engine;
            }

            RBUGravshipFacilityLinks.RelinkAll(map, "primary-changed");
            InvalidateCache();
            SyncPrimaryReferences(map);
            Messages.Message(RBUText.T("Primary_SetMessage", engine.LabelCap),
                MessageTypeDefOf.PositiveEvent, false);
        }

        /// <summary>
        /// Keep the single-engine references owned by vanilla/VGE pointed at
        /// the current primary (in-flight Gravship.Engine + VGE tracker).
        /// </summary>
        public static void SyncPrimaryReferences(Map map)
        {
            if (map == null) return;
            List<Building_GravEngine> engines = CollectCached(map);
            if (engines == null || engines.Count == 0) return;
            Building_GravEngine primary = engines[0];
            if (primary == null) return;
            SyncVgeTracker(primary);
            SyncGravship(map, primary);
            VgeCompat.CentralizeEngineState(map);
        }

        /// <summary>Primary of the active player drive array across maps (used by
        /// VGE systems that resolve the engine globally via GravEngineTracker).</summary>
        public static Building_GravEngine PrimaryForCurrentPlayer()
        {
            if (!AdvancedDone) return null;
            Map current = Find.CurrentMap;
            Building_GravEngine primary = PrimaryOnMapIfMultiple(current);
            if (primary != null) return primary;
            Gravship ship = Find.CurrentGravship;
            if (ship != null && ship.Engine != null && ship.Engine.Map != null)
            {
                primary = PrimaryOnMapIfMultiple(ship.Engine.Map);
                if (primary != null) return primary;
            }
            if (Find.Maps != null)
            {
                for (int i = 0; i < Find.Maps.Count; i++)
                {
                    primary = PrimaryOnMapIfMultiple(Find.Maps[i]);
                    if (primary != null) return primary;
                }
            }
            return null;
        }

        private static Building_GravEngine PrimaryOnMapIfMultiple(Map map)
        {
            if (map == null) return null;
            List<Building_GravEngine> engines = Collect(map);
            return engines != null && engines.Count > 1 ? engines[0] : null;
        }

        private static void SyncVgeTracker(Building_GravEngine engine)
        {
            // v7.4: handles are resolved once inside VgeCompat.
            VgeCompat.SyncTracker(engine);
        }

        private static void SyncGravship(Map map, Building_GravEngine engine)
        {
            try
            {
                Gravship ship = Find.CurrentGravship;
                if (ship == null) return;
                Building_GravEngine current = ship.Engine;
                if (current != null && current != engine && current.Map != null && current.Map != map) return;
                FieldInfo field = AccessTools.Field(typeof(Gravship), "engine");
                if (field != null) field.SetValue(ship, engine);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not sync in-flight Gravship engine: " + ex.Message);
            }
        }

        public static float TotalFuel(List<Building_GravEngine> engines)
        {
            float total = 0f;
            if (engines == null) return total;
            for (int i = 0; i < engines.Count; i++) total += engines[i].TotalFuel;
            return total;
        }

        public static float TotalMaxFuel(List<Building_GravEngine> engines)
        {
            float total = 0f;
            if (engines == null) return total;
            for (int i = 0; i < engines.Count; i++) total += engines[i].MaxFuel;
            return total;
        }

        public static bool AllFull(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return false;
            // L1 centralization links all fuel facilities to the primary, so
            // secondary engines legitimately report 0/0. Judge the ship as a
            // whole (also correct for legacy split links because it sums all).
            float maxFuel = TotalMaxFuel(engines);
            if (maxFuel <= 0f) return false;
            return RBUGravshipJumpRules.IsFull(TotalFuel(engines), maxFuel);
        }

        /// <summary>L1: the primary's aggregated substructure is the ship
        /// footprint; secondary engines alias it.</summary>
        public static HashSet<IntVec3> ShipCells(List<Building_GravEngine> engines)
        {
            HashSet<IntVec3> cells = new HashSet<IntVec3>();
            if (engines == null || engines.Count == 0) return cells;
            Building_GravEngine primary = engines[0];
            if (primary == null) return cells;
            HashSet<IntVec3> valid = primary.ValidSubstructure;
            if (valid != null) cells.UnionWith(valid);
            return cells;
        }

        /// <summary>Same as ShipCells without touching section-layer regen.</summary>
        public static HashSet<IntVec3> ShipCellsNoRegen(List<Building_GravEngine> engines)
        {
            HashSet<IntVec3> cells = new HashSet<IntVec3>();
            if (engines == null || engines.Count == 0) return cells;
            Building_GravEngine primary = engines[0];
            if (primary == null) return cells;
            HashSet<IntVec3> valid = primary.ValidSubstructureNoRegen;
            if (valid != null) cells.UnionWith(valid);
            return cells;
        }

        public static int ShipCellCount(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return 0;
            Building_GravEngine first = engines[0];
            if (first == null || first.Map == null) return 0;
            HashSet<IntVec3> cells = ShipCellsCached(first.Map);
            return cells != null ? cells.Count : 0;
        }

        /// <summary>
        /// Per-tick cache for the always-on ValidSubstructure union. Without it,
        /// selecting a pilot console calls the getter hundreds of times per
        /// frame and each call re-collects/sorts engines and rebuilds the union.
        /// </summary>
        public static List<Building_GravEngine> CollectCached(Map map)
        {
            RefreshCache(map);
            return cachedEngines;
        }

        public static HashSet<IntVec3> ShipCellsCached(Map map)
        {
            RefreshCache(map);
            if (cachedShipCells == null)
                cachedShipCells = ShipCellsNoRegen(cachedEngines);
            return cachedShipCells;
        }

        /// <summary>v7.4: drop per-tick/per-map caches when a different game is
        /// loaded, so a stale engine list can never leak across saves.</summary>
        public static void ResetCache()
        {
            InvalidateCache();
            cachedEngineDefs = null;
            researchResolved = false;
            advancedDef = null;
            interstellarDef = null;
        }

        /// <summary>Drop map/tick engine caches without re-resolving defs or
        /// research (used after an engine/facility structure change).</summary>
        public static void InvalidateCache()
        {
            cachedCacheMap = null;
            cachedCacheTick = -1;
            cachedEngines = null;
            cachedShipCells = null;
        }

        private static void RefreshCache(Map map)
        {
            int tick = GenTicks.TicksGame;
            if (cachedCacheMap == map && cachedCacheTick == tick && cachedEngines != null) return;
            cachedCacheMap = map;
            cachedCacheTick = tick;
            cachedEngines = Collect(map);
            cachedShipCells = null;
        }

        public static float TotalRange(List<Building_GravEngine> engines)
        {
            float total = 0f;
            if (engines == null) return total;
            for (int i = 0; i < engines.Count; i++) total += engines[i].MaxLaunchDistance;
            return total;
        }

        public static string FuelFailureReason(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return RBUText.T("Rule_NoEngine");
            if (!AllFull(engines)) return RBUText.T("Rule_AllFull");
            if (!RBUGravshipJumpRules.CanPay(TotalFuel(engines), ShipCellCount(engines)))
                return RBUText.T("Rule_TooMuchShort");
            return null;
        }

        public static bool EnginesReady(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return false;
            int now = GenTicks.TicksGame;
            for (int i = 0; i < engines.Count; i++)
                if (now < engines[i].cooldownCompleteTick) return false;
            return true;
        }

        /// <summary>VGE CH2 can remotely lock the engine; soft reference by type name.</summary>
        public static bool EngineLockedRemotely()
        {
            return VgeCompat.EngineLockedRemotely();
        }

        /// <summary>
        /// Consume every drop of fuel in every engine. VGE's astrofuel provider
        /// helper is used when available so pipe-network tanks are emptied too;
        /// a direct CompRefuelable sweep is the fallback and the final guarantee.
        /// </summary>
        public static void ConsumeAllFuel(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return;
            // v7.4: VGE handles live in VgeCompat and resolve once, not per jump.
            VgeCompat.ReportOnce();

            // L1: all fuel facilities belong to the primary. Notify VGE once on
            // the primary so its provider sweep cannot double-consume, then
            // sweep every engine's linked fuel facilities as a fallback
            // (secondary lists are empty after centralization).
            Building_GravEngine primary = engines[0];
            if (primary != null) VgeCompat.ConsumeFuel(primary);

            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                if (engine == null) continue;
                List<CompGravshipFacility> comps = engine.GravshipComponents;
                if (comps == null) continue;
                for (int j = 0; j < comps.Count; j++)
                {
                    CompGravshipFacility facility = comps[j];
                    if (facility == null || facility.Props == null || !facility.Props.providesFuel) continue;
                    CompRefuelable refuelable = facility.parent.TryGetComp<CompRefuelable>();
                    if (refuelable != null && refuelable.Fuel > 0f) refuelable.ConsumeFuel(refuelable.Fuel);
                }
            }
        }

        /// <summary>
        /// Write the BASE cooldown before VGE's heatsink postfix runs, so the
        /// heatsink discount applies to both successful jumps and charge failures.
        /// </summary>
        public static void SetBaseCooldown(List<Building_GravEngine> engines, int days)
        {
            if (engines == null) return;
            int until = GenTicks.TicksGame + RBUGravshipJumpRules.TicksFromDays(days);
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                engine.cooldownCompleteTick = until;
                ApplyVgeHeatsinkReduction(engine);
            }
        }

        /// <summary>
        /// VGE's ConsumeFuel postfix normally applies heatsink reduction, but
        /// it dereferences launchInfo which RBU's full-fuel prefix never sets.
        /// Apply the same public reduction helper ourselves instead.
        /// </summary>
        private static void ApplyVgeHeatsinkReduction(Building_GravEngine engine)
        {
            if (engine == null) return;
            float reduction;
            if (!VgeCompat.TryCooldownReduction(engine, out reduction) || reduction <= 0f) return;
            int left = Mathf.RoundToInt((engine.cooldownCompleteTick - GenTicks.TicksGame) * (1f - reduction));
            engine.cooldownCompleteTick = GenTicks.TicksGame + left;
        }

        public static void ClearCooldown(List<Building_GravEngine> engines)
        {
            if (engines == null) return;
            for (int i = 0; i < engines.Count; i++) engines[i].cooldownCompleteTick = -1;
        }

        public static string Describe(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return "no engines";
            return engines.Count + " engine(s), fuel " + TotalFuel(engines).ToString("0.#") +
                   "/" + TotalMaxFuel(engines).ToString("0.#") + ", cells " + ShipCellCount(engines);
        }
    }
}
