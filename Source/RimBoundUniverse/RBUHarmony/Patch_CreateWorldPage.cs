using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUUI;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Replaces the vanilla world parameter page with the RBU summary-only
    /// planet picker while preserving the scenario's page chain exactly.
    /// </summary>
    [HarmonyPatch(typeof(Scenario), "GetFirstConfigPage")]
    internal static class Patch_ScenarioConfigPages
    {
        private static void Postfix(ref Page __result)
        {
            if (__result == null) return;
            int replaced = 0;
            Page current = __result;
            while (current != null)
            {
                // Match the exact vanilla type only: a subclass from another mod
                // customising world creation keeps its own page.
                if (current.GetType() == typeof(Page_CreateWorldParams))
                {
                    Page_RBUCreateWorld replacement = new Page_RBUCreateWorld
                    {
                        prev = current.prev,
                        next = current.next,
                        nextAct = current.nextAct
                    };
                    if (replacement.prev != null) replacement.prev.next = replacement;
                    if (replacement.next != null) replacement.next.prev = replacement;
                    if (current == __result) __result = replacement;
                    replaced++;
                }
                current = current.next;
            }
            if (replaced > 0)
            {
                RBULog.Message("RBU replaced " + replaced + " vanilla world-creation page(s).");
            }
        }
    }
}
