using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Soft compatibility guard for Whelingnorther Alliance: its world component
    /// must not run faction maintenance while an RBU cross-planet transition is
    /// in flight (the active planet identity is ambiguous then).
    ///
    /// The lookup is by type name, so RBU still loads without WNA. Installation
    /// is deferred: the RBU Mod constructor runs before other mod assemblies are
    /// loaded, so EnsureInstalled is retried from the anchor's game-start hooks
    /// once WNA's assembly is present.
    /// </summary>
    internal static class WNACompat
    {
        private const string HarmonyId = "hrg164hjo.rimbounduniverse.wnaguard";
        private const string ComponentTypeName = "WNA.WNAWorldComp.WorldComp_WNAGenerate";
        private const string TelepathyComponentTypeName = "WNA.WNAGameComp.GameComp_WNATelepathy";

        private static bool installed;
        private static bool telepathyLookedUp;
        private static Type telepathyComponentType;
        private static PropertyInfo fleetBlindEyeProperty;

        /// <summary>
        /// True when the current save has persuaded this planet's DMS colonial
        /// fleet to turn a blind eye to WNA's sealed technology (the telepathy
        /// option "hand over the sealed technology"). Read by reflection so RBU
        /// still loads without WNA.
        /// </summary>
        internal static bool FleetBlindEyeActive()
        {
            try
            {
                if (!telepathyLookedUp)
                {
                    telepathyLookedUp = true;
                    telepathyComponentType = AccessTools.TypeByName(TelepathyComponentTypeName);
                    if (telepathyComponentType != null)
                    {
                        fleetBlindEyeProperty = telepathyComponentType.GetProperty(
                            "DmsFleetBlindEye",
                            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    }
                }
                if (fleetBlindEyeProperty == null) return false;
                object value = fleetBlindEyeProperty.GetValue(null, null);
                return value is bool active && active;
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not read WNA fleet blind-eye state: " + ex.Message);
                return false;
            }
        }

        internal static void EnsureInstalled()
        {
            if (installed) return;
            try
            {
                Type componentType = AccessTools.TypeByName(ComponentTypeName);
                if (componentType == null) return;

                MethodInfo tick = AccessTools.Method(componentType, "WorldComponentTick");
                if (tick == null)
                {
                    installed = true;
                    RBULog.Warning("Found " + ComponentTypeName +
                                   " but not WorldComponentTick; WNA maintenance guard skipped.");
                    return;
                }

                MethodInfo prefix = AccessTools.Method(typeof(WNACompat), nameof(Prefix));
                if (prefix == null) return;
                Harmony harmony = new Harmony(HarmonyId);
                harmony.Patch(tick, prefix: new HarmonyMethod(prefix));
                installed = true;
                RBULog.Message("WNA compatibility guard installed on " +
                               ComponentTypeName + ".WorldComponentTick.");
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not install WNA compatibility guard: " + ex.Message);
            }
        }

        private static bool Prefix()
        {
            return RBUWorldContext.AllowWnaMaintenance;
        }
    }
}
