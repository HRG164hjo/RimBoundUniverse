using HarmonyLib;
using RimBoundUniverse.RBUFaction;
using RimWorld;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Mark relations dirty whenever a native write API runs. The actual mirror
    /// is captured in the SaveGame prefix, so no partial external state is written
    /// mid-event.
    /// </summary>
    [HarmonyPatch(typeof(Faction), "TryAffectGoodwillWith")]
    internal static class Patch_TryAffectGoodwillWith
    {
        private static void Postfix()
        {
            RelationSynchronizer.MarkDirty();
        }
    }

    [HarmonyPatch(typeof(Faction), "ChangeGoodwill_Debug")]
    internal static class Patch_ChangeGoodwillDebug
    {
        private static void Postfix()
        {
            RelationSynchronizer.MarkDirty();
        }
    }
}
