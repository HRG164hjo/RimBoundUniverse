using RimWorld.Planet;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v6.11: the world object that owns BOTH ends of a drilled shaft.
    ///
    /// It is a vanilla Camp, so caravan/form/abandon UI and the Camp icon keep
    /// working, but unlike vanilla Camp it never self-removes when the last
    /// pawn leaves. Drill shafts are permanent infrastructure: losing the map
    /// would also lose the counterpart shaft and strand the player.
    /// </summary>
    public class RBU_CavernCamp : Camp
    {
        public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
        {
            alsoRemoveWorldObject = false;
            return false;
        }
    }
}
