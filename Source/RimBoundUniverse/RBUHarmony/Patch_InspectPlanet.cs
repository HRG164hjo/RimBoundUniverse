using System;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v3.9: WITab_Planet draws Find.World.info.name, which is the RimWorld
    /// generated world name and never the RBU catalog DisplayName. Swap the
    /// two fields only for the duration of the vanilla draw, then restore.
    /// </summary>
    internal static class RBUInspectNames
    {
        internal static string PlanetName()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            PlanetDocument doc = anchor != null ? (anchor.Moon ?? anchor.Planet) : null;

            // 1. Live catalog document (normal in-game inspection).
            if (doc != null && !string.IsNullOrEmpty(doc.DisplayName)) return doc.DisplayName;

            // 2. v4.6: world-gen snapshot. WITab_Planet is inspectable after
            //    Generate but before StartedNewGame/LoadedGame creates the anchor
            //    (confirmed via Player.log: repeated worldgen, no anchor init).
            //    The snapshot survives Reset() just like the class/seed fields.
            string name = RBUWorldGenContext.MapGenDisplayName;
            if (!string.IsNullOrEmpty(name)) return name;

            return null;
        }

        internal static string SeedString()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            PlanetDocument doc = anchor != null ? (anchor.Moon ?? anchor.Planet) : null;
            if (doc != null && !string.IsNullOrEmpty(doc.SeedString)) return doc.SeedString;
            // v4.5: no anchor during Create World; the world-gen context already
            // holds the authoritative seed for the planet being generated.
            return RBUWorldGenContext.SeedString;
        }

        /// <summary>
        /// v4.5: the anchor document only exists once StartedNewGame/LoadedGame
        /// has run. While the Create World (RBU) page is generating/previewing a
        /// planet, WITab_Planet can already be inspected but the anchor is still
        /// null, so the old single-source lookup always printed "undefined class".
        /// Fall back through the catalog document, the persisted display class,
        /// and the world-gen type snapshot so the label is correct in every phase.
        /// </summary>
        internal static string WorldClassLabel()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            PlanetDocument doc = anchor != null ? (anchor.Moon ?? anchor.Planet) : null;

            // 1. Live catalog document (normal in-game inspection).
            if (doc != null)
            {
                RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(doc.WorldTypeDefName);
                if (world != null && !string.IsNullOrEmpty(world.Label)) return world.Label;
                // 2. Persisted human-readable class from the profile that built
                //    this world. Survives a stale/empty WorldTypeDefName.
                //    v7.46: PlanetClass holds a raw English literal, so it has to
                //    go through RBUText.PlanetClass; returning it directly was why
                //    the star map showed "Terrestrial" in a Chinese game.
                if (!string.IsNullOrEmpty(doc.PlanetClass))
                    return RBUText.PlanetClass(doc.PlanetClass);
            }

            // 3. World-gen snapshot is remembered before the anchor exists and
            //    is deliberately not cleared by Reset(). Covers create/generate.
            RBUWorldTypeData snapshot = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.MapGenWorldTypeDefName);
            if (snapshot != null && !string.IsNullOrEmpty(snapshot.Label)) return snapshot.Label;

            return RBUText.T("Create_UndefinedClass");
        }
    }

    [HarmonyPatch(typeof(WITab_Planet), "FillTab")]
    internal static class Patch_InspectPlanetFillTab
    {
        private static string savedName;
        private static string savedSeed;
        private static bool swapped;

        private static void Prefix()
        {
            if (Find.World == null || Find.World.info == null) return;
            savedName = Find.World.info.name;
            savedSeed = Find.World.info.seedString;
            swapped = true;
            string name = RBUInspectNames.PlanetName();
            if (!string.IsNullOrEmpty(name)) Find.World.info.name = name;
            string seed = RBUInspectNames.SeedString();
            if (!string.IsNullOrEmpty(seed)) Find.World.info.seedString = seed;
        }

        private static void Postfix()
        {
            Restore();
        }

        private static Exception Finalizer(Exception __exception)
        {
            // FillTab threw after the swap: make sure Find.World.info is restored.
            Restore();
            return __exception;
        }

        private static void Restore()
        {
            if (!swapped) return;
            if (Find.World != null && Find.World.info != null)
            {
                Find.World.info.name = savedName;
                Find.World.info.seedString = savedSeed;
            }
            swapped = false;
        }
    }

    [HarmonyPatch(typeof(WITab_Planet), "get_Desc")]
    internal static class Patch_InspectPlanetDesc
    {
        private static void Postfix(ref string __result)
        {
            string label = RBUInspectNames.WorldClassLabel();
            // v7.46: was a hardcoded "World class: ", which stayed English in
            // every non-English game.
            string line = RBUText.T("Create_WorldClass", label);
            if (string.IsNullOrEmpty(__result)) __result = line;
            else __result += "\n" + line;
        }
    }
}
