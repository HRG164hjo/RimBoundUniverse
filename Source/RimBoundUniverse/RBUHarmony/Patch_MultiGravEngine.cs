using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// VGE CH1 adds PlaceWorker_OnlySingleGravEngine and a red "engine disabled"
    /// inspect string when more than one engine exists. Neither actually blocks
    /// launching in code; both are presentation/build restrictions, so a single
    /// postfix each is enough once RBU_AdvancedGravJump is researched.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.PlaceWorker_OnlySingleGravEngine", "AllowsPlacing")]
    internal static class Patch_VgeSingleEnginePlaceWorker
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static void Postfix(ref AcceptanceReport __result)
        {
            if (RBUGravEngineSet.AdvancedDone) __result = AcceptanceReport.WasAccepted;
        }
    }

    [HarmonyPatch("VanillaGravshipExpanded.CompMultipleGravEnginesHandler", "CompInspectStringExtra")]
    internal static class Patch_VgeMultipleEnginesWarning
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static void Postfix(ref string __result)
        {
            if (RBUGravEngineSet.AdvancedDone) __result = null;
        }
    }

    /// <summary>
    /// Gravship facilities link to every engine within range in def order.
    /// When several engines share a hull, prefer the primary (lowest loadID):
    /// reject a secondary candidate if the primary could link to this facility.
    /// Falls back to the secondary when the primary is unavailable/out of range.
    /// </summary>
    [HarmonyPatch(typeof(CompAffectedByFacilities), "CanLinkTo")]
    internal static class Patch_GravFacilityPrimaryLink
    {
        private static bool Prefix(CompAffectedByFacilities __instance, Thing facility, ref bool __result)
        {
            Thing parent = __instance.parent;
            Building_GravEngine candidate = parent as Building_GravEngine;
            if (candidate == null || facility == null || facility.TryGetComp<CompGravshipFacility>() == null) return true;
            if (!RBUGravEngineSet.AdvancedDone || parent.Map == null) return true;

            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(parent.Map);
            if (engines.Count <= 1) return true;
            Building_GravEngine primary = engines[0];
            if (candidate == primary) return true;

            CompAffectedByFacilities primaryComp = primary.TryGetComp<CompAffectedByFacilities>();
            if (primaryComp != null && primaryComp.CanLinkTo(facility))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// During an RBU jump, replace the vanilla "at least 10 fuel" test with the
    /// RBU contract (all engines full, total fuel strictly greater than hull
    /// cells). Keeps every other vanilla/VGE/CH2 rejection intact.
    /// </summary>
    [HarmonyPatch(typeof(Building_GravEngine), "CanLaunch")]
    internal static class Patch_GravEngineAggregateLaunch
    {
        private static void Postfix(Building_GravEngine __instance, ref AcceptanceReport __result)
        {
            RBUGravshipLaunchState state = RBUGravshipLaunchState.Active;
            if (state == null || !__result.Accepted || __instance.Map == null) return;

            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(__instance.Map);
            if (engines.Count < 2 || engines[0] != __instance) return;
            string reason = RBUGravEngineSet.FuelFailureReason(engines);
            if (reason != null) __result = new AcceptanceReport(reason);
        }
    }

    /// <summary>
    /// A successful RBU jump consumes ALL fuel from every engine and writes the
    /// BASE cooldown. Priority.Low makes this prefix run after VGE's own prefix,
    /// so VGE's postfix can still apply its heatsink cooldown reduction.
    /// </summary>
    [HarmonyPatch(typeof(Building_GravEngine), "ConsumeFuel")]
    internal static class Patch_GravEngineConsumeAllFuel
    {
        [HarmonyPriority(Priority.Low)]
        private static bool Prefix(Building_GravEngine __instance, PlanetTile tile)
        {
            RBUGravshipLaunchState state = RBUGravshipLaunchState.Active;
            if (state == null || __instance.Map == null) return true;

            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(__instance.Map);
            RBUGravEngineSet.ConsumeAllFuel(engines);
            int days = state.Mode == RBUJumpMode.Interstellar
                ? RBUGravshipJumpRules.InterstellarCooldownDays
                : RBUGravshipJumpRules.InterplanetaryCooldownDays;
            RBUGravEngineSet.SetBaseCooldown(engines, days);
            RBULog.Message("[RBU] RBU jump consumed all fuel from " +
                           RBUGravEngineSet.Describe(engines) + "; base cooldown " + days + " day(s).");
            return false;
        }
    }

    /// <summary>
    /// VGE's prefix pins GetPlayerGravEngine_NewTemp to its single cached
    /// engine. Once RBU multi-engine is active, report the player-selected
    /// primary instead so VGE UI/consoles agree with the jump executor.
    /// </summary>
    [HarmonyPatch(typeof(GravshipUtility), "GetPlayerGravEngine_NewTemp")]
    internal static class Patch_VgeTrackerPrimaryOverride
    {
        private static void Postfix(Map map, ref Building_GravEngine __result)
        {
            if (!RBUGravEngineSet.AdvancedDone || map == null) return;
            Building_GravEngine primary = RBUGravEngineSet.Primary(map);
            if (primary != null) __result = primary;
        }
    }

    /// <summary>
    /// Vanilla shows Dialog_NamePlayerGravship once per engine instance from
    /// Building_GravEngine.UpdateSubstructureIfNeeded, gated only by that
    /// instance's haveShownNameDialog flag. Every newly built engine therefore
    /// pops its own naming dialog. With RBU multi-engine unlocked, suppress it
    /// for every engine except the primary; the primary keeps the vanilla flow.
    /// </summary>
    [HarmonyPatch(typeof(Building_GravEngine), "UpdateSubstructureIfNeeded")]
    internal static class Patch_GravEngineRenameDialogMultiEngine
    {
        private static void Prefix(Building_GravEngine __instance, bool regenerateSectionLayers)
        {
            if (!RBUGravEngineSet.AdvancedDone || __instance.Map == null) return;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(__instance.Map);
            if (engines.Count < 2 || engines[0] == __instance) return;
            FieldInfo flag = AccessTools.Field(typeof(Building_GravEngine), "haveShownNameDialog");
            if (flag != null) flag.SetValue(__instance, true);
        }
    }

    /// <summary>
    /// VGE's CompMultipleGravEnginesHandler enables a red warning overlay on
    /// every engine while two or more exist. The red inspect string was already
    /// suppressed; this clears the matching overlay once the research is done.
    /// All reflection is optional and guarded - it simply does nothing if VGE
    /// changes its internal field names.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.CompMultipleGravEnginesHandler", "Notify_GravEngineCountChanged")]
    internal static class Patch_VgeMultipleEngineOverlay
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static void Postfix()
        {
            if (!RBUGravEngineSet.AdvancedDone) return;
            try
            {
                Type handlerType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.CompMultipleGravEnginesHandler");
                Type defType = AccessTools.TypeByName("VanillaGravshipExpanded.VGEDefOf");
                if (handlerType == null || defType == null) return;

                FieldInfo overlayField = defType.GetField("VGE_MultipleGravEnginesOverlay",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                FieldInfo activeField = handlerType.GetField("ActiveGravEngines",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                FieldInfo drawerField = handlerType.GetField("overlayDrawer",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                object overlay = overlayField == null ? null : overlayField.GetValue(null);
                object activeValue = activeField == null ? null : activeField.GetValue(null);
                if (overlay == null || drawerField == null || !(activeValue is IEnumerable handlers)) return;

                foreach (object handler in handlers)
                {
                    if (handler == null) continue;
                    object drawer = drawerField.GetValue(handler);
                    if (drawer == null) continue;
                    object parent = GetField(handler, "parent");
                    if (parent == null) continue;
                    MethodInfo disable = drawer.GetType().GetMethod("Disable",
                        BindingFlags.Public | BindingFlags.Instance);
                    if (disable == null) continue;
                    disable.Invoke(drawer, new[] { parent, overlay });
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not clear VGE multi-engine overlay: " + ex.Message);
            }
        }

        private static object GetField(object instance, string name)
        {
            if (instance == null) return null;
            Type type = instance.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(instance);
                type = type.BaseType;
            }
            return null;
        }
    }
}
