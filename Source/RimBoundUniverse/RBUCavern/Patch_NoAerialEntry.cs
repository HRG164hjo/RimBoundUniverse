using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: the underground is drill-only. Two independent locks:
    ///
    /// 1. No LayerConnection on RBU_Caverns AND CanReachLayer == false, which is
    ///    what GravshipUtility needs (PlanetLayer.TryGetPath over connections,
    ///    GravshipUtility.cs:595-640) - gravships have no route at all.
    /// 2. Transport pods do not walk the layer graph: CompLaunchable measures
    ///    range with WorldGrid.TraversalDistanceBetween(..., canTraverseLayers:
    ///    true), which snaps the origin onto the destination layer
    ///    (WorldGrid.cs:616-624), so a pod WOULD be able to land underground
    ///    without this patch.
    ///
    /// CompLaunchable has TWO ChoseWorldTarget overloads (a private 3-arg UI one
    /// and the public static 7-arg validator), so the patch must name the
    /// argument types or Harmony throws AmbiguousMatchException.
    /// </summary>
    internal static class Patch_NoAerialEntry
    {
        [HarmonyPatch(typeof(CompLaunchable), "ChoseWorldTarget", new[]
        {
            typeof(GlobalTargetInfo),
            typeof(PlanetTile),
            typeof(IEnumerable<IThingHolder>),
            typeof(int),
            typeof(Action<PlanetTile, TransportersArrivalAction>),
            typeof(CompLaunchable),
            typeof(float?)
        })]
        internal static class Patch_ChoseWorldTarget
        {
            private static bool Prefix(GlobalTargetInfo target, ref bool __result)
            {
                if (!target.IsValid) return true;
                if (!RBU_CavernUtility.IsDrillOnlyTile(target.Tile)) return true;
                Messages.Message(RBUText.T("Cavern_NoDrop"),
                    MessageTypeDefOf.RejectInput, historical: false);
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(CompLaunchable), "StartChoosingDestination")]
        internal static class Patch_StartChoosingDestination
        {
            private static bool Prefix(CompLaunchable __instance)
            {
                Map map = __instance != null ? __instance.parent?.Map : null;
                if (map == null) return true;
                if (!RBU_CavernUtility.IsDrillOnlyTile(map.Tile)) return true;
                Messages.Message(RBUText.T("Cavern_NoPod"),
                    MessageTypeDefOf.RejectInput, historical: false);
                return false;
            }
        }
    }
}
