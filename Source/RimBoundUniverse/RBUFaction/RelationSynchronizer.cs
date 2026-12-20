using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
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
        /// <summary>
        /// v7.50: kept only for source compatibility - nothing in RBU branches on
        /// this string any more. Global-faction membership is decided by
        /// RBUGlobalFactions (DefModExtension first, built-in list second), which
        /// already covers WNA_FactionWNA plus Mechanoid/Insect/Entities.
        /// </summary>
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
                ApplyList(universe.GlobalRelations, "global", skipGlobalFactions: false);

                // skipGlobalFactions: a planet written by an older build may still carry copies of
                // global-faction relations in its local list. Those copies are stale by definition
                // (global is authoritative for such pairs) and would otherwise win the "local wins"
                // race and drag the shared goodwill back to whatever this planet last saw.
                ApplyList(planet.LocalRelations, "local:" + planet.Id, skipGlobalFactions: true);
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

                    // No goodwill dimension (hidden / temporary): kind is owned by the mod that
                    // created the faction, and baseGoodwill carries no meaning. Capturing it would
                    // write a bogus record into the universe file, which ApplyList would then try
                    // to "repair" on the next load - re-raising the phantom relation letter.
                    if (!a.HasGoodwill || !b.HasGoodwill) continue;

                    // Store the LIVE kind, not one derived from goodwill. kind is a hysteresis
                    // state (vanilla's CheckKindThresholds only leaves Ally at goodwill <= 0, not
                    // <= allyLine), so it cannot be recomputed from the goodwill number without
                    // flattening that history - and doing so is what silently turned every
                    // permanently-hostile pair into Neutral once WNA's uncapped-goodwill feature
                    // scaled the thresholds.
                    int goodwill = a.BaseGoodwillWith(b);
                    RelationRecord record = new RelationRecord(guidA, guidB, goodwill, a.RelationKindWith(b).ToString());

                    // Global factions (WNA_FactionWNA / WNA_FactionPCC, Mechanoid, Insect, Entities)
                    // are universe-scoped, so their goodwill is stored in GlobalRelations ONLY.
                    // Writing them to both lists made the per-planet copy overwrite the shared one
                    // on every load (Apply runs global first, local second), which quietly turned
                    // "global goodwill" into "goodwill of whichever planet you are standing on".
                    // Everything else stays per-planet.
                    if (IsWna(a) || IsWna(b)) wnaGlobal.Add(record);
                    else local.Add(record);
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

        private static void ApplyList(List<RelationRecord> records, string scope, bool skipGlobalFactions)
        {
            if (records == null || records.Count == 0) return;
            int changed = 0;
            int skipped = 0;
            for (int i = 0; i < records.Count; i++)
            {
                RelationRecord record = records[i];
                if (record == null || string.Equals(record.A, record.B, StringComparison.Ordinal)) continue;
                Faction a, b;
                if (!FactionGuidRegistry.TryGetFaction(record.A, out a)) continue;
                if (!FactionGuidRegistry.TryGetFaction(record.B, out b)) continue;

                // Stale global-faction copies in a per-planet list: the global list owns these
                // pairs, so applying the planet's copy would clobber the shared value.
                if (skipGlobalFactions && (IsWna(a) || IsWna(b)))
                {
                    skipped++;
                    continue;
                }

                // Factions without a goodwill dimension (hidden or temporary - WNA_FactionPCC
                // and vanilla Ancients/AncientsHostile are the common cases) do not take part
                // in the goodwill system at all: Faction.HasGoodwill is false, so GoodwillWith
                // and GoodwillSituationManager.RecalculateAll skip them entirely and their
                // relation is carried by `kind` alone.
                //
                // For those pairs, re-deriving kind from a stale baseGoodwill would fight the
                // code that owns them (WNA's WNAFactionRelationPolicy writes kind directly) and
                // would fire Notify_GoodwillSituationsChanged on every load - the exact
                // "phantom relation letter on load" this file's comments warn about.
                if (!a.HasGoodwill || !b.HasGoodwill)
                {
                    skipped++;
                    continue;
                }

                int current = a.BaseGoodwillWith(b);
                FactionRelationKind currentKind = a.RelationKindWith(b);

                FactionRelationKind storedKind = currentKind;
                bool hasStoredKind = Enum.TryParse(record.Kind, true, out storedKind);

                int delta = record.Goodwill - current;

                // The universe record's own `kind` is authoritative whenever the goodwill agrees,
                // and it must never be re-derived from goodwill alone.
                //
                // Why: vanilla's CheckKindThresholds is a HYSTERESIS state machine, not a
                // pure function of goodwill. Ally only falls back to Neutral at goodwill <= 0
                // (not <= 75), and Hostile only recovers at >= 0 (not >= -75). Two consequences
                // that make "kind = f(goodwill)" unsound:
                //   * vanilla's standard natural-enemy value is -100. Under the default -75
                //     hostile line that reads Hostile, but WNA's uncapped-goodwill feature scales
                //     the line to -750, under which -100 reads Neutral. Re-deriving there
                //     silently rewrote every permanently-hostile pair to Neutral on every load -
                //     and each rewrite fired a relation letter, because `kind` no longer matched.
                //   * any faction sitting between two thresholds (e.g. 375) has a live kind that
                //     depends on how it got there, and cannot be recomputed from the number.
                //
                // So the rule is: keep the stored kind as long as the goodwill matches. Only fall
                // back to a derived kind when this file has no usable kind for the pair (a record
                // written by an ancient build), which is the sole case the derivation was for.
                FactionRelationKind expectedKind = hasStoredKind
                    ? storedKind
                    : DeriveKind(current);

                // Only touch the relation when something genuinely differs. The old code wrote
                // kind unconditionally and fired Notify_GoodwillSituationsChanged on both sides
                // even when nothing had changed, which on every load re-ran
                // FactionRelation.CheckKindThresholds for every pair, spammed
                // "no longer hostile" letters, and made every lord on every map
                // EndCurrentJob at once - producing the "started 10 jobs in one tick" storm.
                if (delta == 0 && currentKind == expectedKind)
                    continue;

                FactionRelation relA = a.RelationWith(b);
                FactionRelation relB = b.RelationWith(a);

                if (delta != 0)
                {
                    // Write baseGoodwill on both sides directly instead of calling
                    // ChangeGoodwill_Debug. That method re-runs FactionRelation.CheckKindThresholds,
                    // which broadcasts Lord.Notify_FactionRelationsChanged to every lord on every
                    // map and makes each member EndCurrentJob - the "started 10 jobs in one tick"
                    // storm. Bulk-loading a save has no gameplay event behind it, so the kind is
                    // handled below instead, without any notification.
                    //
                    // The clamp bounds are NOT vanilla's -100..100. WNA's uncapped-goodwill feature
                    // raises the real ceiling (1000 by default), and a hardcoded +-100 here would
                    // truncate any legitimate value above it - WNA-granted goodwill of 375 became
                    // 100, which then produced a fresh non-zero delta on the next load and never
                    // converged. Bound by the record target instead: record.Goodwill came from a
                    // previous Capture of live state, so it is by construction in range.
                    int target = record.Goodwill;
                    if (relA != null) relA.baseGoodwill = target;
                    if (relB != null) relB.baseGoodwill = target;
                }

                // Stamp the stored kind rather than re-deriving it. See the long note above: kind is
                // a hysteresis state, not a function of goodwill, and re-deriving it here would
                // overwrite a legitimate Hostile with Neutral the moment the goodwill scale grows.
                if (relA != null && relA.kind != expectedKind) relA.kind = expectedKind;
                if (relB != null && relB.kind != expectedKind) relB.kind = expectedKind;

                a.Notify_GoodwillSituationsChanged(b, false, null, GlobalTargetInfo.Invalid);
                b.Notify_GoodwillSituationsChanged(a, false, null, GlobalTargetInfo.Invalid);
                changed++;
            }
            RBULog.Dev("Applied " + changed + "/" + records.Count + " relations from scope " + scope
                + (skipped > 0 ? " (" + skipped + " stale global-faction copies skipped)" : ""));
        }

        /// <summary>
        /// LAST-RESORT fallback, used only when a universe record carries no parsable kind
        /// (written by a build predating the kind column). Live and freshly-captured records
        /// always carry their own kind, and that field is stamped verbatim - see the long note
        /// in ApplyList for why kind must never be recomputed from goodwill.
        ///
        /// The thresholds themselves follow WNA's goodwill cap when that mod is present and its
        /// "unlimit faction goodwill" option is on; otherwise they are vanilla's -75 / 75.
        /// WNA is an optional dependency and RBU must not reference its assembly, so this is
        /// resolved reflectively - with a graceful fallback, a retry when the assembly is merely
        /// not loaded yet, and a re-read whenever the configured cap changes.
        /// </summary>
        private static FactionRelationKind DeriveKind(int goodwill)
        {
            EnsureThresholds();
            if (goodwill <= hostileThreshold) return FactionRelationKind.Hostile;
            if (goodwill >= allyThreshold) return FactionRelationKind.Ally;
            return FactionRelationKind.Neutral;
        }

        private static int hostileThreshold = -75;
        private static int allyThreshold = 75;
        private static bool thresholdsProbed;
        private static int probedCap = int.MinValue;
        private static System.Reflection.MethodInfo scaleThresholdMethod;
        private static System.Reflection.PropertyInfo capProperty;

        /// <summary>
        /// Reads WNA.WNAUtility.WNAGoodwillCap.ScaleThreshold(int) whenever the configured cap
        /// changes. Any failure (WNA absent, its assembly not loaded yet, the type renamed, the
        /// getter throwing) leaves the vanilla -75 / 75 in place, so this can never break relation
        /// syncing.
        ///
        /// The probe is re-run only when WNA's Cap differs from the last probed value: the player
        /// can raise or lower the ceiling from the settings window at any time, and a stale
        /// threshold would silently mis-classify relations until the next restart. The reflection
        /// handles are resolved once and reused, so the steady-state cost is one property read.
        /// </summary>
        private static void EnsureThresholds()
        {
            if (!thresholdsProbed && !BindThresholdHandles()) return;
            if (scaleThresholdMethod == null || capProperty == null) return;

            try
            {
                int liveCap = (int)capProperty.GetValue(null);
                if (liveCap == probedCap) return;
                probedCap = liveCap;

                object hostile = scaleThresholdMethod.Invoke(null, new object[] { -75 });
                object ally = scaleThresholdMethod.Invoke(null, new object[] { 75 });
                if (hostile is int h && ally is int a)
                {
                    hostileThreshold = h;
                    allyThreshold = a;
                    RBULog.Dev("Relation thresholds follow WNA goodwill cap " + liveCap +
                               ": hostile<=" + hostileThreshold + ", ally>=" + allyThreshold + ".");
                }
            }
            catch (Exception ex)
            {
                // Keep the last good values rather than reverting to vanilla mid-session.
                RBULog.Warning("Could not read WNA goodwill thresholds. " + ex.Message);
            }
        }

        /// <summary>
        /// One-time reflective lookup. ScaleThreshold / Cap are internal static members of an
        /// internal type, so Type.GetType cannot find them - the loaded assemblies are walked
        /// instead.
        ///
        /// Returns false when the lookup could not be completed at all (WNA's assembly not loaded
        /// yet, which is a matter of mod load order rather than a permanent absence). In that case
        /// thresholdsProbed stays false and the next call retries, so RBU eventually picks the
        /// scaling up instead of being stuck on vanilla -75 / 75 for the whole session. A genuine
        /// absence (WNA not installed at all) simply keeps retrying an assembly-name scan, which is
        /// a few dictionary lookups - cheap enough to be irrelevant.
        /// </summary>
        private static bool BindThresholdHandles()
        {
            try
            {
                System.Reflection.Assembly wna = null;
                System.Reflection.Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    System.Reflection.Assembly asm = loaded[i];
                    if (asm == null) continue;
                    if (string.Equals(asm.GetName().Name, "WNA", StringComparison.Ordinal))
                    {
                        wna = asm;
                        break;
                    }
                }
                if (wna == null) return false;   // not loaded yet - retry next call

                Type capType = wna.GetType("WNA.WNAUtility.WNAGoodwillCap", false);
                if (capType == null) return false;

                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic;
                System.Reflection.MethodInfo scale = capType.GetMethod("ScaleThreshold", flags, null,
                    new[] { typeof(int) }, null);
                System.Reflection.PropertyInfo capProp = capType.GetProperty("Cap", flags);

                // Found the assembly but the expected members are gone (renamed / refactored).
                // That is permanent: give up for good and stay vanilla rather than retrying forever.
                thresholdsProbed = true;
                if (scale == null || capProp == null)
                {
                    RBULog.Warning("WNA assembly found but WNAGoodwillCap.ScaleThreshold/Cap could not be " +
                                   "resolved; relation thresholds stay vanilla -75/75.");
                    return false;
                }
                scaleThresholdMethod = scale;
                capProperty = capProp;
                return true;
            }
            catch (Exception ex)
            {
                thresholdsProbed = true;
                scaleThresholdMethod = null;
                capProperty = null;
                RBULog.Warning("Could not bind WNA goodwill thresholds; using vanilla -75/75. " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// v7.50: any universe-global faction, not just WNA. A relation between a
        /// local faction and ANY global one describes a cross-planet agreement, so
        /// it has to be promoted to GlobalRelations - treating only WNA that way
        /// meant a relation with a global Mechanoid/Insect/Entities faction was
        /// stored per planet and forgotten on the next jump.
        /// </summary>
        private static bool IsWna(Faction faction)
        {
            return faction != null && faction.def != null &&
                   RBUGlobalFactions.IsGlobal(faction.def);
        }

        private static bool IsWnaGuid(UniverseDocument universe, RelationRecord record)
        {
            Faction a, b;
            return (FactionGuidRegistry.TryGetFaction(record.A, out a) && IsWna(a)) ||
                   (FactionGuidRegistry.TryGetFaction(record.B, out b) && IsWna(b));
        }
    }
}
