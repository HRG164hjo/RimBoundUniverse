using System.Collections.Generic;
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
    ///
    /// v7.41: public, because RBUPlanetFactionRoster now calls Allows() when it
    /// builds the faction list handed to WorldGenerator - see the comment there
    /// for why the CanExistOnLayer postfix was not enough.
    /// </summary>
    public static class RBUFactionRules
    {
        private static readonly FieldInfo PlayerFactionField =
            AccessTools.Field(typeof(ScenPart_PlayerFaction), "factionDef");

        /// <summary>Mirrors RBUSettings.RespectRequiredFactionCount so this
        /// static class does not have to reach into the settings object on every
        /// faction test.</summary>
        public static bool RespectRequiredCount;

        public static bool Allows(FactionDef def)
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

        /// <summary>
        /// v7.42: the factions vanilla would have force-created from
        /// requiredCountAtGameStart, for callers that build an explicit faction
        /// list for WorldGenerator.
        ///
        /// Vanilla only applies the field in InitializeFactions' `factions == null`
        /// branch. RBU always passes a list, so without this the field has no
        /// effect at all. Only defs that are BOTH required and permitted by the
        /// world type are returned - the field says "must exist", not "ignore the
        /// world's rules". Returns an empty list when the setting is off.
        /// </summary>
        public static List<FactionDef> RequiredDefs()
        {
            List<FactionDef> result = new List<FactionDef>();
            if (!RespectRequiredCount) return result;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            foreach (FactionDef def in DefDatabase<FactionDef>.AllDefsListForReading)
            {
                if (def == null || def.isPlayer) continue;
                if (def.requiredCountAtGameStart <= 0) continue;
                // Do NOT route this through Allows(): with the setting on,
                // IsStoryForced exempts every required def, so Allows() is a
                // tautology here. The field means "must exist on worlds that
                // accept this faction" - an explicit disallowFaction in XML is
                // a deliberate authoring decision and still wins.
                if (world != null && world.DisallowedFactions.Contains(def.defName)) continue;
                if (!result.Contains(def)) result.Add(def);
            }
            return result;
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
            if (def.isPlayer || def.replacesFaction != null) return true;
            // v7.42: requiredCountAtGameStart is no longer an unconditional
            // exemption - it is gated by the player setting. With the setting
            // OFF (the default) a required faction is judged by tech level like
            // any other, so a Neolithic mechanic-spawning def cannot bypass
            // minTechLevelHabitat. With it ON the def is both exempted here AND
            // force-added by RequiredDefs(), which is what "respect the field"
            // has to mean.
            if (def.requiredCountAtGameStart > 0 && RespectRequiredCount) return true;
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
