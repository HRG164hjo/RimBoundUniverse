using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUFaction
{
    /// <summary>
    /// v7.7: universe-wide faction identity.
    ///
    /// The first time a universe runs, every faction instance is written into
    /// the universe file: def + stable guid, instance name, colour and primary
    /// ideoligion (the ideo itself lives in Factions/&lt;guid&gt;.ideo). Every
    /// later world rebuilds its own Faction objects but replays this identity
    /// on top, so "the same" factions exist on every planet.
    ///
    /// Per-world state is deliberately NOT shared:
    ///   * local factions get a fresh leader from vanilla world generation,
    ///   * every non-leader world pawn is discarded,
    ///   * quests that involve a non-player faction are ended.
    /// Global factions (WNA) additionally keep the same leader identity.
    /// </summary>
    public static class FactionUniverseRegistry
    {
        private static bool applying;
        /// <summary>v7.7: the Game whose new colony already replayed the roster
        /// (applied at Scenario.PreMapGenerate, before the map is generated).</summary>
        private static Game appliedGame;

        public static bool Applying { get { return applying; } }

        public static bool AppliedFor(Game game)
        {
            return game != null && appliedGame == game;
        }

        /// <summary>
        /// Apply before a normal new colony's map is generated, so starting
        /// pawns are created with the universe's ideo and the scenario's
        /// starting research is added on top of the restored tree.
        /// </summary>
        public static void BeginNewGameApplication(UniverseDocument doc)
        {
            if (doc == null || !HasRecords(doc) || Current.Game == null) return;
            if (appliedGame == Current.Game) return;
            Apply(doc);
            appliedGame = Current.Game;
        }

        public static bool HasRecords(UniverseDocument doc)
        {
            return doc != null && doc.FactionRecords.Count > 0;
        }

        /// <summary>Capture once for a legacy universe that predates the registry.</summary>
        public static void CaptureIfEmpty(UniverseDocument doc)
        {
            if (doc == null || HasRecords(doc)) return;
            Capture(doc);
        }

        /// <summary>Apply the stored roster to a newly generated world.</summary>
        public static void Apply(UniverseDocument doc)
        {
            if (doc == null || !HasRecords(doc)) return;
            if (Current.Game == null || Find.FactionManager == null) return;

            applying = true;
            try
            {
                FactionGuidRegistry.Rebuild(doc);

                if (doc.IdeologyLocked && Find.IdeoManager != null)
                    Find.IdeoManager.classicMode = doc.ClassicIdeology;

                for (int i = 0; i < doc.FactionRecords.Count; i++)
                {
                    UniverseFactionRecord record = doc.FactionRecords[i];
                    if (record == null || string.IsNullOrEmpty(record.Guid)) continue;
                    Faction faction;
                    if (!FactionGuidRegistry.TryGetFaction(record.Guid, out faction) || faction == null) continue;
                    if (faction.def == null || faction.temporary) continue;

                    if (!string.IsNullOrEmpty(record.Name)) faction.Name = record.Name;
                    if (record.ColorFromSpectrum > -900f) faction.colorFromSpectrum = record.ColorFromSpectrum;

                    ApplyIdeo(doc, faction, record);
                    if (record.GlobalScope) ApplyGlobalLeader(faction, record);
                }

                FinalizePlayerIdeo();
                ClearNonLeaderWorldPawns();
                ApplyPlayerContinuity(doc);
                EndForeignFactionQuests();
                LockIdeologyMode(doc);
            }
            finally
            {
                applying = false;
            }

            RBULog.Message("[RBU] Applied universe faction registry: " + doc.FactionRecords.Count +
                           " record(s), " + (doc.ClassicIdeology ? "classic ideology" : "ideology enabled") + ".");
        }

        // ------------------------------------------------------------------ capture

        public static void Capture(UniverseDocument doc)
        {
            if (doc == null || Current.Game == null || Find.FactionManager == null) return;

            // Bind to the recorded slots first; otherwise "nth instance of this
            // def" would change identity as soon as a planet skips one.
            FactionGuidRegistry.Rebuild(doc);
            Dictionary<string, UniverseFactionRecord> byGuid =
                new Dictionary<string, UniverseFactionRecord>(StringComparer.Ordinal);
            for (int i = 0; i < doc.FactionRecords.Count; i++)
            {
                UniverseFactionRecord existing = doc.FactionRecords[i];
                if (existing != null && !string.IsNullOrEmpty(existing.Guid))
                    byGuid[existing.Guid] = existing;
            }

            List<Faction> factions = new List<Faction>(Find.FactionManager.AllFactionsListForReading);
            factions.Sort((a, b) => a.loadID.CompareTo(b.loadID));

            for (int i = 0; i < factions.Count; i++)
            {
                Faction faction = factions[i];
                if (faction == null || faction.def == null || faction.temporary) continue;
                string defName = faction.def.defName ?? string.Empty;
                bool global = IsGlobalFaction(defName);
                if (faction.Hidden && !global && !faction.IsPlayer) continue;

                string guid;
                if (!FactionGuidRegistry.TryGetGuid(faction, out guid) || string.IsNullOrEmpty(guid)) continue;

                UniverseFactionRecord record;
                if (!byGuid.TryGetValue(guid, out record) || record == null)
                {
                    record = new UniverseFactionRecord { Guid = guid };
                    byGuid[guid] = record;
                    doc.FactionRecords.Add(record);
                }

                record.DefName = defName;
                record.SlotIndex = FactionGuidRegistry.SlotOf(faction);
                record.Name = faction.HasName ? faction.Name : null;
                record.ColorFromSpectrum = faction.colorFromSpectrum;
                record.GlobalScope = global;
                record.PlayerFaction = faction.IsPlayer;
                if (faction.IsPlayer) doc.PlayerFactionGuid = guid;

                CaptureIdeo(doc, faction, record);
                if (global) CaptureLeader(faction, record);

                // An existing universe's def list is authoritative (it may
                // deliberately exclude a def). Only a legacy universe without
                // any roster learns its defs from this first capture.
                if (doc.FactionDefNames.Count == 0 && !string.IsNullOrEmpty(defName) &&
                    !doc.FactionDefNames.Contains(defName))
                    doc.FactionDefNames.Add(defName);
            }

            CapturePlayerContinuity(doc);
            LockIdeologyMode(doc);
        }

        private static void CaptureIdeo(UniverseDocument doc, Faction faction, UniverseFactionRecord record)
        {
            Ideo ideo = faction.ideos != null ? faction.ideos.PrimaryIdeo : null;
            // DLC off: keep any previously captured file reference so turning
            // Ideology back on can still restore it.
            if (!ModsConfig.IdeologyActive || !faction.def.humanlikeFaction) return;
            if (ideo == null) { record.IdeoFile = null; return; }

            string fileName = record.Guid + UniversePaths.IdeoExtension;
            string path = UniversePaths.FactionIdeoFile(doc.Id, fileName);
            // Rewriting every faction's ideo on every save was pure I/O churn:
            // non-player faction ideoligions are set at world generation and
            // don't change in normal play. Keep the player's own ideo current
            // (it can be edited/developed), and write others only when missing.
            bool needsWrite = faction.IsPlayer
                || string.IsNullOrEmpty(record.IdeoFile)
                || !File.Exists(path);
            if (!needsWrite) return;
            if (!UniversePaths.EnsureFactionDirectory(doc.Id)) return;

            string previous = ideo.fileName;
            try
            {
                GameDataSaveLoader.SaveIdeo(ideo, path);
                if (File.Exists(path))
                {
                    record.IdeoFile = fileName;
                }
                else
                {
                    RBULog.Warning("[RBU] Could not save ideo for faction " + faction.def.defName);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Faction ideo capture failed for " + faction.def.defName + ": " + ex.Message);
            }
            finally
            {
                ideo.fileName = previous;
            }
        }

        private static void CaptureLeader(Faction faction, UniverseFactionRecord record)
        {
            FactionLeaderRecord leader = record.Leader;
            leader.Traits.Clear();
            leader.Skills.Clear();
            Pawn pawn = faction.leader;
            if (pawn == null)
            {
                leader.KindDefName = null;
                leader.FirstName = null;
                leader.NickName = null;
                leader.LastName = null;
                return;
            }

            leader.KindDefName = pawn.kindDef != null ? pawn.kindDef.defName : string.Empty;
            NameTriple triple = pawn.Name as NameTriple;
            leader.FirstName = triple != null ? triple.First : pawn.Name.ToStringShort;
            leader.NickName = triple != null ? triple.Nick : string.Empty;
            leader.LastName = triple != null ? triple.Last : string.Empty;
            leader.Gender = (int)pawn.gender;
            leader.AgeBiologicalTicks = pawn.ageTracker != null ? pawn.ageTracker.AgeBiologicalTicks : 0L;

            if (pawn.story != null && pawn.story.traits != null)
                for (int i = 0; i < pawn.story.traits.allTraits.Count; i++)
                {
                    Trait trait = pawn.story.traits.allTraits[i];
                    if (trait != null && trait.def != null)
                        leader.Traits.Add(trait.def.defName + "|" + trait.Degree);
                }
            if (pawn.skills != null)
                foreach (SkillDef skill in DefDatabase<SkillDef>.AllDefsListForReading)
                {
                    SkillRecord skillRecord = pawn.skills.GetSkill(skill);
                    if (skillRecord != null && skillRecord.Level > 0)
                        leader.Skills.Add(skill.defName + "|" + skillRecord.Level);
                }
        }

        private static void CapturePlayerContinuity(UniverseDocument doc)
        {
            doc.FinishedResearch.Clear();
            doc.Techprints.Clear();
            doc.CurrentResearchDef = null;
            doc.CurrentResearchProgress = 0f;
            doc.HistoryStats.Clear();

            ResearchManager research = Find.ResearchManager;
            if (research != null)
            {
                // v7.19: sticky, never downgraded - once an engine was inspected
                // it must stay inspected for the whole universe.
                if (research.gravEngineInspected) doc.GravEngineInspected = true;
                foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                {
                    if (project == null) continue;
                    if (project.IsFinished)
                    {
                        doc.FinishedResearch.Add(project.defName);
                        continue;
                    }
                    int techprints = research.GetTechprints(project);
                    if (techprints > 0)
                        doc.Techprints.Add(new ResearchTechprintRecord { DefName = project.defName, Count = techprints });
                }
                ResearchProjectDef current = research.GetProject();
                if (current != null && !current.IsFinished)
                {
                    doc.CurrentResearchDef = current.defName;
                    doc.CurrentResearchProgress = research.GetProgress(current);
                }
            }

            History history = Current.Game != null ? Current.Game.history : null;
            if (history == null || history.Groups() == null) return;
            List<HistoryAutoRecorderGroup> groups = history.Groups();
            for (int i = 0; i < groups.Count; i++)
            {
                HistoryAutoRecorderGroup group = groups[i];
                if (group == null || group.def == null || group.recorders == null) continue;
                for (int j = 0; j < group.recorders.Count; j++)
                {
                    HistoryAutoRecorder recorder = group.recorders[j];
                    if (recorder == null || recorder.def == null || recorder.records == null || recorder.records.Count == 0)
                        continue;
                    doc.HistoryStats.Add(new HistoryStatRecord
                    {
                        GroupDefName = group.def.defName,
                        RecorderDefName = recorder.def.defName,
                        Data = HistoryStatRecord.Encode(recorder.records)
                    });
                }
            }
        }

        // ------------------------------------------------------------------- apply

        private static void ApplyIdeo(UniverseDocument doc, Faction faction, UniverseFactionRecord record)
        {
            if (string.IsNullOrEmpty(record.IdeoFile)) return;
            if (!ModsConfig.IdeologyActive) return;

            string path = UniversePaths.FactionIdeoFile(doc.Id, record.IdeoFile);
            if (!File.Exists(path)) return;

            Ideo ideo;
            if (!GameDataSaveLoader.TryLoadIdeo(path, out ideo) || ideo == null) return;
            if (Find.IdeoManager == null) return;

            if (ideo.id < 0) ideo.id = Find.UniqueIDsManager.GetNextIdeoID();
            if (faction.ideos == null) faction.ideos = new FactionIdeosTracker(faction);
            if (faction.ideos.PrimaryIdeo == ideo) return;

            Find.IdeoManager.Add(ideo);
            faction.ideos.SetPrimary(ideo);
            ideo.primaryFactionColor = faction.Color;
            ideo.classicMode = doc.ClassicIdeology;
            if (faction.IsPlayer) ideo.initialPlayerIdeo = true;
            // The leader was generated before the ideo was replayed; move it
            // onto the universe's ideoligion as well.
            if (faction.leader != null && faction.leader.ideo != null)
                faction.leader.ideo.SetIdeo(ideo);
        }

        private static void FinalizePlayerIdeo()
        {
            if (Find.IdeoManager == null) return;
            // v7.9: Faction.OfPlayer can be null while a destination game is
            // being built (no player faction exists until the first colony or
            // until the roster is applied). Never dereference it unguarded.
            if (Faction.OfPlayer == null) return;
            Ideo selected = Faction.OfPlayer.ideos != null ? Faction.OfPlayer.ideos.PrimaryIdeo : null;
            if (selected == null) return;

            List<Ideo> all = Find.IdeoManager.IdeosListForReading;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != selected) all[i].initialPlayerIdeo = false;
            selected.initialPlayerIdeo = true;

            // A normal new colony already spawned its starting pawns; put the
            // player faction's restored ideo on them as well.
            List<Pawn> playerPawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            for (int i = 0; i < playerPawns.Count; i++)
            {
                Pawn pawn = playerPawns[i];
                if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                if (pawn.ideo != null && pawn.Ideo != selected) pawn.ideo.SetIdeo(selected);
            }
            Find.IdeoManager.RemoveUnusedStartingIdeos();
        }

        private static void ApplyGlobalLeader(Faction faction, UniverseFactionRecord record)
        {
            FactionLeaderRecord stored = record.Leader;
            if (stored == null || !stored.HasIdentity) return;
            if (faction.IsPlayer || !faction.def.humanlikeFaction) return;

            try
            {
                // World generation already produced a valid leader. Reusing it
                // keeps any role/precept assignment intact; only the identity
                // (name, gender, age, traits, skills) is overwritten.
                Pawn leader = faction.leader;
                if (leader == null) faction.TryGenerateNewLeader();
                leader = faction.leader;
                if (leader == null && !string.IsNullOrEmpty(stored.KindDefName))
                {
                    PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(stored.KindDefName);
                    if (kind != null)
                    {
                        PawnGenerationRequest request = new PawnGenerationRequest(
                            kind, faction, PawnGenerationContext.NonPlayer, null, true);
                        leader = PawnGenerator.GeneratePawn(request);
                        faction.leader = leader;
                    }
                }
                if (leader == null)
                {
                    RBULog.Warning("[RBU] Could not generate a leader for global faction " +
                                   faction.def.defName + "; keeping vanilla state.");
                    return;
                }

                ApplyLeaderIdentity(leader, stored);
                if (!Find.WorldPawns.Contains(leader))
                    Find.WorldPawns.PassToWorld(leader, PawnDiscardDecideMode.KeepForever);
                faction.leader = leader;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Global leader restore failed for " + faction.def.defName + ": " + ex.Message);
            }
        }

        private static void ApplyLeaderIdentity(Pawn pawn, FactionLeaderRecord stored)
        {
            if (string.IsNullOrEmpty(stored.FirstName)) stored.FirstName = "Leader";

            string nick = stored.NickName ?? string.Empty;
            string last = stored.LastName ?? string.Empty;
            pawn.Name = new NameTriple(stored.FirstName, nick, last);

            if (stored.Gender == (int)Gender.Male || stored.Gender == (int)Gender.Female)
                pawn.gender = (Gender)stored.Gender;

            if (pawn.ageTracker != null && stored.AgeBiologicalTicks > 0)
            {
                long min = 18L * 3600000L;
                pawn.ageTracker.AgeBiologicalTicks = Math.Max(min, stored.AgeBiologicalTicks);
            }

            if (pawn.story != null && pawn.story.traits != null)
            {
                pawn.story.traits.allTraits.Clear();
                for (int i = 0; i < stored.Traits.Count; i++)
                {
                    string[] parts = stored.Traits[i].Split('|');
                    TraitDef def = DefDatabase<TraitDef>.GetNamedSilentFail(parts[0]);
                    if (def == null) continue;
                    int degree;
                    if (parts.Length < 2 || !int.TryParse(parts[1], out degree)) degree = 0;
                    try { pawn.story.traits.GainTrait(new Trait(def, degree), true); }
                    catch (Exception) { /* incompatible trait in this def set */ }
                }
            }

            if (pawn.skills != null)
                for (int i = 0; i < stored.Skills.Count; i++)
                {
                    string[] parts = stored.Skills[i].Split('|');
                    SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(parts[0]);
                    int level;
                    if (def == null || parts.Length < 2 || !int.TryParse(parts[1], out level)) continue;
                    SkillRecord record = pawn.skills.GetSkill(def);
                    if (record != null) record.Level = level;
                }
        }

        private static void ApplyPlayerContinuity(UniverseDocument doc)
        {
            ResearchManager research = Find.ResearchManager;
            if (research != null)
            {
                // v7.19: the destination Game is built from scratch, so
                // ResearchManager.gravEngineInspected starts false there and
                // every engine asked to be inspected again after each jump.
                if (doc.GravEngineInspected && !research.gravEngineInspected)
                    research.gravEngineInspected = true;

                for (int i = 0; i < doc.Techprints.Count; i++)
                {
                    ResearchTechprintRecord store = doc.Techprints[i];
                    if (store == null) continue;
                    ResearchProjectDef def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(store.DefName);
                    if (def == null) continue;
                    int delta = store.Count - research.GetTechprints(def);
                    if (delta > 0) research.AddTechprints(def, delta);
                }

                for (int i = 0; i < doc.FinishedResearch.Count; i++)
                {
                    ResearchProjectDef def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(doc.FinishedResearch[i]);
                    if (def == null || def.IsFinished) continue;
                    try { research.FinishProject(def, false, null, false); }
                    catch (Exception ex)
                    {
                        RBULog.Warning("[RBU] Could not restore finished research " + def.defName + ": " + ex.Message);
                    }
                }

                if (!string.IsNullOrEmpty(doc.CurrentResearchDef))
                {
                    ResearchProjectDef current = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(doc.CurrentResearchDef);
                    if (current != null && !current.IsFinished)
                    {
                        research.SetCurrentProject(current);
                        if (doc.CurrentResearchProgress > 0f && current.Cost > 0f)
                            research.AddProgress(current, Math.Min(doc.CurrentResearchProgress, current.Cost - 1f));
                    }
                }
            }

            History history = Current.Game != null ? Current.Game.history : null;
            if (history == null || history.Groups() == null || doc.HistoryStats.Count == 0) return;

            Dictionary<string, HistoryStatRecord> byKey =
                new Dictionary<string, HistoryStatRecord>(StringComparer.Ordinal);
            for (int i = 0; i < doc.HistoryStats.Count; i++)
            {
                HistoryStatRecord record = doc.HistoryStats[i];
                if (record == null) continue;
                byKey[record.GroupDefName + "|" + record.RecorderDefName] = record;
            }

            List<HistoryAutoRecorderGroup> groups = history.Groups();
            for (int i = 0; i < groups.Count; i++)
            {
                HistoryAutoRecorderGroup group = groups[i];
                if (group == null || group.def == null || group.recorders == null) continue;
                for (int j = 0; j < group.recorders.Count; j++)
                {
                    HistoryAutoRecorder recorder = group.recorders[j];
                    if (recorder == null || recorder.def == null) continue;
                    HistoryStatRecord record;
                    if (!byKey.TryGetValue(group.def.defName + "|" + recorder.def.defName, out record)) continue;
                    List<float> values = record.Decode();
                    if (values.Count == 0) continue;
                    recorder.records.Clear();
                    recorder.records.AddRange(values);
                }
            }
        }

        private static void LockIdeologyMode(UniverseDocument doc)
        {
            if (Find.IdeoManager == null) return;
            if (!doc.IdeologyLocked)
            {
                // First world of the universe decides the mode; it is frozen
                // from then on (see the audit note in RBUWorldLocks).
                doc.IdeologyLocked = true;
                doc.ClassicIdeology = !ModsConfig.IdeologyActive || Find.IdeoManager.classicMode;
            }
            Find.IdeoManager.classicMode = doc.ClassicIdeology;
            if (!doc.ClassicIdeology) return;

            List<Ideo> ideos = Find.IdeoManager.IdeosListForReading;
            for (int i = 0; i < ideos.Count; i++)
                if (ideos[i] != null) ideos[i].classicMode = true;
        }

        // -------------------------------------------------------- per-world cleanup

        private static void ClearNonLeaderWorldPawns()
        {
            if (Find.WorldPawns == null) return;
            HashSet<Pawn> keep = new HashSet<Pawn>();
            if (Find.FactionManager != null)
                foreach (Faction faction in Find.FactionManager.AllFactionsListForReading)
                    if (faction != null && faction.leader != null) keep.Add(faction.leader);

            List<Pawn> pawns = new List<Pawn>(Find.WorldPawns.AllPawnsAliveOrDead);
            int discarded = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (pawn == null || keep.Contains(pawn)) continue;
                if (pawn.Faction != null && pawn.Faction.IsPlayer) continue;
                try
                {
                    Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
                    discarded++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not discard world pawn " + pawn + ": " + ex.Message);
                }
            }
            if (discarded > 0)
                RBULog.Message("[RBU] Cleared " + discarded + " non-leader world pawn(s) for the new world.");
        }

        private static void EndForeignFactionQuests()
        {
            QuestManager manager = Find.QuestManager;
            if (manager == null) return;
            List<Quest> quests = new List<Quest>(manager.QuestsListForReading);
            int ended = 0;
            for (int i = 0; i < quests.Count; i++)
            {
                Quest quest = quests[i];
                if (quest == null || quest.Historical) continue;
                if (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted) continue;

                bool foreign = false;
                foreach (Faction faction in quest.InvolvedFactions)
                    if (faction != null && !faction.IsPlayer) { foreign = true; break; }
                if (!foreign) continue;

                try
                {
                    quest.End(QuestEndOutcome.Fail, false, false);
                    ended++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not end faction quest: " + ex.Message);
                }
            }
            if (ended > 0)
                RBULog.Message("[RBU] Ended " + ended + " faction-linked quest(s) for the new world.");
        }

        /// <summary>
        /// v7.7/v7.50: whether a faction is universe-global (one instance shared by
        /// every planet) rather than a per-planet copy.
        ///
        /// Delegates to RBUGlobalFactions, which reads an optional
        /// RBU_GlobalFaction DefModExtension first and falls back to a built-in
        /// list. See that class for why both mechanisms exist.
        /// </summary>
        public static bool IsGlobalFaction(string defName)
        {
            return RBUGlobalFactions.IsGlobal(defName);
        }
    }
}
