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

        private static bool installed;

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
