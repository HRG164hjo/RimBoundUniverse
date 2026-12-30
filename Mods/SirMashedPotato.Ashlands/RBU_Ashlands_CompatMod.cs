using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace RBU.AshlandsCompat
{
    [StaticConstructorOnStartup]
    internal static class RbuAshlandsCompatStartup
    {
        private const string HarmonyId = "hrg164hjo.rimbounduniverse.ashlands.compat";

        static RbuAshlandsCompatStartup()
        {
            try
            {
                Apply();
            }
            catch (Exception ex)
            {
                Log.Warning("[RBU][Ashlands-Compat] Compatibility patch installation failed: " + ex);
            }
        }

        private static void Apply()
        {
            if (!RbuAshlandsBridge.RbuPresent)
            {
                Log.Warning("[RBU][Ashlands-Compat] RBUWorldGenContext or RBU_WorldTypeDef not found; skipped.");
                return;
            }

            Type volcanoStep = AccessTools.TypeByName("Mashed_Ashlands.WorldGenStep_Volcano");
            Type ashlandWorker = AccessTools.TypeByName("Mashed_Ashlands.AshlandBiomeWorker");
            if (volcanoStep == null || ashlandWorker == null)
            {
                Log.Warning("[RBU][Ashlands-Compat] Mashed's Ashlands types not found; skipped.");
                return;
            }

            MethodInfo generateVolcanos = AccessTools.Method(volcanoStep, "GenerateVolcanos");
            MethodInfo getScore = AccessTools.Method(ashlandWorker, "GetScore");
            Harmony harmony = new Harmony(HarmonyId);
            int applied = 0;
            int failed = 0;

            if (generateVolcanos != null)
            {
                applied += TryPatch(harmony, generateVolcanos,
                    nameof(RbuAshlandsPatches.GenerateVolcanosPrefix), ref failed);
            }
            else
            {
                failed++;
                Log.Warning("[RBU][Ashlands-Compat] WorldGenStep_Volcano.GenerateVolcanos not found.");
            }

            if (getScore != null)
            {
                applied += TryPatch(harmony, getScore,
                    nameof(RbuAshlandsPatches.AshlandGetScorePrefix), ref failed);
            }
            else
            {
                failed++;
                Log.Warning("[RBU][Ashlands-Compat] AshlandBiomeWorker.GetScore not found.");
            }

            Log.Message("[RBU][Ashlands-Compat] Applied " + applied +
                        " compatibility patch(es), failed=" + failed + ".");
        }

        private static int TryPatch(Harmony harmony, MethodInfo target, string prefix, ref int failed)
        {
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(RbuAshlandsPatches), prefix));
                return 1;
            }
            catch (Exception ex)
            {
                failed++;
                Log.Warning("[RBU][Ashlands-Compat] Failed to patch " + target.DeclaringType + "." +
                            target.Name + ": " + ex);
                return 0;
            }
        }
    }
}
