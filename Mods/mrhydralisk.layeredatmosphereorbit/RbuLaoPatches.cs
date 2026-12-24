using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RBU.LAOCompat
{
    internal static class RbuLaoPatches
    {
        internal static void FinalizeLaoPlanetInitPostfix()
        {
            RbuLaoBridge.EnsureLaoCurrentPlanetForWorld();
        }

        // ---- LAO layer lifecycle / RBU world type ----

        internal static void ScenarioAllPartsPostfix(ref IEnumerable<ScenPart> __result)
        {
            if (__result == null || !RbuLaoBridge.RbuPresent) return;
            // Only worlds using RBU's own layer chain suppress LAO layers.
            if (RbuLaoBridge.ShouldAllowLaoLayers) return;
            List<ScenPart> source = new List<ScenPart>(__result);
            bool found = false;
            for (int i = 0; i < source.Count; i++)
            {
                if (RbuLaoBridge.IsLaoPlanetLayerPart(source[i]))
                {
                    found = true;
                    break;
                }
            }
            if (!found) return;

            List<ScenPart> filtered = new List<ScenPart>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                if (!RbuLaoBridge.IsLaoPlanetLayerPart(source[i]))
                    filtered.Add(source[i]);
            }
            __result = filtered;
        }

        [HarmonyPriority(Priority.First)]
        internal static void PrepareWorldGridPrefix(WorldGrid __instance)
        {
            RbuLaoBridge.BeginWorldGridPreparing(__instance);
        }

        internal static void PrepareWorldGridPostfix()
        {
            RbuLaoBridge.EndWorldGridPreparing();
        }

        internal static Exception PrepareWorldGridFinalizer(Exception __exception)
        {
            RbuLaoBridge.EndWorldGridPreparing();
            return __exception;
        }

        [HarmonyPriority(Priority.Last)]
        internal static void CleanLaoPlanetLayersPrefix()
        {
            if (RbuLaoBridge.ShouldAllowLaoLayers) return;
            RbuLaoBridge.RemoveLaoPlanetLayerParts(Find.Scenario);
        }

        [HarmonyPriority(Priority.Last)]
        internal static void CleanLaoPlanetLayersInstancePrefix(Scenario __instance)
        {
            if (RbuLaoBridge.ShouldAllowLaoLayers) return;
            RbuLaoBridge.RemoveLaoPlanetLayerParts(__instance ?? Find.Scenario);
        }

        [HarmonyPriority(Priority.Last)]
        internal static void InjectLaoPlanetLayersPrefix()
        {
            if (!RbuLaoBridge.RbuPresent) return;
            RbuLaoBridge.TryAddLaoPlanetLayers();
        }

        internal static void ScaleLaoLayerPrefix(PlanetLayer __instance)
        {
            RbuLaoBridge.ScaleLaoLayerForRbu(__instance);
        }

        internal static bool SkipLaoTryAddPlanetLayertsPrefix()
        {
            // Worlds using RBU's own layer chain keep only RBU's layers; worlds
            // with the vanilla layer chain (undefined/AWF/vanilla worlds) let
            // LAO add its configured PlanetLayers.
            if (!RbuLaoBridge.RbuPresent) return true;
            return RbuLaoBridge.ShouldAllowLaoLayers;
        }

        // ---- RBU layer gizmo vs LAO layer gizmo ----

        internal static bool SkipRbuLayerGizmoPostfixPrefix()
        {
            // LAO owns the world-view layer selection gizmo when both mods are active.
            return false;
        }

        // ---- LAO new game flow ----

        internal static bool SkipLaoInitNewGamePrefix(ref bool __result)
        {
            if (!RbuLaoBridge.RbuPresent) return true;
            // RBU has its own Game.InitNewGame / universe setup flow. Returning true
            // from LAO's prefix would let the vanilla/RBU InitNewGame path continue.
            __result = true;
            return false;
        }

        // ---- LAO TravelTo vs RBU interplanetary/interstellar jump ----

        internal static bool SkipLaoTravelToWhenRbuJumpPrefix(ref bool __result)
        {
            if (!RbuLaoBridge.RbuJumpPending) return true;
            // RBU jump owns its own scene reload/travel pipeline. Make LAO's prefix
            // behave like "skip vanilla TravelTo" without creating an LAO route.
            __result = false;
            return false;
        }

        // ---- RBU quest-site water guard around LAO's TryFindNewSiteTile prefix ----

        internal static void BeforeLaoFindNewSiteTilePrefix(out bool __state)
        {
            __state = false;
            if (!RbuLaoBridge.RbuPresent || RbuLaoBridge.RbuStrictActive) return;
            __state = RbuLaoBridge.EnterRbuWaterGuard();
        }

        internal static Exception FinalizeLaoFindNewSiteTilePrefix(Exception __exception, bool __state)
        {
            if (__state) RbuLaoBridge.ExitRbuWaterGuard();
            return __exception;
        }
    }
}
