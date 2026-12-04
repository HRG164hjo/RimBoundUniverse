using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v3.9 faction settlement rules. Story-required factions (player faction,
    /// requiredCountAtGameStart, replacement chains) are always exempt.
    /// </summary>
    internal static class RBUFactionRules
    {
        private static readonly FieldInfo PlayerFactionField =
            AccessTools.Field(typeof(ScenPart_PlayerFaction), "factionDef");

        internal static bool Allows(FactionDef def)
        {
            if (def == null) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return true;
            if (IsStoryForced(def)) return true;

            bool forced = world.ForcedFactions.Contains(def.defName);
            bool disallowed = world.DisallowedFactions.Contains(def.defName);
            if (forced && disallowed)
                RBULog.Error("RBU_WorldTypeDef " + world.DefName + ": faction " + def.defName +
                             " is both forcedFaction and disallowedFaction; forced wins.");
            if (forced) return true;
            if (disallowed) return false;

            RBUTechLevel level = (RBUTechLevel)(byte)def.techLevel;
            if (level == RBUTechLevel.Undefined) level = RBUTechLevel.Animal;
            return (byte)level >= (byte)world.EffectiveMinTechLevel;
        }

        internal static string Reason(FactionDef def)
        {
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null || def == null) return "RBU world type does not allow this faction.";
            if (world.DisallowedFactions.Contains(def.defName) && !world.ForcedFactions.Contains(def.defName))
                return "Disallowed by " + world.Label + ".";
            RBUTechLevel level = (RBUTechLevel)(byte)def.techLevel;
            if (level == RBUTechLevel.Undefined) level = RBUTechLevel.Animal;
            if ((byte)level < (byte)world.EffectiveMinTechLevel)
                return "Requires tech level " + world.EffectiveMinTechLevel + " on " + world.Label + ".";
            return "RBU world type does not allow this faction.";
        }

        private static bool IsStoryForced(FactionDef def)
        {
            if (def.isPlayer || def.requiredCountAtGameStart > 0 || def.replacesFaction != null) return true;
            if (Find.Scenario == null || PlayerFactionField == null) return false;
            foreach (ScenPart part in Find.Scenario.AllParts)
            {
                ScenPart_PlayerFaction player = part as ScenPart_PlayerFaction;
                if (player == null) continue;
                if (PlayerFactionField.GetValue(player) as FactionDef == def) return true;
            }
            return false;
        }
    }
}
