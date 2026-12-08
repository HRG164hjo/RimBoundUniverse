using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v6.10: Odyssey ships two mutators (CaveLakes priority 2 and Pond
    /// priority 0) in the same "Groundwater" category. When the weaker one is
    /// added second, vanilla Tile.AddMutator logs an error but still adds it,
    /// leaving both in the list. Keep the stated priority rule instead: a
    /// lower-priority arrival loses silently, so world generation is clean.
    /// Higher-priority arrivals are untouched (vanilla already replaces the
    /// older mutator without logging).
    /// </summary>
    [HarmonyPatch(typeof(Tile), "AddMutator")]
    internal static class Patch_MutatorConflictPriority
    {
        private static bool Prefix(Tile __instance, TileMutatorDef mutator)
        {
            if (mutator == null || mutator.categories == null || mutator.categories.Count == 0) return true;
            IList<TileMutatorDef> existing = __instance.Mutators;
            if (existing.Count == 0) return true;

            for (int i = existing.Count - 1; i >= 0; i--)
            {
                TileMutatorDef other = existing[i];
                if (other == null || other == mutator || other.categories == null) continue;
                bool conflicts = false;
                for (int j = 0; j < mutator.categories.Count; j++)
                {
                    if (other.categories.Contains(mutator.categories[j]))
                    {
                        conflicts = true;
                        break;
                    }
                }
                if (conflicts && mutator.priority < other.priority) return false;
            }
            return true;
        }
    }
}
