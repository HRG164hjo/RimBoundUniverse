using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Saves the live Odyssey Gravship across the scene reload. The destination
    /// loads it back and hands it to GravshipUtility.ArriveNewMap/ArriveExistingMap,
    /// so vanilla generates the map and places the whole ship.
    /// </summary>
    public static class RBUGravshipTransfer
    {
        private const string FileName = "transfer.gravship";

        // v7.11: a Pawn deep-saved into this standalone file cannot carry
        // references to objects that live in the source Game (Ideo,
        // ApparelPolicy, DrugPolicy). Writing them produced
        // "Could not resolve reference to object with loadID Ideo_13 ..."
        // warnings for every crew member on the destination, and the pawn was
        // then assigned a random fallback ideo. The fields are blanked only for
        // the duration of the write and restored immediately afterwards;
        // RBUTravellingPawns.Restore rebinds the destination's player ideo.
        private static readonly FieldInfo IdeoField =
            AccessTools.Field(typeof(Pawn_IdeoTracker), "ideo");
        private static readonly FieldInfo PreviousIdeosField =
            AccessTools.Field(typeof(Pawn_IdeoTracker), "previousIdeos");
        private static readonly FieldInfo OutfitField =
            AccessTools.Field(typeof(Pawn_OutfitTracker), "curApparelPolicy");
        private static readonly FieldInfo DrugPolicyField =
            AccessTools.Field(typeof(Pawn_DrugPolicyTracker), "curPolicy");
        private static readonly FieldInfo FoodPolicyField =
            AccessTools.Field(typeof(Pawn_FoodRestrictionTracker), "curPolicy");
        private static readonly FieldInfo ReadingPolicyField =
            AccessTools.Field(typeof(Pawn_ReadingTracker), "curPolicy");

        internal struct CrossSaveRefs
        {
            public Pawn_IdeoTracker IdeoTracker;
            public object Ideo;
            public List<Ideo> PreviousIdeos;
            public List<Ideo> PreviousIdeosCopy;
            public Pawn_OutfitTracker Outfits;
            public object Outfit;
            public Pawn_DrugPolicyTracker Drugs;
            public object DrugPolicy;
            public Pawn_FoodRestrictionTracker FoodRestrictions;
            public object FoodPolicy;
            public Pawn_ReadingTracker Reading;
            public object ReadingPolicy;
        }

        private static string PathFor(string universeId)
        {
            return Path.Combine(UniversePaths.UniverseDirectory(universeId), FileName);
        }

        public static bool Save(Gravship gravship, string universeId, bool clearPawns = false)
        {
            if (gravship == null || string.IsNullOrEmpty(universeId)) return false;
            List<CrossSaveRefs> refs = StripCrossSaveReferences(RBUTravellingCrew.Current);
            try
            {
                string path = PathFor(universeId);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (clearPawns)
                {
                    // v7.13: harvest vanilla's in-ship pawn placements BEFORE
                    // the dictionary is cleared. SpawnPawns would otherwise
                    // have used root + PositionData.Data.local on landing, and
                    // that information was thrown away here in v7.11.
                    CapturePlacements(gravship, RBUTravellingCrew.Current);
                    // Pawns carry cross-save ideo references; they are captured
                    // in the live crew block and respawned after landing instead.
                    FieldInfo pawnField = AccessTools.Field(typeof(Gravship), "pawns");
                    IDictionary pawnMap = pawnField == null ? null : pawnField.GetValue(gravship) as IDictionary;
                    pawnMap?.Clear();
                }
                Scribe.saver.InitSaving(path, "rbuGravshipTransfer");
                Scribe_Deep.Look(ref gravship, "gravship");
                // v7.10: the live crew rides along so the destination can spawn
                // the SAME Pawn objects instead of regenerating look-alikes.
                Scribe_Deep.Look(ref RBUTravellingCrew.Current, "crew");
                Scribe.saver.FinalizeSaving();
                RBULog.Message("[RBU] Saved Gravship transfer: " + path);
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not save Gravship transfer: " + ex);
                Scribe.ForceStop();
                return false;
            }
            finally
            {
                RestoreCrossSaveReferences(refs);
            }
        }

        /// <summary>
        /// v7.13/v7.14: copy Gravship.PawnPlacements into the live-crew block.
        /// PawnPlacements applies Gravship.Rotation to the raw offset; that is
        /// the "root + data.local" value the RBU fallback spawner needs. The
        /// raw PositionData is kept alongside it so v7.14 can hand the crew
        /// back to vanilla's SpawnPawns without rotating them twice.
        /// </summary>
        private static void CapturePlacements(Gravship gravship, RBUTravellingCrew crew)
        {
            if (gravship == null || crew == null) return;
            crew.Placements.Clear();
            try
            {
                Dictionary<Pawn, PositionData.Data> placements = gravship.PawnPlacements;
                FieldInfo pawnField = AccessTools.Field(typeof(Gravship), "pawns");
                IDictionary raw = pawnField == null ? null : pawnField.GetValue(gravship) as IDictionary;
                if (crew.Pawns == null) return;
                for (int i = 0; i < crew.Pawns.Count; i++)
                {
                    Pawn pawn = crew.Pawns[i];
                    if (pawn == null) continue;
                    PositionData.Data data = default(PositionData.Data);
                    bool rotated = placements != null && placements.TryGetValue(pawn, out data);
                    PositionData source = raw != null && raw.Contains(pawn)
                        ? raw[pawn] as PositionData : null;
                    if (!rotated && source == null) continue;
                    crew.Placements.Add(new RBUCrewPlacement
                    {
                        PawnIndex = i,
                        Local = rotated ? data.local : source.position,
                        Rotation = rotated ? data.rotation : Rot4.North,
                        Drafted = rotated ? data.drafted : source.drafted,
                        RawLocal = source != null ? source.position : data.local,
                        RelativeRotation = source != null ? (int)source.relativeRotation : 0
                    });
                }
                RBULog.Message("[RBU] Captured " + crew.Placements.Count +
                               " in-ship crew placement(s) for the jump.");
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not capture in-ship crew placements: " + ex.Message);
            }
        }

        internal static List<CrossSaveRefs> StripCrossSaveReferences(RBUTravellingCrew crew)
        {
            List<CrossSaveRefs> result = new List<CrossSaveRefs>();
            if (crew == null || crew.Pawns == null) return result;
            for (int i = 0; i < crew.Pawns.Count; i++)
            {
                Pawn pawn = crew.Pawns[i];
                if (pawn == null) continue;
                result.Add(StripCrossSaveReferences(pawn));
            }
            return result;
        }

        internal static CrossSaveRefs StripCrossSaveReferences(Pawn pawn)
        {
            CrossSaveRefs refs = new CrossSaveRefs();
            if (pawn == null) return refs;
            try
            {
                if (pawn.ideo != null)
                {
                    refs.IdeoTracker = pawn.ideo;
                    if (IdeoField != null)
                    {
                        refs.Ideo = IdeoField.GetValue(pawn.ideo);
                        IdeoField.SetValue(pawn.ideo, null);
                    }
                    if (PreviousIdeosField != null)
                    {
                        refs.PreviousIdeos = PreviousIdeosField.GetValue(pawn.ideo) as List<Ideo>;
                        if (refs.PreviousIdeos != null)
                        {
                            refs.PreviousIdeosCopy = new List<Ideo>(refs.PreviousIdeos);
                            refs.PreviousIdeos.Clear();
                        }
                    }
                }
                if (pawn.outfits != null && OutfitField != null)
                {
                    refs.Outfits = pawn.outfits;
                    refs.Outfit = OutfitField.GetValue(pawn.outfits);
                    OutfitField.SetValue(pawn.outfits, null);
                }
                if (pawn.drugs != null && DrugPolicyField != null)
                {
                    refs.Drugs = pawn.drugs;
                    refs.DrugPolicy = DrugPolicyField.GetValue(pawn.drugs);
                    DrugPolicyField.SetValue(pawn.drugs, null);
                }
                if (pawn.foodRestriction != null && FoodPolicyField != null)
                {
                    refs.FoodRestrictions = pawn.foodRestriction;
                    refs.FoodPolicy = FoodPolicyField.GetValue(pawn.foodRestriction);
                    FoodPolicyField.SetValue(pawn.foodRestriction, null);
                }
                if (pawn.reading != null && ReadingPolicyField != null)
                {
                    refs.Reading = pawn.reading;
                    refs.ReadingPolicy = ReadingPolicyField.GetValue(pawn.reading);
                    ReadingPolicyField.SetValue(pawn.reading, null);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not fully strip cross-save references from " + pawn + ": " + ex.Message);
            }
            return refs;
        }

        internal static void RestoreCrossSaveReferences(List<CrossSaveRefs> refs)
        {
            if (refs == null) return;
            for (int i = 0; i < refs.Count; i++)
                RestoreCrossSaveReferences(refs[i]);
        }

        internal static void RestoreCrossSaveReferences(CrossSaveRefs r)
        {
            try
            {
                if (r.IdeoTracker != null && IdeoField != null) IdeoField.SetValue(r.IdeoTracker, r.Ideo);
                if (r.PreviousIdeos != null && r.PreviousIdeosCopy != null)
                {
                    r.PreviousIdeos.Clear();
                    r.PreviousIdeos.AddRange(r.PreviousIdeosCopy);
                }
                if (r.Outfits != null && OutfitField != null) OutfitField.SetValue(r.Outfits, r.Outfit);
                if (r.Drugs != null && DrugPolicyField != null) DrugPolicyField.SetValue(r.Drugs, r.DrugPolicy);
                if (r.FoodRestrictions != null && FoodPolicyField != null)
                    FoodPolicyField.SetValue(r.FoodRestrictions, r.FoodPolicy);
                if (r.Reading != null && ReadingPolicyField != null)
                    ReadingPolicyField.SetValue(r.Reading, r.ReadingPolicy);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not restore cross-save references: " + ex.Message);
            }
        }

        public static Gravship Load(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return null;
            string path = PathFor(universeId);
            if (!File.Exists(path)) return null;
            try
            {
                Scribe.loader.InitLoading(path);
                Gravship gravship = null;
                RBUTravellingCrew crew = null;
                Scribe_Deep.Look(ref gravship, "gravship");
                Scribe_Deep.Look(ref crew, "crew");
                Scribe.loader.FinalizeLoading();
                if (crew != null && crew.Pawns.Count > 0) RBUTravellingCrew.Current = crew;
                if (gravship != null)
                    RBULog.Message("[RBU] Loaded Gravship transfer: " + path +
                                   (crew != null ? " (" + crew.Pawns.Count + " live crew)" : ""));
                return gravship;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not load Gravship transfer: " + ex);
                Scribe.ForceStop();
                return null;
            }
        }

        public static void Delete(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return;
            try
            {
                string path = PathFor(universeId);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not delete Gravship transfer: " + ex.Message);
            }
        }
    }
}
