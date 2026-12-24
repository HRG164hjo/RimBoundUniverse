using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public class RBU_CelestialObjectSizeDef : Def
    {
        public RBUWorldKind appliesTo = RBUWorldKind.Any;
        public float radius = 100f;
        public int subdivisions = 10;
        public float selectionWeight = 1f;
        public int displayOrder;
        public IntVec2 mapSize = IntVec2.Zero;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
                yield return error;

            if (radius < 10f)
                yield return defName + ": radius " + radius + " is below 10; the world sphere would be degenerate.";
            if (radius < 30f)
                yield return defName + ": radius " + radius +
                    " is below 30; the cavern shell (radius + 30) may not fit.";
            if (subdivisions < 1 || subdivisions > 11)
                yield return defName + ": subdivisions " + subdivisions +
                    " is outside 1..11; tile counts explode fast above 11.";
            if (selectionWeight < 0f)
                yield return defName + ": selectionWeight " + selectionWeight +
                    " is negative; use 0 to disable instead.";
            if (mapSize.x != mapSize.z)
                yield return defName + ": mapSize " + mapSize + " must be square (x == z).";
            if (mapSize != IntVec2.Zero && (mapSize.x < 50 || mapSize.x > 500))
                yield return defName + ": mapSize " + mapSize + " is outside 50..500.";
        }
        public bool AppliesTo(RBUWorldKind kind)
        {
            return appliesTo == RBUWorldKind.Any || appliesTo == kind;
        }
        public int ApproxTiles
        {
            get
            {
                int tiles = 10;
                for (int i = 0; i < subdivisions; i++) tiles *= 3;
                return tiles;
            }
        }
    }
}
