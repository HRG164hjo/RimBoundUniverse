using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.7: settings that are frozen for the lifetime of an RBU universe.
    ///
    /// The three vanilla "leave the planet / end the game" quest lines are
    /// incompatible with a multi-planet game: finishing one would run the
    /// credits while the crew is still supposed to travel. They are blocked at
    /// the incident layer (and any already-generated copy is ended on load),
    /// so no planet can start them again.
    ///
    ///   * EndGame_ShipEscape                (Ship to the Stars / 飞船任务)
    ///   * EndGame_RoyalAscent               (Royal Ascent / 荣誉晋升)
    ///   * EndGame_ArchonexusVictory*        (Archonexus / 超凡枢纽)
    /// </summary>
    public static class RBUWorldLocks
    {
        public const string ShipEscape = "EndGame_ShipEscape";
        public const string RoyalAscent = "EndGame_RoyalAscent";
        public const string Archonexus = "EndGame_ArchonexusVictory";

        public static bool IsActive
        {
            get { return Current.Game != null && GameComponent_UniverseAnchor.Current != null; }
        }

        public static bool IsEndGameQuest(QuestScriptDef def)
        {
            if (def == null || string.IsNullOrEmpty(def.defName)) return false;
            return string.Equals(def.defName, ShipEscape, StringComparison.Ordinal) ||
                   string.Equals(def.defName, RoyalAscent, StringComparison.Ordinal) ||
                   def.defName.StartsWith(Archonexus, StringComparison.Ordinal);
        }

        public static bool BlocksIncident(IncidentDef def)
        {
            return IsActive && def != null && IsEndGameQuest(def.questScriptDef);
        }

        /// <summary>End any ending quest that an older save already generated.</summary>
        public static void EndForbiddenQuests()
        {
            if (!IsActive) return;
            QuestManager manager = Find.QuestManager;
            if (manager == null) return;

            List<Quest> quests = new List<Quest>(manager.QuestsListForReading);
            int ended = 0;
            for (int i = 0; i < quests.Count; i++)
            {
                Quest quest = quests[i];
                if (quest == null || quest.Historical || !IsEndGameQuest(quest.root)) continue;
                if (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted) continue;
                try
                {
                    quest.End(QuestEndOutcome.Fail, false, false);
                    ended++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not end forbidden quest " + quest.root.defName + ": " + ex.Message);
                }
            }
            if (ended > 0)
                RBULog.Message("[RBU] Ended " + ended + " vanilla ending quest(s); RBU universes do not end on one planet.");
        }
    }
}
