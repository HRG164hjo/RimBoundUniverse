using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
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
        public static void Apply(UniverseDocument universe, PlanetDocument planet)
        {
            if (universe == null || planet == null) return;
            if (Current.Game == null || Find.FactionManager == null) return;

            FactionGuidRegistry.Rebuild(universe);
            applying = true;
            try
            {
                ApplyList(universe.GlobalRelations, "global", skipGlobalFactions: false);
                ApplyList(planet.LocalRelations, "local:" + planet.Id, skipGlobalFactions: true);
            }
            finally
            {
                applying = false;
                dirty = false;
            }
        }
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
                    if (!a.HasGoodwill || !b.HasGoodwill) continue;
                    int goodwill = a.BaseGoodwillWith(b);
                    RelationRecord record = new RelationRecord(guidA, guidB, goodwill, a.RelationKindWith(b).ToString());
                    if (IsWna(a) || IsWna(b)) wnaGlobal.Add(record);
                    else local.Add(record);
                }
            }
            UniverseStore.ReplaceRelations(planet.LocalRelations, local);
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
                if (skipGlobalFactions && (IsWna(a) || IsWna(b)))
                {
                    skipped++;
                    continue;
                }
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
                FactionRelationKind expectedKind = hasStoredKind
                    ? storedKind
                    : DeriveKind(current);
                if (delta == 0 && currentKind == expectedKind)
                    continue;
                FactionRelation relA = a.RelationWith(b);
                FactionRelation relB = b.RelationWith(a);
                if (delta != 0)
                {
                    int target = record.Goodwill;
                    if (relA != null) relA.baseGoodwill = target;
                    if (relB != null) relB.baseGoodwill = target;
                }
                if (relA != null && relA.kind != expectedKind) relA.kind = expectedKind;
                if (relB != null && relB.kind != expectedKind) relB.kind = expectedKind;
                a.Notify_GoodwillSituationsChanged(b, false, null, GlobalTargetInfo.Invalid);
                b.Notify_GoodwillSituationsChanged(a, false, null, GlobalTargetInfo.Invalid);
                changed++;
            }
            RBULog.Dev("Applied " + changed + "/" + records.Count + " relations from scope " + scope
                + (skipped > 0 ? " (" + skipped + " stale global-faction copies skipped)" : ""));
        }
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
                RBULog.Warning("Could not read WNA goodwill thresholds. " + ex.Message);
            }
        }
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
                if (wna == null) return false;
                Type capType = wna.GetType("WNA.WNAUtility.WNAGoodwillCap", false);
                if (capType == null) return false;
                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic;
                System.Reflection.MethodInfo scale = capType.GetMethod("ScaleThreshold", flags, null,
                    new[] { typeof(int) }, null);
                System.Reflection.PropertyInfo capProp = capType.GetProperty("Cap", flags);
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
