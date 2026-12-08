using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.7: the three vanilla ending quest lines must never start in an RBU
    /// universe. Patching the incident worker covers every storyteller comp
    /// that hands them out (they all go through IncidentWorker_GiveQuest),
    /// while leaving unrelated quests untouched.
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker_GiveQuest), "CanFireNowSub")]
    internal static class Patch_EndGameQuests_CanFire
    {
        private static bool Prefix(IncidentWorker_GiveQuest __instance, ref bool __result)
        {
            if (!RBUWorldLocks.BlocksIncident(__instance != null ? __instance.def : null)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_GiveQuest), "TryExecuteWorker")]
    internal static class Patch_EndGameQuests_TryExecute
    {
        private static bool Prefix(IncidentWorker_GiveQuest __instance)
        {
            if (!RBUWorldLocks.BlocksIncident(__instance != null ? __instance.def : null)) return true;
            RBULog.Dev("[RBU] Blocked vanilla ending quest incident " +
                       (__instance.def != null ? __instance.def.defName : "?"));
            return false;
        }
    }
}
