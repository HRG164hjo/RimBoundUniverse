using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.5: keep the RBU landing site as the map parent.
    ///
    /// Vanilla calls <c>GravshipUtility.SettleTile</c> at the end of every
    /// gravship landing map generation. It builds a Settlement, points
    /// <c>map.info.parent</c> at it and destroys the previous MapParent, so the
    /// landing-site object RBU created no longer owns the map. RBU's arrival
    /// code then found no map, reported "landing failed", never switched
    /// <c>Current.Game.CurrentMap</c> (black screen) and never restored the
    /// crew (empty ship). Skipping that conversion for our own world object
    /// keeps the map attached to the landing site.
    /// </summary>
    [HarmonyPatch(typeof(GravshipUtility), "SettleTile")]
    internal static class Patch_GravshipSettleTile
    {
        private static bool Prefix(Map map)
        {
            MapParent parent = map != null ? map.Parent : null;
            return !(parent is RBU_LandingSiteMapParent);
        }
    }
}
