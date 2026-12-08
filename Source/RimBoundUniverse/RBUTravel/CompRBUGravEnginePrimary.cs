using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Persisted primary-engine marker. Exactly one spawned engine per map
    /// carries IsPrimary = true; the first built engine is the default, and
    /// the lowest ThingID rule takes over if it is removed or destroyed.
    /// </summary>
    public sealed class CompProperties_RBUGravEnginePrimary : CompProperties
    {
        public CompProperties_RBUGravEnginePrimary()
        {
            compClass = typeof(CompRBUGravEnginePrimary);
        }
    }

    public sealed class CompRBUGravEnginePrimary : ThingComp
    {
        public bool IsPrimary;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref IsPrimary, "RBU_IsPrimary", false);
        }
    }
}
