using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// Keeps Faction.relations aligned with the external relation lists.
    ///
    /// v3 finding: Faction.SetRelation only swaps the private lists and does not
    /// notify anyone; SetRelationDirect refuses goodwill-using factions. The
    /// correct public primitive is ChangeGoodwill_Debug (writes both sides) followed
    /// by Notify_GoodwillSituationsChanged on both sides.
    /// </summary>
    public static class RelationSynchronizer
    {
        public const string WnaFactionDefName = "WNA_FactionWNA";

        private static bool applying;
        private static bool dirty;

        public static bool Applying => applying;
        public static bool Dirty => dirty;

        public static void MarkDirty()
        {
            if (!applying) dirty = true;
        }

        public static void ClearDirty()
        {
            dirty = false;
        }

        /// <summary>Apply global relations first, then the planet's local list (local wins).</summary>
        public static void Apply(UniverseDocument universe, PlanetDocument planet)
        {
            if (universe == null || planet == null) return;
            if (Current.Game == null || Find.FactionManager == null) return;

            FactionGuidRegistry.Rebuild(universe);
            applying = true;
            try
            {
                ApplyList(universe.GlobalRelations, "global");
                ApplyList(planet.LocalRelations, "local:" + planet.Id);
            }
            finally
            {
                applying = false;
                dirty = false;
            }
        }

        /// <summary>
        /// Capture the live goodwill state into the planet's local list.
        /// Any relation involving WNA_FactionWNA is additionally mirrored into
        /// the universe's global list (WNA compatibility point 2).
        /// </summary>
        public static void Capture(UniverseDocument universe, PlanetDocument planet)
        {
            if (universe == null || planet == null) return;
            if (Current.Game == null || Find.FactionManager == null) return;

            FactionGuidRegistry.Rebuild(universe);
            List<Faction> factions = new List<Faction>(Find.FactionManager.AllFactionsListForReading);
            factions.Sort((a, b) => a.loadID.CompareTo(b.loadID));

            List<RelationRecord> local = new List<RelationRecord>();
            List<RelationRecord> wnaGlobal = new List<RelationRecord>();

            for (int i = 0; i < factions.Count; i++)
            {
                Faction a = factions[i];
                if (a == null || !FactionGuidRegistry.TryGetGuid(a, out string guidA)) continue;
                for (int j = i + 1; j < factions.Count; j++)
                {
                    Faction b = factions[j];
                    if (b == null || !FactionGuidRegistry.TryGetGuid(b, out string guidB)) continue;
                    if (a.RelationWith(b, allowNull: true) == null) continue;

                    RelationRecord record = new RelationRecord(guidA, guidB, a.BaseGoodwillWith(b), a.RelationKindWith(b).ToString());
                    local.Add(record);
                    if (IsWna(a) || IsWna(b)) wnaGlobal.Add(record);
                }
            }

            UniverseStore.ReplaceRelations(planet.LocalRelations, local);

            // Keep non-WNA global entries (they represent cross-planet agreements).
            List<RelationRecord> mergedGlobal = new List<RelationRecord>();
            for (int i = 0; i < universe.GlobalRelations.Count; i++)
            {
                RelationRecord existing = universe.GlobalRelations[i];
                if (!IsWnaGuid(universe, existing)) mergedGlobal.Add(existing);
            }
            mergedGlobal.AddRange(wnaGlobal);
            UniverseStore.ReplaceRelations(universe.GlobalRelations, mergedGlobal);
        }

        private static void ApplyList(List<RelationRecord> records, string scope)
        {
            if (records == null || records.Count == 0) return;
            for (int i = 0; i < records.Count; i++)
            {
                RelationRecord record = records[i];
                if (record == null || string.Equals(record.A, record.B, StringComparison.Ordinal)) continue;
                Faction a, b;
                if (!FactionGuidRegistry.TryGetFaction(record.A, out a)) continue;
                if (!FactionGuidRegistry.TryGetFaction(record.B, out b)) continue;

                int delta = record.Goodwill - a.BaseGoodwillWith(b);
                if (delta != 0) a.ChangeGoodwill_Debug(b, delta);

                FactionRelationKind kind;
                if (Enum.TryParse(record.Kind, true, out kind))
                {
                    a.RelationWith(b).kind = kind;
                    b.RelationWith(a).kind = kind;
                }

                // Refresh caches, Lord notifications and colored text on both sides.
                a.Notify_GoodwillSituationsChanged(b, false, null, GlobalTargetInfo.Invalid);
                b.Notify_GoodwillSituationsChanged(a, false, null, GlobalTargetInfo.Invalid);
            }
            RBULog.Dev("Applied " + records.Count + " relations from scope " + scope);
        }

        private static bool IsWna(Faction faction)
        {
            return faction != null && faction.def != null &&
                   string.Equals(faction.def.defName, WnaFactionDefName, StringComparison.Ordinal);
        }

        private static bool IsWnaGuid(UniverseDocument universe, RelationRecord record)
        {
            Faction a, b;
            return (FactionGuidRegistry.TryGetFaction(record.A, out a) && IsWna(a)) ||
                   (FactionGuidRegistry.TryGetFaction(record.B, out b) && IsWna(b));
        }
    }
}
