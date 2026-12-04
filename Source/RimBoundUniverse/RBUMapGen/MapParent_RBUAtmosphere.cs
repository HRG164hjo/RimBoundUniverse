using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// MapParent for an RBU atmosphere-layer tile. Deriving from MapParent (rather
    /// than LAO's custom class) keeps it compatible with 1.7's WorldObject system.
    /// The atmosphere layers declare this as their defaultMapWorldObject, so
    /// selecting an atmosphere tile generates a map with RBU's MapGeneratorDef.
    /// </summary>
    public sealed class MapParent_RBUAtmosphere : MapParent
    {
    }
}
