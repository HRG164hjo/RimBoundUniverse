using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.5: world object for an RBU gravship landing site.
    ///
    /// Vanilla <c>MapGenerator.GenerateMap</c> ends with
    /// <code>if (gravship != null &amp;&amp; map.Parent.CanBeSettled) GravshipUtility.SettleTile(map);</code>
    /// and <c>SettleTile</c> creates a brand-new Settlement, rewrites
    /// <c>map.info.parent</c> to it and destroys the previous MapParent. That is
    /// why a landed RBU ship used to lose its landing site: the following
    /// <c>site.Map</c> lookup returned null, the landing was reported as failed
    /// and the camera stayed on the old map (black screen).
    ///
    /// This type is only a marker: <see cref="RimBoundUniverse.RBUHarmony.Patch_GravshipSettleTile"/>
    /// skips SettleTile for it, so the map keeps this parent. Manual settling by
    /// the player still works, because that path does not go through SettleTile.
    /// <c>Map.IsPlayerHome</c> stays true because the landing map is generated
    /// with ReserveGravshipArea (<c>wasSpawnedViaGravShipLanding</c>).
    /// </summary>
    public sealed class RBU_LandingSiteMapParent : MapParent
    {
    }
}
