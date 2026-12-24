using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RBU.LAOCompat
{
    /// <summary>
    /// Standalone compatibility assembly for RimBound Universe + Layered Atmosphere
    /// and Orbit. It is loaded only through the conditional load folder in the RBU
    /// mod, so neither core assembly gains a dependency on the other.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class RBU_LAO_CompatStartup
    {
        private const string HarmonyId = "hrg164hjo.rimbounduniverse.lao.compat";
        private static bool applied;

        static RBU_LAO_CompatStartup()
        {
            try
            {
                Apply();
            }
            catch (Exception ex)
            {
                Log.Warning("[RBU][LAO-Compat] Compatibility patch installation failed: " + ex);
            }
        }

        private static void Apply()
        {
            if (applied) return;
            applied = true;
            RbuLaoBridge.Resolve();
            if (!RbuLaoBridge.RbuPresent)
            {
                Log.Warning("[RBU][LAO-Compat] RBU types not found; compatibility patches skipped.");
                return;
            }

            Harmony harmony = new Harmony(HarmonyId);
            int appliedCount = 0;
            int failedCount = 0;
            RbuLaoBridge.EnsureLayerWorldObjectDefaults();

            // Vanilla hooks: keep LAO PlanetLayerDefs out of RBU worlds.
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(Scenario), "get_AllParts"),
                ref failedCount,
                postfix: nameof(RbuLaoPatches.ScenarioAllPartsPostfix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(WorldGrid), "CreateRequiredLayers"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.PrepareWorldGridPrefix),
                postfix: nameof(RbuLaoPatches.PrepareWorldGridPostfix),
                finalizer: nameof(RbuLaoPatches.PrepareWorldGridFinalizer));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(WorldGrid), "CreateRequiredLayers"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.CleanLaoPlanetLayersPrefix));
            // Worlds without RBU's own layer chain keep LAO layers: add them
            // before CreateRequiredLayers enumerates the scenario parts, and
            // scale LAO layers to the RBU planet radius before their geometry
            // is generated. Worlds using RBU's layer chain still strip them.
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(WorldGrid), "CreateRequiredLayers"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.InjectLaoPlanetLayersPrefix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(PlanetLayer), "InitializeLayer"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.ScaleLaoLayerPrefix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(Game), "InitNewGame"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.CleanLaoPlanetLayersPrefix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(Scenario), "PreMapGenerate"),
                ref failedCount,
                prefix: nameof(RbuLaoPatches.CleanLaoPlanetLayersInstancePrefix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(typeof(Game), "FinalizeInit"),
                ref failedCount,
                postfix: nameof(RbuLaoPatches.FinalizeLaoPlanetInitPostfix));

            // RBU layer gizmo: let LAO's layer selection gizmo be the only one.
            Type rbuGizmoPatchType = AccessTools.TypeByName("RimBoundUniverse.RBUHarmony.Patch_LayerGizmoNormalization");
            MethodInfo rbuGizmoPostfix = rbuGizmoPatchType == null ? null : AccessTools.Method(rbuGizmoPatchType, "Postfix");
            appliedCount += TryPatch(harmony, rbuGizmoPostfix,
                ref failedCount,
                prefix: nameof(RbuLaoPatches.SkipRbuLayerGizmoPostfixPrefix));

            // LAO hooks: keep RBU layer selection / travel / quest sites compatible.
            Type laoHarmony = AccessTools.TypeByName("LayeredAtmosphereOrbit.HarmonyPatches");
            if (laoHarmony != null)
            {
                appliedCount += TryPatch(harmony,
                    AccessTools.Method(laoHarmony, "G_InitNewGame_Prefix"),
                    ref failedCount,
                    prefix: nameof(RbuLaoPatches.SkipLaoInitNewGamePrefix));

                appliedCount += TryPatch(harmony,
                    AccessTools.Method(laoHarmony, "GU_TravelTo_Prefix"),
                    ref failedCount,
                    prefix: nameof(RbuLaoPatches.SkipLaoTravelToWhenRbuJumpPrefix));

                MethodInfo laoSitePrefix = AccessTools.Method(laoHarmony, "TF_TryFindNewSiteTile_Prefix");
                if (laoSitePrefix != null)
                {
                    appliedCount += TryPatch(harmony, laoSitePrefix,
                        ref failedCount,
                        prefix: nameof(RbuLaoPatches.BeforeLaoFindNewSiteTilePrefix),
                        finalizer: nameof(RbuLaoPatches.FinalizeLaoFindNewSiteTilePrefix));
                }
            }

            Type laoUtility = AccessTools.TypeByName("LayeredAtmosphereOrbit.LayeredAtmosphereOrbitUtility");
            if (laoUtility != null)
            {
                appliedCount += TryPatch(harmony,
                    AccessTools.Method(laoUtility, "TryAddPlanetLayerts"),
                    ref failedCount,
                    prefix: nameof(RbuLaoPatches.SkipLaoTryAddPlanetLayertsPrefix));
            }

            // Do not scrub LAO's scenario parts at startup: they are the vanilla
            // baseline for non-RBU / vanilla-generation worlds. Worlds using
            // RBU's own layer chain clean/filter them per world in
            // CreateRequiredLayers / InitNewGame / PreMapGenerate.
            Log.Message("[RBU][LAO-Compat] Applied " + appliedCount + " compatibility patch(es), failed=" +
                        failedCount + ".");
        }

        private static int TryPatch(Harmony harmony, MethodInfo target, ref int failed,
            string prefix = null, string postfix = null, string finalizer = null)
        {
            if (target == null)
            {
                failed++;
                Log.Warning("[RBU][LAO-Compat] Patch target not found (" +
                            (prefix ?? postfix ?? finalizer) + ").");
                return 0;
            }
            try
            {
                HarmonyMethod prefixMethod = prefix == null ? null :
                    new HarmonyMethod(typeof(RbuLaoPatches), prefix);
                HarmonyMethod postfixMethod = postfix == null ? null :
                    new HarmonyMethod(typeof(RbuLaoPatches), postfix);
                HarmonyMethod finalizerMethod = finalizer == null ? null :
                    new HarmonyMethod(typeof(RbuLaoPatches), finalizer);
                harmony.Patch(target, prefix: prefixMethod, postfix: postfixMethod,
                    finalizer: finalizerMethod);
                return 1;
            }
            catch (Exception ex)
            {
                failed++;
                Log.Warning("[RBU][LAO-Compat] Failed to patch " + target.DeclaringType + "." +
                            target.Name + ": " + ex);
                return 0;
            }
        }
    }
}
