using System;
using System.Collections.Generic;
using System.IO;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Profile;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Cross-planet travel controller (docs 3.5, section 4).
    ///
    /// Two paths:
    ///  (A) destination save exists -> SaveGame(source) -> write manifest/marker
    ///      -> LoadGame(destination). Reliable path.
    ///  (B) brand-new planet -> seedString injected through RBUWorldGenContext,
    ///      a fresh Game is built and saved. EXPERIMENTAL: needs in-game validation.
    ///
    /// All data crossing the scene reload is either a disk file or a POCO in
    /// TravelBridge. Never pass live Pawn/Map/World references.
    /// </summary>
    public static class UniverseTravelController
    {
        public static string SaveNameForPlanet(string planetId)
        {
            return "RBU_" + (planetId ?? "UNKNOWN");
        }

        public static bool DestinationSaveExists(string planetId)
        {
            string saveName = SaveNameForPlanet(planetId);
            try
            {
                return File.Exists(GenFilePaths.FilePathForSavedGame(saveName));
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not check destination save: " + ex.Message);
                return false;
            }
        }

        /// <summary>Capture everything worth carrying from the current map into a POCO manifest.</summary>
        public static MigrationManifest CaptureManifest(GameComponent_UniverseAnchor anchor, string toSystemId,
            string toPlanetId, int toMoonIndex = -1)
        {
            if (anchor == null || Current.Game == null || Find.CurrentMap == null) return null;
            Map map = Find.CurrentMap;

            MigrationManifest manifest = new MigrationManifest
            {
                UniverseId = anchor.UniverseId,
                FromPlanetId = anchor.ActivePlanetId,
                ToPlanetId = toPlanetId,
                FromSystemId = anchor.SystemId,
                ToSystemId = toSystemId,
                FromMoonIndex = anchor.ActiveMoonIndex,
                ToMoonIndex = toMoonIndex,
                SourceSaveName = SaveNameForPlanet(anchor.ActivePlanetId),
                TargetSaveName = SaveNameForPlanet(toPlanetId),
                CreatedTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0L,
                CreatedUtc = DateTime.UtcNow.ToString("o")
            };

            // Colonists on the current map. Guids are the stable cross-file faction ids.
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                manifest.Pawns.Add(CapturePawn(pawn));
            }

            // Loose, player-owned items on the ground (gravship contents after landing
            // are ordinary map things; this is the soft-reference portable subset).
            foreach (Thing thing in map.listerThings.AllThings)
            {
                if (thing == null || thing.def == null) continue;
                if (thing is Pawn) continue;
                if (thing.Faction != Faction.OfPlayer) continue;
                if (thing.def.category != ThingCategory.Item) continue;
                manifest.Items.Add(CaptureThing(thing));
            }

            RBULog.Message("Captured migration manifest: " + manifest.Pawns.Count + " pawns, " +
                           manifest.Items.Count + " items.");
            return manifest;
        }

        private static MigratedThing CaptureThing(Thing thing)
        {
            return new MigratedThing
            {
                DefName = thing.def.defName,
                StuffDefName = thing.Stuff != null ? thing.Stuff.defName : string.Empty,
                StackCount = thing.stackCount,
                HitPoints = thing.HitPoints,
                Quality = DescribeQuality(thing),
                Rot = thing.Rotation.AsInt
            };
        }

        private static string DescribeQuality(Thing thing)
        {
            QualityCategory cat;
            if (thing.TryGetQuality(out cat)) return cat.ToString();
            return string.Empty;
        }

        private static MigratedPawn CapturePawn(Pawn pawn)
        {
            MigratedPawn m = new MigratedPawn
            {
                Guid = pawn.GetUniqueLoadID(),
                KindDefName = pawn.kindDef != null ? pawn.kindDef.defName : string.Empty,
                FactionGuid = FactionGuidRegistry.TryGetGuid(pawn.Faction, out string fg) ? fg : string.Empty,
                Gender = pawn.gender.ToString(),
                AgeBiologicalYears = pawn.ageTracker != null ? pawn.ageTracker.AgeBiologicalYearsFloat : 0f,
                XenotypeDefName = pawn.genes != null && pawn.genes.Xenotype != null ? pawn.genes.Xenotype.defName : string.Empty
            };
            NameTriple nameTriple = pawn.Name as NameTriple;
            if (nameTriple != null)
            {
                m.FirstName = nameTriple.First ?? string.Empty;
                m.NickName = nameTriple.Nick ?? string.Empty;
                m.LastName = nameTriple.Last ?? string.Empty;
            }
            else if (pawn.Name != null)
            {
                m.NickName = pawn.Name.ToStringShort ?? string.Empty;
            }

            if (pawn.skills != null)
            {
                foreach (SkillRecord skill in pawn.skills.skills)
                {
                    if (skill == null || skill.def == null) continue;
                    m.Skills.Add(new MigratedSkill
                    {
                        DefName = skill.def.defName,
                        Level = skill.Level,
                        Passion = skill.passion.ToString()
                    });
                }
            }
            if (pawn.story != null && pawn.story.traits != null)
            {
                foreach (Trait trait in pawn.story.traits.allTraits)
                {
                    if (trait == null || trait.def == null) continue;
                    m.Traits.Add(new MigratedTrait { DefName = trait.def.defName, Degree = trait.Degree });
                }
            }
            if (pawn.health != null && pawn.health.hediffSet != null)
            {
                foreach (Hediff h in pawn.health.hediffSet.hediffs)
                {
                    if (h == null || h.def == null) continue;
                    m.Hediffs.Add(new MigratedHediff { DefName = h.def.defName, Severity = h.Severity });
                }
            }
            if (pawn.inventory != null && pawn.inventory.innerContainer != null)
            {
                foreach (Thing t in pawn.inventory.innerContainer)
                {
                    m.Inventory.Add(CaptureThing(t));
                }
            }
            return m;
        }

        /// <summary>
        /// Begin a trip to an existing destination save. Reliable path.
        /// Returns false when preconditions fail (no anchor / no manifest).
        /// </summary>
        public static bool TravelToExisting(GameComponent_UniverseAnchor anchor, string toSystemId, string toPlanetId,
            int systemX = 0, int systemY = 0, int planetIndex = 0, int moonIndex = -1)
        {
            if (anchor == null || !DestinationSaveExists(toPlanetId))
            {
                RBULog.Warning("Cannot travel: anchor missing or destination save does not exist for " + toPlanetId);
                return false;
            }

            MigrationManifest manifest = CaptureManifest(anchor, toSystemId, toPlanetId, moonIndex);
            if (manifest == null) return false;

            TravelBridge.Reset();
            TravelBridge.Pending = manifest;
            TravelBridge.Migrating = true;
            TravelBridge.PendingSystemX = systemX;
            TravelBridge.PendingSystemY = systemY;
            TravelBridge.PendingPlanetIndex = planetIndex;
            TravelBridge.PendingMoonIndex = moonIndex;
            TravelBridge.PendingMoonId = moonIndex >= 0 ? toPlanetId : null;

            if (!TravelBridge.WriteManifest(manifest))
            {
                RBULog.Error("Failed to write migration manifest; aborting travel.");
                TravelBridge.Reset();
                return false;
            }

            // Save source first (external files are written by the SaveGame patch),
            // then mark and load destination. The disk marker survives a crash.
            anchor.BeforeSave();
            GameDataSaveLoader.SaveGame(manifest.SourceSaveName);
            TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "loaded-source-saved");

            RBULog.Message("RBU travel: loading destination save " + manifest.TargetSaveName);
            GameDataSaveLoader.LoadGame(manifest.TargetSaveName);
            return true;
        }

        /// <summary>
        /// EXPERIMENTAL path: generate a brand-new world for a never-visited planet.
        /// Uses the documented QueueLongEvent overload with levelToLoad="Play" so the
        /// Play scene is reloaded, and injects the derived seed before generation.
        /// Requires in-game validation; the disk marker records each stage.
        /// </summary>
        public static bool TravelToNewPlanet(GameComponent_UniverseAnchor anchor, string toSystemId, string toPlanetId, PlanetProfile profile)
        {
            if (anchor == null || profile == null)
            {
                RBULog.Warning("Cannot generate new planet: missing anchor or profile.");
                return false;
            }

            MigrationManifest manifest = CaptureManifest(anchor, toSystemId, toPlanetId);
            if (manifest == null) return false;

            TravelBridge.Reset();
            TravelBridge.Pending = manifest;
            TravelBridge.Migrating = true;
            TravelBridge.PendingSeedString = profile.SeedString;
            TravelBridge.PendingSystemX = profile.SystemX;
            TravelBridge.PendingSystemY = profile.SystemY;
            TravelBridge.PendingPlanetIndex = profile.Index;

            if (!TravelBridge.WriteManifest(manifest))
            {
                RBULog.Error("Failed to write migration manifest; aborting generation.");
                TravelBridge.Reset();
                return false;
            }

            anchor.BeforeSave();
            GameDataSaveLoader.SaveGame(manifest.SourceSaveName);
            TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "source-saved-before-generate");

            // Configure generation context while still in the old scene. The seed is
            // consumed by Patch_GenerateWorldSeed during the new-scene generation.
            RBUWorldGenContext.Begin(profile);
            GameComponent_UniverseAnchor.PendingNewPlanetId = toPlanetId;
            GameComponent_UniverseAnchor.PendingNewSystemId = toSystemId;

            RBULog.Message("RBU travel: generating new planet " + toPlanetId + " with seed " + profile.SeedString);

            // Mirror GameDataSaveLoader.LoadGame's PreLoadAct: rebuild Current.Game
            // with a fresh GameInitData so Root_Play.Start takes the InitNewGame()
            // branch (Current.Game != null) instead of SetupForQuickTestPlay, which
            // would overwrite the seed with a random one (Root_Play.cs:35-47).
            // The four-arg overload with levelToLoad="Play" triggers the scene reload.
            LongEventHandler.QueueLongEvent(
                delegate
                {
                    try
                    {
                        MemoryUtility.ClearAllMapsAndWorld();
                        Current.Game = new Game
                        {
                            InitData = new GameInitData { gameToLoad = null }
                        };
                        Current.Game.Scenario = ScenarioDefOf.Crashlanded.scenario;
                        Find.Scenario.PreConfigure();
                        Current.Game.storyteller = new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
                        // GenerateWorld is invoked by InitNewGame's world setup; the
                        // GenerateWorld prefix reads RBUWorldGenContext for the seed.
                        Current.Game.World = WorldGenerator.GenerateWorld(
                            profile.PlanetCoverage,
                            profile.SeedString,
                            OverallRainfall.Normal,
                            OverallTemperature.Normal,
                            OverallPopulation.Normal,
                            LandmarkDensity.Normal);
                        Find.GameInitData.ChooseRandomStartingTile();
                        Find.GameInitData.mapSize = 250;
                        Find.Scenario.PostIdeoChosen();
                        TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "world-generated");
                    }
                    catch (Exception ex)
                    {
                        RBULog.Error("Pre-generation setup failed: " + ex.Message);
                        TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "generation-failed");
                    }
                },
                "Play",
                "GeneratingMap",
                true,
                delegate (Exception ex)
                {
                    RBULog.Error("New planet generation failed: " + (ex == null ? "unknown" : ex.Message));
                    TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "generation-failed");
                    RBUWorldGenContext.Reset();
                });
            return true;
        }

        /// <summary>
        /// v3.8: generate and travel to a never-visited moon. Same reliable
        /// scene-reload sequence as planet generation, but the world context is
        /// fed a MoonProfile so the surface uses moon radius/subdivisions and
        /// the injector builds only one atmosphere/vacuum shell.
        /// </summary>
        public static bool TravelToNewMoon(GameComponent_UniverseAnchor anchor, string toSystemId,
            string toMoonId, MoonProfile profile)
        {
            if (anchor == null || profile == null)
            {
                RBULog.Warning("Cannot generate new moon: missing anchor or profile.");
                return false;
            }

            MigrationManifest manifest = CaptureManifest(anchor, toSystemId, toMoonId, profile.Index);
            if (manifest == null) return false;

            TravelBridge.Reset();
            TravelBridge.Pending = manifest;
            TravelBridge.Migrating = true;
            TravelBridge.PendingSeedString = profile.SeedString;
            TravelBridge.PendingSystemX = profile.SystemX;
            TravelBridge.PendingSystemY = profile.SystemY;
            TravelBridge.PendingPlanetIndex = profile.Index;
            TravelBridge.PendingMoonIndex = profile.Index;
            TravelBridge.PendingMoonId = toMoonId;
            TravelBridge.PendingMoonProfile = profile;

            if (!TravelBridge.WriteManifest(manifest))
            {
                RBULog.Error("Failed to write migration manifest; aborting moon generation.");
                TravelBridge.Reset();
                return false;
            }

            anchor.BeforeSave();
            GameDataSaveLoader.SaveGame(manifest.SourceSaveName);
            TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "source-saved-before-generate-moon");

            RBUWorldGenContext.Begin(profile);
            GameComponent_UniverseAnchor.PendingNewMoonId = toMoonId;
            GameComponent_UniverseAnchor.PendingNewMoonIndex = profile.Index;
            GameComponent_UniverseAnchor.PendingNewSystemId = toSystemId;

            RBULog.Message("RBU travel: generating moon " + toMoonId + " with seed " + profile.SeedString);

            LongEventHandler.QueueLongEvent(
                delegate
                {
                    try
                    {
                        MemoryUtility.ClearAllMapsAndWorld();
                        Current.Game = new Game
                        {
                            InitData = new GameInitData { gameToLoad = null }
                        };
                        Current.Game.Scenario = ScenarioDefOf.Crashlanded.scenario;
                        Find.Scenario.PreConfigure();
                        Current.Game.storyteller = new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
                        Current.Game.World = WorldGenerator.GenerateWorld(
                            1f,
                            profile.SeedString,
                            OverallRainfall.Normal,
                            OverallTemperature.Normal,
                            OverallPopulation.Normal,
                            LandmarkDensity.Normal);
                        Find.GameInitData.ChooseRandomStartingTile();
                        Find.GameInitData.mapSize = 250;
                        Find.Scenario.PostIdeoChosen();
                        TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "moon-world-generated");
                    }
                    catch (Exception ex)
                    {
                        RBULog.Error("Pre-generation setup failed for moon: " + ex.Message);
                        TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "generation-failed");
                    }
                },
                "Play",
                "GeneratingMap",
                true,
                delegate (Exception ex)
                {
                    RBULog.Error("New moon generation failed: " + (ex == null ? "unknown" : ex.Message));
                    TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "generation-failed");
                    RBUWorldGenContext.Reset();
                });
            return true;
        }

        /// <summary>
        /// Restore a pending manifest on the destination map. Called from the
        /// anchor's StartedNewGame/LoadedGame after the scene reload.
        /// </summary>
        public static void RestorePending(GameComponent_UniverseAnchor anchor)
        {
            MigrationManifest manifest = TravelBridge.Pending;
            if (manifest == null || anchor == null) return;
            if (!string.Equals(manifest.ToPlanetId, anchor.ActivePlanetId, StringComparison.Ordinal))
            {
                RBULog.Warning("Pending manifest target " + manifest.ToPlanetId +
                               " does not match active planet " + anchor.ActivePlanetId + "; skipping restore.");
                return;
            }
            Map map = Find.CurrentMap;
            if (map == null)
            {
                RBULog.Warning("No current map when restoring migration; will not retry automatically.");
                return;
            }

            int spawned = 0;
            foreach (MigratedThing t in manifest.Items)
            {
                SpawnMigratedThing(t, map);
                spawned++;
            }
            foreach (MigratedPawn p in manifest.Pawns)
            {
                SpawnMigratedPawn(p, map);
                spawned++;
            }

            RBULog.Message("RBU travel: restored " + spawned + " entities on " + anchor.ActivePlanetId);
            TravelBridge.ClearMarker(manifest.UniverseId);
            TravelBridge.Reset();
        }

        private static IntVec3 SafeDropSpot(Map map)
        {
            IntVec3 spot;
            if (DropCellFinder.FindSafeLandingSpot(out spot, Faction.OfPlayer, map)) return spot;
            return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
        }

        private static Thing MakeMigratedThing(MigratedThing t)
        {
            if (t == null) return null;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(t.DefName);
            if (def == null) return null;
            Thing thing = ThingMaker.MakeThing(def, string.IsNullOrEmpty(t.StuffDefName)
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail(t.StuffDefName));
            if (thing == null) return null;
            if (t.StackCount > 0) thing.stackCount = t.StackCount;
            if (t.HitPoints > 0) thing.HitPoints = Math.Min(t.HitPoints, thing.def.BaseMaxHitPoints);
            QualityCategory qc;
            if (!string.IsNullOrEmpty(t.Quality) && Enum.TryParse(t.Quality, out qc) && thing.TryGetQuality(out QualityCategory existing))
            {
                CompQuality comp = thing.TryGetComp<CompQuality>();
                if (comp != null) comp.SetQuality(qc, ArtGenerationContext.Outsider);
            }
            return thing;
        }

        private static void SpawnMigratedThing(MigratedThing t, Map map)
        {
            Thing thing = MakeMigratedThing(t);
            if (thing == null) return;
            IntVec3 spot = SafeDropSpot(map);
            GenSpawn.Spawn(thing, spot, map, new Rot4(t.Rot));
        }

        private static void SpawnMigratedPawn(MigratedPawn p, Map map)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(p.KindDefName);
            if (kind == null) kind = PawnKindDefOf.Colonist;
            Pawn pawn = PawnGenerator.GeneratePawn(kind, Faction.OfPlayer);
            if (pawn == null) return;

            if (!string.IsNullOrEmpty(p.FirstName) || !string.IsNullOrEmpty(p.LastName))
            {
                pawn.Name = new NameTriple(p.FirstName, string.IsNullOrEmpty(p.NickName) ? p.FirstName : p.NickName, p.LastName);
            }
            if (Enum.TryParse(p.Gender, out Gender g)) pawn.gender = g;
            if (p.AgeBiologicalYears > 0f && pawn.ageTracker != null)
            {
                pawn.ageTracker.AgeBiologicalTicks = (long)(p.AgeBiologicalYears * 3600000f);
            }

            if (pawn.skills != null)
            {
                foreach (MigratedSkill s in p.Skills)
                {
                    SkillDef sd = DefDatabase<SkillDef>.GetNamedSilentFail(s.DefName);
                    if (sd == null) continue;
                    SkillRecord rec = pawn.skills.GetSkill(sd);
                    if (rec == null) continue;
                    rec.Level = s.Level;
                    if (Enum.TryParse(s.Passion, out Passion passion)) rec.passion = passion;
                }
            }
            if (pawn.story != null && pawn.story.traits != null)
            {
                foreach (MigratedTrait tr in p.Traits)
                {
                    TraitDef td = DefDatabase<TraitDef>.GetNamedSilentFail(tr.DefName);
                    if (td != null) pawn.story.traits.GainTrait(new Trait(td, tr.Degree));
                }
            }
            if (pawn.health != null)
            {
                foreach (MigratedHediff h in p.Hediffs)
                {
                    HediffDef hd = DefDatabase<HediffDef>.GetNamedSilentFail(h.DefName);
                    if (hd == null) continue;
                    Hediff hediff = HediffMaker.MakeHediff(hd, pawn);
                    if (hediff == null) continue;
                    if (h.Severity > 0f) hediff.Severity = h.Severity;
                    pawn.health.AddHediff(hediff);
                }
            }
            if (pawn.inventory != null && pawn.inventory.innerContainer != null)
            {
                foreach (MigratedThing item in p.Inventory)
                {
                    Thing thing = MakeMigratedThing(item);
                    if (thing != null) pawn.inventory.innerContainer.TryAdd(thing);
                }
            }

            IntVec3 spot = SafeDropSpot(map);
            GenSpawn.Spawn(pawn, spot, map);
        }
    }
}
