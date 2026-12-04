using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// Maps runtime Faction instances to stable cross-file GUIDs.
    ///
    /// Verse's GetUniqueLoadID() is "Faction_&lt;loadID&gt;" and loadID is only
    /// unique inside a single save, so it cannot be used as a universe-wide key.
    /// RBU derives the GUID from defName + per-def instance index and registers
    /// it in the universe roster. WNA_FactionWNA is handled by the same rule.
    /// </summary>
    public static class FactionGuidRegistry
    {
        private static readonly Dictionary<Faction, string> GuidByFaction = new Dictionary<Faction, string>();
        private static readonly Dictionary<string, Faction> FactionByGuid = new Dictionary<string, Faction>(StringComparer.Ordinal);
        private static readonly HashSet<string> RegisteredGuids = new HashSet<string>(StringComparer.Ordinal);

        public static void Rebuild()
        {
            GuidByFaction.Clear();
            FactionByGuid.Clear();
            RegisteredGuids.Clear();

            if (Current.Game == null || Find.FactionManager == null) return;

            Dictionary<string, int> counters = new Dictionary<string, int>(StringComparer.Ordinal);
            List<Faction> factions = new List<Faction>(Find.FactionManager.AllFactionsListForReading);
            factions.Sort((a, b) => a.loadID.CompareTo(b.loadID));

            for (int i = 0; i < factions.Count; i++)
            {
                Faction faction = factions[i];
                if (faction == null || faction.def == null) continue;
                string defName = faction.def.defName ?? string.Empty;
                int index;
                if (!counters.TryGetValue(defName, out index)) index = 0;
                counters[defName] = index + 1;

                string guid = ComputeGuid(defName, index);
                // Collision guard for unusual mod setups that spawn duplicate defName/index.
                while (RegisteredGuids.Contains(guid))
                {
                    index++;
                    guid = ComputeGuid(defName, index);
                    counters[defName] = index + 1;
                }

                RegisteredGuids.Add(guid);
                GuidByFaction[faction] = guid;
                FactionByGuid[guid] = faction;
            }

            RBULog.Dev("Rebuilt faction GUID registry: " + GuidByFaction.Count + " factions.");
        }

        public static bool TryGetGuid(Faction faction, out string guid)
        {
            guid = null;
            if (faction == null) return false;
            string found;
            if (GuidByFaction.TryGetValue(faction, out found))
            {
                guid = found;
                return true;
            }
            // Late-added faction (e.g. developer tool): derive from defName + loadID
            // and register immediately so it participates in the next sync.
            if (faction.def == null) return false;
            string defName = faction.def.defName ?? string.Empty;
            guid = ComputeGuid(defName, Math.Max(0, faction.loadID));
            GuidByFaction[faction] = guid;
            FactionByGuid[guid] = faction;
            RegisteredGuids.Add(guid);
            return true;
        }

        public static bool TryGetFaction(string guid, out Faction faction)
        {
            faction = null;
            if (string.IsNullOrEmpty(guid)) return false;
            return FactionByGuid.TryGetValue(guid, out faction) && faction != null;
        }

        public static string ComputeGuid(string defName, int instanceIndex)
        {
            ulong hash = UniverseIds.Hash64("RBU:FACTION:" + (defName ?? string.Empty) + ":" + instanceIndex);
            return "F-" + hash.ToString("x16");
        }

        public static IEnumerable<KeyValuePair<string, Faction>> All => FactionByGuid;
    }
}
