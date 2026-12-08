using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.13: guard saves that ALREADY contain two PlayerColony factions.
    /// Older RBU builds passed the player def to GenerateWorld, so
    /// FactionGenerator created one player faction and ScenPart_PlayerFaction
    /// created another. GoodwillSituationManager.RecalculateAll only skips
    /// Faction.OfPlayer, so the spare one is recalculated as an ordinary
    /// faction; CheckHostilityChanged then calls
    /// Faction.OfPlayer.GoodwillWith(sparePlayer) -> GetMaxGoodwill(player) ->
    /// GetSituations(player), which logs an error, returns null and makes
    /// GetMaxGoodwill throw. It repeats every 1000 ticks (about 16.7 s of game
    /// time), which is exactly the low-frequency periodic error in Player.log.
    ///
    /// New worlds no longer create the duplicate (see CacheUniverseFactions /
    /// TakePendingFactionDefs). This patch is only a compatibility net for
    /// already-written saves: on the invalid input path GetSituations returns
    /// an empty list instead of null. Every normal faction still goes through
    /// vanilla unchanged, and no save data is rewritten.
    /// </summary>
    [HarmonyPatch(typeof(GoodwillSituationManager), "GetSituations")]
    internal static class Patch_RbuGoodwillSituationsPlayerFaction
    {
        private static int lastCheckTick = -1;
        private static bool duplicatePlayerFactions;
        private static bool warned;

        private static bool Prefix(Faction other, ref List<GoodwillSituationManager.CachedSituation> __result)
        {
            if (other == null || !other.IsPlayer) return true;
            if (Find.FactionManager == null) return true;

            int tick = GenTicks.TicksGame;
            if (tick != lastCheckTick)
            {
                lastCheckTick = tick;
                duplicatePlayerFactions = false;
                List<Faction> factions = Find.FactionManager.AllFactionsListForReading;
                int players = 0;
                for (int i = 0; i < factions.Count; i++)
                {
                    if (factions[i] == null || !factions[i].IsPlayer) continue;
                    players++;
                    if (players > 1) { duplicatePlayerFactions = true; break; }
                }
            }
            if (!duplicatePlayerFactions) return true;

            if (!warned)
            {
                warned = true;
                RBULog.Warning("[RBU] This save has more than one player faction; " +
                               "guarding GoodwillSituationManager until the duplicate is gone. " +
                               "New RBU worlds will not create one.");
            }
            // A fresh list: callers may keep or mutate the result, and no
            // situation can legitimately apply to a player faction anyway.
            __result = new List<GoodwillSituationManager.CachedSituation>();
            return false;
        }
    }
}
