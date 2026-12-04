using HarmonyLib;
using RimBoundUniverse.RBUCore;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Write external files before the native save. The .rws is the final
    /// transaction point; if it fails, the external side simply has one extra
    /// revision that the next load will detect and report.
    /// </summary>
    [HarmonyPatch(typeof(GameDataSaveLoader), "SaveGame")]
    internal static class Patch_SaveGame
    {
        private static void Prefix(string fileName)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                RBULog.Warning("Save occurred without an RBU anchor; external files were not updated.");
                return;
            }
            try
            {
                anchor.BeforeSave();
            }
            catch (System.Exception ex)
            {
                RBULog.Error("External sync failed during save: " + ex.Message);
            }
        }
    }
}
