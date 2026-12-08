using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: world object that owns the map of one drilled cavern tile.
    ///
    /// Created on demand by <see cref="Building_RBUCavernShaft.GetOtherMap"/> via
    /// GetOrGenerateMapUtility, which needs a WorldObjectDef; the map generator
    /// comes from that def's &lt;mapGenerator&gt; field, so this class only has to
    /// block the things a rock cavern should not offer.
    /// </summary>
    public class RBU_CavernMapParent : MapParent
    {
        /// <summary>Nobody settles solid rock; caravans may still visit.</summary>
        public override AcceptanceReport CanBeSettled => false;
    }
}
