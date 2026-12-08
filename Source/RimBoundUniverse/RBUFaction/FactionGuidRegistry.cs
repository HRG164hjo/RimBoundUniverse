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
    /// RBU derives the GUID from defName + a FIXED SLOT inside that def.
    ///
    /// v7.8: slots, not runtime order. A planet may deliberately skip some
    /// faction instances (RBUPlanetFactions), so "the second OutlanderCivil on
    /// this map" is not a stable identity - the second *slot* is. The universe
    /// roster owns the slot assignment; anything without a recorded slot falls
    /// back to the first free one.
    /// </summary>
    public static class FactionGuidRegistry
    {
        private static readonly Dictionary<Faction, string> GuidByFaction = new Dictionary<Faction, string>();
        private static readonly Dictionary<string, Faction> FactionByGuid = new Dictionary<string, Faction>(StringComparer.Ordinal);
        private static readonly HashSet<string> RegisteredGuids = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<Faction, int> SlotByFaction = new Dictionary<Faction, int>();
        private static readonly Dictionary<string, int> SlotByGuid = new Dictionary<string, int>(StringComparer.Ordinal);

        public static void Rebuild()
        {
            Rebuild(null);
        }

        /// <summary>
        /// v7.8: when a universe roster is supplied, factions are bound to the
        /// roster's recorded slots instead of "nth instance of this def". A
        /// duplicate or missing slot is pushed to the next free one, so a
        /// hand-edited or legacy roster can never make two factions share a guid.
        /// </summary>
        public static void Rebuild(UniverseDocument roster)
        {
            GuidByFaction.Clear();
            FactionByGuid.Clear();
            RegisteredGuids.Clear();
            SlotByFaction.Clear();
            SlotByGuid.Clear();

            if (Current.Game == null || Find.FactionManager == null) return;

            // defName -> slot the roster wants for the next faction of that def.
            Dictionary<string, Queue<int>> wanted =
                new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
            if (roster != null)
            {
                for (int i = 0; i < roster.FactionRecords.Count; i++)
                {
                    UniverseFactionRecord record = roster.FactionRecords[i];
                    if (record == null || string.IsNullOrEmpty(record.DefName)) continue;
                    Queue<int> slots;
                    if (!wanted.TryGetValue(record.DefName, out slots))
                    {
                        slots = new Queue<int>();
                        wanted[record.DefName] = slots;
                    }
                    slots.Enqueue(record.SlotIndex);
                }
            }

            Dictionary<string, int> nextSlot = new Dictionary<string, int>(StringComparer.Ordinal);
            List<Faction> factions = new List<Faction>(Find.FactionManager.AllFactionsListForReading);
            factions.Sort((a, b) => a.loadID.CompareTo(b.loadID));

            for (int i = 0; i < factions.Count; i++)
            {
                Faction faction = factions[i];
                if (faction == null || faction.def == null) continue;
                string defName = faction.def.defName ?? string.Empty;

                int slot;
                int floor;
                if (!nextSlot.TryGetValue(defName, out floor)) floor = 0;
                Queue<int> queue;
                if (wanted.TryGetValue(defName, out queue) && queue.Count > 0)
                {
                    slot = queue.Dequeue();
                    if (slot < floor) slot = floor;   // collision: push forward
                }
                else
                {
                    slot = floor;
                }

                string guid = ComputeGuid(defName, slot);
                // Defensive: a roster with two identical slots still must not
                // merge two live factions.
                while (RegisteredGuids.Contains(guid))
                {
                    slot++;
                    guid = ComputeGuid(defName, slot);
                }
                nextSlot[defName] = slot + 1;

                RegisteredGuids.Add(guid);
                GuidByFaction[faction] = guid;
                FactionByGuid[guid] = faction;
                SlotByFaction[faction] = slot;
                SlotByGuid[guid] = slot;
            }

            RBULog.Dev("Rebuilt faction GUID registry: " + GuidByFaction.Count + " factions" +
                       (roster != null ? " (roster-bound slots)." : "."));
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
            // Late-added faction (e.g. developer tool, quest extra faction):
            // take the first free slot of its def and register immediately so it
            // participates in the next sync.
            if (faction.def == null) return false;
            string defName = faction.def.defName ?? string.Empty;
            int slot = NextFreeSlot(defName);
            guid = ComputeGuid(defName, slot);
            GuidByFaction[faction] = guid;
            FactionByGuid[guid] = faction;
            RegisteredGuids.Add(guid);
            SlotByFaction[faction] = slot;
            SlotByGuid[guid] = slot;
            return true;
        }

        public static bool TryGetFaction(string guid, out Faction faction)
        {
            faction = null;
            if (string.IsNullOrEmpty(guid)) return false;
            return FactionByGuid.TryGetValue(guid, out faction) && faction != null;
        }

        /// <summary>v7.8: the def-local slot this faction occupies (universe identity).</summary>
        public static int SlotOf(Faction faction)
        {
            int slot;
            return faction != null && SlotByFaction.TryGetValue(faction, out slot) ? slot : 0;
        }

        public static int SlotForGuid(string guid)
        {
            int slot;
            return !string.IsNullOrEmpty(guid) && SlotByGuid.TryGetValue(guid, out slot) ? slot : 0;
        }

        private static int NextFreeSlot(string defName)
        {
            int slot = 0;
            while (RegisteredGuids.Contains(ComputeGuid(defName, slot))) slot++;
            return slot;
        }

        public static string ComputeGuid(string defName, int instanceIndex)
        {
            ulong hash = UniverseIds.Hash64("RBU:FACTION:" + (defName ?? string.Empty) + ":" + instanceIndex);
            return "F-" + hash.ToString("x16");
        }

        public static IEnumerable<KeyValuePair<string, Faction>> All => FactionByGuid;
    }
}
