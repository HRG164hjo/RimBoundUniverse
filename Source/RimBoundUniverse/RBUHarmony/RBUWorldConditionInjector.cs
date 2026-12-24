using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v3.9: inject the star/world type's permanent GameConditions into the
    /// scenario only while a map is being generated, then remove them. The
    /// registered conditions are serialized into the map save by vanilla.
    /// </summary>
    internal static class RBUWorldConditionInjector
    {
        private static readonly List<ScenPart_PermaGameCondition> Parts = new List<ScenPart_PermaGameCondition>();
        private static readonly FieldInfo ConditionField =
            AccessTools.Field(typeof(ScenPart_PermaGameCondition), "gameCondition");

        internal static IEnumerable<ScenPart> InjectedParts => Parts;
        internal static bool HasInjectedParts => Parts.Count > 0;

        internal static void Begin()
        {
            Parts.Clear();
            if (Find.Scenario == null) return;

            // GenerateWorld's Postfix has already reset the active context by
            // the time the first map is generated. Use the one-shot snapshot
            // captured by RBUWorldGenContext.Begin instead.
            if (!RBUWorldGenContext.ConsumeMapGenTypePending()) return;

            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(RBUWorldGenContext.MapGenStarTypeDefName);
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.MapGenWorldTypeDefName);
            if (star != null)
            {
                foreach (string name in star.GameConditionDefs) names.Add(name);
                if (star.Dark) names.Add("RBU_DarkStar");
            }
            if (world != null)
                foreach (string name in world.GameConditionDefs) names.Add(name);
            if (names.Count == 0) return;

            ScenPartDef partDef = DefDatabase<ScenPartDef>.GetNamedSilentFail("PermanentGameCondition");
            if (partDef == null || ConditionField == null)
            {
                RBULog.Warning("RBU world conditions: permanent ScenPart def unavailable.");
                return;
            }

            foreach (string name in names)
            {
                GameConditionDef condition = DefDatabase<GameConditionDef>.GetNamedSilentFail(name);
                if (condition == null)
                {
                    RBULog.Warning("RBU world condition def not found: " + name);
                    continue;
                }
                ScenPart_PermaGameCondition part = new ScenPart_PermaGameCondition { def = partDef };
                ConditionField.SetValue(part, condition);
                Parts.Add(part);
            }
        }

        internal static void End()
        {
            Parts.Clear();
        }
    }

    [HarmonyPatch(typeof(MapGenerator), "GenerateMap")]
    internal static class Patch_MapGeneratorWorldConditions
    {
        private static void Prefix()
        {
            RBUWorldConditionInjector.Begin();
        }

        private static void Postfix()
        {
            RBUWorldConditionInjector.End();
        }
    }
}
