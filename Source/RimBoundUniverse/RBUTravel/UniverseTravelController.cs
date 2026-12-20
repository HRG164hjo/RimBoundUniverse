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
        /// <summary>
        /// v7.4: a new planet inherits the player's scenario, storyteller and
        /// map size instead of forcing Crashlanded/Cassandra/Rough/250. Falls
        /// back only when the source game has none (e.g. scripted setup).
        /// </summary>
        private static Scenario DestinationScenario()
        {
            Scenario current = Current.Game != null ? Current.Game.Scenario : null;
            if (current != null)
            {
                // Prefer the shipped ScenarioDef instance (fresh, canonical
                // parts). A heavily customised scenario has no matching def;
                // in that case fall back rather than share a live instance
                // whose ScenParts may reference the discarded game.
                foreach (ScenarioDef def in DefDatabase<ScenarioDef>.AllDefs)
                {
                    if (def != null && def.scenario == current) return def.scenario;
                }
            }
            // v7.9: a player-built scenario has no ScenarioDef to share, so give
            // the destination a fresh copy of its parts instead of falling back
            // to Crashlanded (which changes the destination's rules silently).
            if (current != null && current.AllParts != null)
            {
                try { return current.CopyForEditing(); }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not copy the current scenario; using Crashlanded: " + ex.Message);
                }
            }
            return ScenarioDefOf.Crashlanded.scenario;
        }

        private static Storyteller DestinationStoryteller()
        {
            Storyteller current = Current.Game != null ? Current.Game.storyteller : null;
            if (current != null && current.def != null)
                return new Storyteller(current.def, current.difficultyDef ?? DifficultyDefOf.Rough);
            return new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
        }

        private static int DestinationMapSize()
        {
            // v7.44: same rule as the builder - body size unless classic mode.
            int rbuSize = RBU_MapSizeRules.ResolveCurrentMapSize();
            if (rbuSize > 0) return UnityEngine.Mathf.Clamp(rbuSize, 150, 500);
            GameInitData data = Current.Game != null ? Current.Game.InitData : null;
            int size = data != null ? data.mapSize : 250;
            return UnityEngine.Mathf.Clamp(size, 150, 500);
        }

        /// <summary>v7.0: set by the jump executor so CaptureManifest can attach
        /// the multi-engine drive array to the migration file.</summary>
        public static RBUGravshipSnapshot PendingGravship;

        /// <summary>
        /// v7.5: WorldGenStep_Rivers calls TickManager.TicksAbs while the world is
        /// still being generated. Vanilla InitNewGame sets gameStartAbsTick before
        /// any world gen; a programmatic generation must do the same or every river
        /// step logs "gameStartAbsTick is not set yet". The real value is written
        /// back once the destination world and its starting tile exist.
        /// Summer 06:00, identical to GenTicks.ConfiguredTicksAbsAtGameStart with
        /// no starting tile.
        /// </summary>
        public const int ProvisionalGameStartAbsTick = 300000 * 6 + 2500 * 6;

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

            // v7.10: the manifest pawn list stays as a fallback, but the crew is
            // now carried as live Pawn objects (RBUTravellingPawns). Capture them
            // FIRST: after CapturePawn the same pawns get detached from the map.
            List<Pawn> liveCrew = CollectCrew(map);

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
            HashSet<string> seenPawns = new HashSet<string>(StringComparer.Ordinal);
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                string guid = pawn.GetUniqueLoadID();
                if (!seenPawns.Add(guid)) continue;
                manifest.Pawns.Add(CapturePawn(pawn));
            }
            // At TakeoffEnded the boarded pawns are already inside Gravship and
            // no longer in mapPawns. Capture them before the live Gravship is
            // serialized with its pawn dictionary stripped (ideo refs are
            // cross-save and produce PostLoadInit errors).
            if (Current.Game.Gravship != null)
            {
                foreach (Pawn pawn in Current.Game.Gravship.Pawns)
                {
                    if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                    string guid = pawn.GetUniqueLoadID();
                    if (!seenPawns.Add(guid)) continue;
                    manifest.Pawns.Add(CapturePawn(pawn));
                }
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

            // Structures inside the union of every engine's substructure. Vanilla
            // only extracts the primary engine's ship; RBU must carry the whole
            // multi-core array, so capture each building with a relative offset.
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
            if (engines.Count > 0)
            {
                IntVec3 origin = engines[0].Position;
                HashSet<IntVec3> shipCells = RBUGravEngineSet.ShipCells(engines);
                foreach (IntVec3 cell in shipCells)
                {
                    List<Thing> things = map.thingGrid.ThingsListAt(cell);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Thing thing = things[i];
                        if (thing == null || thing is Pawn || thing.Faction != Faction.OfPlayer) continue;
                        if (thing is Building_GravEngine) continue;
                        if (thing.def.category != ThingCategory.Building) continue;
                        MigratedThing record = CaptureThing(thing);
                        record.OffsetX = cell.x - origin.x;
                        record.OffsetZ = cell.z - origin.z;
                        manifest.Structures.Add(record);
                    }
                }
            }

            manifest.Gravship = PendingGravship;
            RBULog.Message("Captured migration manifest: " + manifest.Pawns.Count + " pawns, " +
                           manifest.Items.Count + " items, " + manifest.Structures.Count + " structures." +
                           (manifest.Gravship == null ? "" : " gravship engines=" + manifest.Gravship.Engines.Count));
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

        /// <summary>v7.10: every player pawn that should ride the jump.</summary>
        internal static List<Pawn> CollectCrew(Map map)
        {
            List<Pawn> crew = new List<Pawn>();
            HashSet<Pawn> seen = new HashSet<Pawn>();
            if (map != null)
            {
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                    if (!seen.Add(pawn)) continue;
                    crew.Add(pawn);
                }
            }
            if (Current.Game != null && Current.Game.Gravship != null)
            {
                foreach (Pawn pawn in Current.Game.Gravship.Pawns)
                {
                    if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                    if (!seen.Add(pawn)) continue;
                    crew.Add(pawn);
                }
            }
            return crew;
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
            // v7.10: park the real Pawn objects in the transfer container, then
            // strip them from the Gravship deep-save (it would store cross-save
            // references). The manifest keeps a fallback copy of their identity.
            RBUTravellingPawns.Capture(Find.CurrentMap, CollectCrew(Find.CurrentMap));
            RBUGravshipTransfer.Save(Current.Game.Gravship, manifest.UniverseId, clearPawns: true);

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
                // v7.10: the crew was already detached; put them back.
                RBUTravellingPawns.Restore(Find.CurrentMap);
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
        /// v7.7: the destination world must use the universe's faction roster,
        /// not the "all required factions" default. The document lives in the
        /// old scene, so copy the def names into a static before the reload.
        /// </summary>
        private static void CacheUniverseFactions(GameComponent_UniverseAnchor anchor, string planetId)
        {
            GameComponent_UniverseAnchor.PendingFactionDefNames.Clear();
            GameComponent_UniverseAnchor.PendingAbsentFactions.Clear();
            if (anchor == null || anchor.Universe == null) return;

            // Same rule as Page_RBUCreateWorld.BuildUniverseFactions: a planet with no
            // RBU_WorldTypeDef is generated with vanilla faction rules. Leaving the name list
            // empty makes TakePendingFactionDefs return null, which hands GenerateWorld its
            // "factions == null" path - the only path where requiredCountAtGameStart is honoured,
            // so Mechanoid and the ancient factions exist. Passing a roster instead replaced that
            // with "one faction per def from RBU's filtered list", and RBU's list drops hidden
            // defs, which is exactly Mechanoid / Ancients / AncientsHostile.
            if (string.IsNullOrEmpty(RBUWorldGenContext.WorldTypeDefName))
            {
                RBULog.Message("[RBU] " + planetId +
                               " has no RBU_WorldTypeDef; destination keeps vanilla faction generation.");
                return;
            }

            List<RBUPlanetFactions.Slot> slots =
                RBUPlanetFactionRoster.SlotsFor(anchor.Universe, null);
            RBUPlanetFactions.Selection selection = RBUPlanetFactionRoster.Resolve(planetId, slots);

            for (int i = 0; i < selection.Present.Count; i++)
            {
                // v7.13: the universe roster still contains the player faction
                // record (it carries the cross-world leader/ideo data). Passing
                // that defName to GenerateWorld makes FactionGenerator create a
                // SECOND PlayerColony faction; ScenPart_PlayerFaction then adds
                // the real one. Two player factions make
                // GoodwillSituationManager.RecalculateAll treat the spare one as
                // an ordinary faction and call GetMaxGoodwill(player) every
                // 1000 ticks -> "Called GetSituations() for faction PlayerColony"
                // + NullReferenceException. The player faction must only ever
                // come from the scenario.
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(selection.Present[i].DefName);
                if (def != null && def.isPlayer) continue;
                GameComponent_UniverseAnchor.PendingFactionDefNames.Add(selection.Present[i].DefName);
            }
            for (int i = 0; i < selection.Absent.Count; i++)
                GameComponent_UniverseAnchor.PendingAbsentFactions.Add(selection.Absent[i].Key);

            RBULog.Message("[RBU] " + planetId + " faction roster: " + selection.Present.Count +
                           " present, " + selection.AbsentCount + " did not settle.");
        }

        /// <summary>
        /// v7.7: resolve and consume the roster cached before the scene reload.
        /// Null means "vanilla default" (every required faction), which is the
        /// correct fallback for legacy universes without a roster.
        /// </summary>
        private static List<FactionDef> TakePendingFactionDefs()
        {
            List<string> names = GameComponent_UniverseAnchor.PendingFactionDefNames;
            if (names.Count == 0) return null;
            List<FactionDef> result = new List<FactionDef>();
            for (int i = 0; i < names.Count; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(names[i]);
                // v7.13: belt-and-braces - never hand a player faction def to
                // WorldGenerator.GenerateWorld, regardless of where the roster
                // came from (universe file, legacy defName list, debug action).
                if (def == null || def.isPlayer || result.Contains(def)) continue;
                // v7.41: same world-type gate as RBUPlanetFactionRoster.PresentDefs.
                // This list goes straight into WorldGenerator.GenerateWorld, whose
                // InitializeFactions shortcut never reaches the CanExistOnLayer
                // Validator, so nothing else would reject a too-low-tech faction
                // on a Spacer-only world.
                if (!RimBoundUniverse.RBUHarmony.RBUFactionRules.Allows(def)) continue;
                // v7.49: same hidden exclusion as RBUPlanetFactionRoster.WorldGenDefs.
                // A hidden def owns no settlement, but vanilla's InitializeFactions
                // shortcut still creates a faction for it and calls
                // RandomSettlementTileFor, which fails once per layer per def and
                // floods the log - the exact bug observed on the Barren planet.
                //
                // Never drop a def vanilla REQUIRES at game start (Mechanoid, Ancients,
                // AncientsHostile are hidden=true AND requiredCountAtGameStart=1).
                // Dropping those removed the mechanoid hive and both ancient factions from
                // every generated planet. They are meant to be hidden and settlement-less,
                // so the settle-spam this filter exists for does not apply to them.
                if (def.hidden && def.requiredCountAtGameStart <= 0) continue;
                result.Add(def);
            }
            // v7.42: same requiredCountAtGameStart append as PresentDefs.
            List<FactionDef> required = RimBoundUniverse.RBUHarmony.RBUFactionRules.RequiredDefs();
            for (int i = 0; i < required.Count; i++)
                if (!result.Contains(required[i])) result.Add(required[i]);
            names.Clear();
            return result.Count > 0 ? result : null;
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
            // v7.10: park the real Pawn objects in the transfer container, then
            // strip them from the Gravship deep-save (it would store cross-save
            // references). The manifest keeps a fallback copy of their identity.
            RBUTravellingPawns.Capture(Find.CurrentMap, CollectCrew(Find.CurrentMap));
            RBUGravshipTransfer.Save(Current.Game.Gravship, manifest.UniverseId, clearPawns: true);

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
                // v7.10: the crew was already detached; put them back.
                RBUTravellingPawns.Restore(Find.CurrentMap);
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

            CacheUniverseFactions(anchor, toPlanetId);
            RBULog.Message("RBU travel: generating new planet " + toPlanetId + " with seed " + profile.SeedString);
            RBUDestinationGameBuilder.Request();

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
                        Current.Game.Scenario = DestinationScenario();
                        Find.Scenario.PreConfigure();
                        Current.Game.storyteller = DestinationStoryteller();
                        // v7.5: rivers read TickManager.TicksAbs during world gen,
                        // so seed the clock before GenerateWorld (see the constant).
                        Current.Game.tickManager.gameStartAbsTick = ProvisionalGameStartAbsTick;
                        // GenerateWorld is invoked by InitNewGame's world setup; the
                        // GenerateWorld prefix reads RBUWorldGenContext for the seed.
                        Current.Game.World = WorldGenerator.GenerateWorld(
                            profile.PlanetCoverage,
                            profile.SeedString,
                            OverallRainfall.Normal,
                            OverallTemperature.Normal,
                            OverallPopulation.Normal,
                            LandmarkDensity.Normal,
                            TakePendingFactionDefs(),
                            0f);
                        // ConfiguredTicksAbsAtGameStart reads Find.World.ticksAbsCache,
                        // so it can only be set after the destination world exists.
                        Current.Game.tickManager.gameStartAbsTick = GenTicks.ConfiguredTicksAbsAtGameStart;
                        // The random tile only provides calendar/season reference and
                        // a world-map focus for the landing picker.
                        Find.GameInitData.ChooseRandomStartingTile();
                        Find.GameInitData.mapSize = DestinationMapSize();
                        Find.Scenario.PostIdeoChosen();
                        // v7.6: no PrepForMapGen/PreMapGenerate. They exist only to
                        // build a starting colony map; the destination game is built
                        // by RBUDestinationGameBuilder instead (no colony, no pawns).
                        TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "world-generated");
                    }
                    catch (Exception ex)
                    {
                        RBULog.Error("Pre-generation setup failed: " + ex.Message);
                        RBUDestinationGameBuilder.Cancel();
                        TravelBridge.WriteMarker(manifest.UniverseId, toPlanetId, "generation-failed");
                    }
                },
                "Play",
                "GeneratingMap",
                true,
                delegate (Exception ex)
                {
                    RBULog.Error("New planet generation failed: " + (ex == null ? "unknown" : ex.Message));
                    RBUDestinationGameBuilder.Cancel();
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
            // v7.10: park the real Pawn objects in the transfer container, then
            // strip them from the Gravship deep-save (it would store cross-save
            // references). The manifest keeps a fallback copy of their identity.
            RBUTravellingPawns.Capture(Find.CurrentMap, CollectCrew(Find.CurrentMap));
            RBUGravshipTransfer.Save(Current.Game.Gravship, manifest.UniverseId, clearPawns: true);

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
                // v7.10: the crew was already detached; put them back.
                RBUTravellingPawns.Restore(Find.CurrentMap);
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

            CacheUniverseFactions(anchor, toMoonId);
            RBULog.Message("RBU travel: generating moon " + toMoonId + " with seed " + profile.SeedString);
            RBUDestinationGameBuilder.Request();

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
                        Current.Game.Scenario = DestinationScenario();
                        Find.Scenario.PreConfigure();
                        Current.Game.storyteller = DestinationStoryteller();
                        Current.Game.tickManager.gameStartAbsTick = ProvisionalGameStartAbsTick;
                        Current.Game.World = WorldGenerator.GenerateWorld(
                            1f,
                            profile.SeedString,
                            OverallRainfall.Normal,
                            OverallTemperature.Normal,
                            OverallPopulation.Normal,
                            LandmarkDensity.Normal,
                            TakePendingFactionDefs(),
                            0f);
                        Current.Game.tickManager.gameStartAbsTick = GenTicks.ConfiguredTicksAbsAtGameStart;
                        Find.GameInitData.ChooseRandomStartingTile();
                        Find.GameInitData.mapSize = DestinationMapSize();
                        Find.Scenario.PostIdeoChosen();
                        // v7.6: see TravelToNewPlanet - no colony map is generated.
                        TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "moon-world-generated");
                    }
                    catch (Exception ex)
                    {
                        RBULog.Error("Pre-generation setup failed for moon: " + ex.Message);
                        RBUDestinationGameBuilder.Cancel();
                        TravelBridge.WriteMarker(manifest.UniverseId, toMoonId, "generation-failed");
                    }
                },
                "Play",
                "GeneratingMap",
                true,
                delegate (Exception ex)
                {
                    RBULog.Error("New moon generation failed: " + (ex == null ? "unknown" : ex.Message));
                    RBUDestinationGameBuilder.Cancel();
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
            // v7.6: the destination may legitimately have no map at all. A freshly
            // built destination keeps the ship in flight (vanilla's state between
            // takeoff and landing), so only cargo reconstruction needs a map.
            Map map = Find.CurrentMap;

            // A recovered trip means this save was already loaded once with the
            // ship/data present. Never rebuild the hull on top of it - only the
            // stripped boarded pawns may still be missing.
            if (TravelBridge.PendingRecovered && Current.Game.Gravship != null)
            {
                if (map == null)
                {
                    RBULog.Message("[RBU] Recovered trip is still in flight; reopening the landing picker.");
                    RBUJumpTransitionState.LandingPickerShown = true;
                    RBUJumpLandingPicker.Start();
                    return;
                }
                RBULog.Message("[RBU] Recovered trip already has a Gravship; restoring boarded pawns only.");
                RestorePendingPawns(anchor, map);
                TravelBridge.ClearMarker(manifest.UniverseId);
                return;
            }

            // Prefer the real Odyssey Gravship: it already owns the full hull,
            // things and pawns, and ArriveNewMap/ArriveExistingMap will place it
            // with the vanilla landing cutscene.
            Gravship gravship = RBUGravshipTransfer.Load(manifest.UniverseId);
            if (gravship != null)
            {
                Current.Game.Gravship = gravship;
                RBULog.Message("[RBU] Travel restored live Gravship; waiting for landing tile.");
                TravelBridge.ClearMarker(manifest.UniverseId);
                // Keep Pending until landing so boarded pawns (stripped from the
                // Gravship transfer because of cross-save ideo refs) can respawn.
                RBUJumpTransitionState.LandingPickerShown = true;
                RBUJumpLandingPicker.Start();
                return;
            }

            RBULog.Warning("[RBU] Gravship transfer missing; falling back to manifest ship reconstruction.");
            if (map == null)
            {
                RBULog.Warning("[RBU] No map to rebuild the manifest into; keeping it for the next load.");
                return;
            }
            // v7.3: record that spawning has begun so a crash mid-restore cannot
            // spawn the same manifest a second time on the next load.
            TravelBridge.WriteMarker(manifest.UniverseId, manifest.ToPlanetId, "restore-started");
            int spawned = 0;
            // v7.0: rebuild the multi-engine drive array before ordinary cargo.
            IntVec3 shipOrigin = manifest.Gravship != null
                ? RBUGravshipSnapshot.Restore(manifest.Gravship, map)
                : IntVec3.Invalid;
            foreach (MigratedThing t in manifest.Structures)
            {
                Thing built = MakeMigratedThing(t);
                if (built == null) continue;
                IntVec3 cell = shipOrigin.IsValid
                    ? shipOrigin + new IntVec3(t.OffsetX, 0, t.OffsetZ)
                    : SafeDropSpot(map);
                if (!cell.InBounds(map)) cell = SafeDropSpot(map);
                GenSpawn.Spawn(built, cell, map, new Rot4(t.Rot));
                spawned++;
            }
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

        /// <summary>
        /// v7.5: called once vanilla's landing cutscene is over
        /// (WorldComponent_GravshipController.LandingEnded). Only now does the
        /// hull exist on the map, so the crew can be spawned inside it; doing
        /// this at landing-picker time left the ship empty and put the pawns on
        /// bare ground.
        /// </summary>
        public static void AfterLandingCompleted(Map map)
        {
            if (!TravelBridge.Migrating || TravelBridge.Pending == null)
            {
                // A normal in-planet gravship landing, not an RBU trip.
                return;
            }
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || map == null)
            {
                RBULog.Warning("[RBU] Landing finished without an anchor/map; pending crew left unspawned.");
                return;
            }
            string universeId = anchor.UniverseId;
            // v7.11: claim the hull BEFORE restoring the crew. Vanilla places
            // the ship with no faction on a freshly generated map, and
            // RBUGravEngineSet.Collect() skips every engine whose faction is
            // not the player's. CrewSpawnCell therefore found no engine and
            // fell back to DropCellFinder - the crew appeared at a random spot
            // outside the ship. Re-homing first makes the ship interior visible.
            EnsureAlliedToPlayer(map);
            // v7.20: rebuild the engine <-> facility links. The hull is placed
            // onto a freshly generated map, and CompAffectedByFacilities only
            // links in PostSpawnSetup, so engines could come out with an empty
            // linkedFacilities list. Fuel facilities are provided through those
            // links, which made every "all engines full" test fail and blocked
            // the interstellar jump right after a landing.
            try { RBUGravshipFacilityLinks.RelinkAll(map); }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not re-link grav engine facilities: " + ex.Message);
            }
            // v7.10: prefer the live objects carried by the transfer; only fall
            // back to regenerating from the manifest when the block is missing.
            int crew = RBUTravellingPawns.Restore(map);
            if (crew == 0) crew = RestorePendingPawns(anchor, map);
            if (crew == 0)
            {
                // Keep the transfer so a later load can still recover the crew.
                RBULog.Warning("[RBU] Landing completed but no boarded pawn could be respawned; " +
                               "keeping transfer " + universeId + " for recovery.");
                return;
            }
            RBUGravshipTransfer.Delete(universeId);
            TravelBridge.ClearMarker(universeId);
            RBULog.Message("[RBU] Landing completed at " + map.Tile + "; crew restored.");
            SaveDestinationAfterLanding(anchor);
        }

        /// <summary>
        /// v7.9: everything the crew unloads - hull, cargo and the respawned
        /// pawns - must belong to the PLAYER faction. When the destination game
        /// was built without a starting colony, <c>Faction.OfPlayer</c> has no
        /// settlement on this map, and vanilla's facility linking / gravship
        /// placement can leave structures with no faction at all ("unowned").
        /// Re-home player-owned loose things and pawns here so the landed ship
        /// reads as the player's base.
        /// </summary>
        private static void EnsureAlliedToPlayer(Map map)
        {
            Faction player = Faction.OfPlayer;
            if (player == null || map == null) return;

            int fixedThings = 0;
            List<Thing> things = map.listerThings.AllThings;
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing == null || thing.Destroyed) continue;
                if (thing.Faction == null)
                {
                    // Unowned buildings inside the hull were the player's ship.
                    if (thing is Building && thing.def.category == ThingCategory.Building)
                    {
                        thing.SetFaction(player);
                        fixedThings++;
                    }
                }
                else if (thing.Faction.def != null && !thing.Faction.IsPlayer &&
                         thing.def.CanHaveFaction && thing is Building_GravEngine)
                {
                    // A foreign engine on the landing map would make the ship
                    // hostile to its own crew.
                    thing.SetFaction(player);
                    fixedThings++;
                }
            }

            if (fixedThings > 0)
                RBULog.Message("[RBU] Re-homed " + fixedThings + " structure(s) to the player faction after landing.");
        }

        /// <summary>
        /// Re-save the planet under its RBU save name so the file reflects the
        /// landed ship instead of the throwaway colony that InitNewGame built
        /// just to have a map for the Play scene.
        /// </summary>
        private static void SaveDestinationAfterLanding(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || string.IsNullOrEmpty(anchor.ActivePlanetId)) return;
            string saveName = SaveNameForPlanet(anchor.ActivePlanetId);
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                try
                {
                    GameDataSaveLoader.SaveGame(saveName);
                    RBULog.Message("[RBU] Updated destination save after landing: " + saveName);
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not update destination save: " + ex.Message);
                }
            });
        }

        /// <summary>
        /// v7.5: a new planet is generated through Game.InitNewGame, which always
        /// builds a starting colony (scenario pawns + settlement). That colony is
        /// a technical placeholder - the player's actual crew is in the manifest -
        /// so its strangers are removed before the landing picker is shown.
        /// </summary>
        public static void DiscardPlaceholderColonists()
        {
            if (Current.Game == null) return;
            List<Pawn> placeholder = new List<Pawn>();
            for (int i = 0; i < Find.Maps.Count; i++)
            {
                Map map = Find.Maps[i];
                if (map == null) continue;
                System.Collections.Generic.IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int j = 0; j < pawns.Count; j++)
                {
                    Pawn pawn = pawns[j];
                    if (pawn == null || pawn.Faction != Faction.OfPlayer) continue;
                    if (!placeholder.Contains(pawn)) placeholder.Add(pawn);
                }
            }
            int removed = 0;
            for (int i = 0; i < placeholder.Count; i++)
            {
                Pawn pawn = placeholder[i];
                try
                {
                    if (pawn.Spawned) pawn.DeSpawn();
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
                    removed++;
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not discard placeholder colonist: " + ex.Message);
                }
            }
            if (removed > 0)
                RBULog.Message("[RBU] Removed " + removed +
                               " placeholder colonist(s) from the generated planet.");
        }

        /// <summary>
        /// Boarded pawns are stripped from the Gravship transfer (their ideo
        /// references are cross-save), so spawn them from the pending manifest
        /// after the landing map exists.
        /// </summary>
        public static int RestorePendingPawns(GameComponent_UniverseAnchor anchor, Map map)
        {
            MigrationManifest manifest = TravelBridge.Pending;
            if (manifest == null || anchor == null || map == null) return 0;
            if (!string.Equals(manifest.ToPlanetId, anchor.ActivePlanetId, StringComparison.Ordinal)) return 0;
            int spawned = 0;
            foreach (MigratedPawn p in manifest.Pawns)
            {
                SpawnMigratedPawn(p, map);
                spawned++;
            }
            if (spawned > 0)
                RBULog.Message("[RBU] Respawned " + spawned + " boarded pawn(s) after landing.");
            TravelBridge.Reset();
            return spawned;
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

            IntVec3 spot = CrewSpawnCell(map);
            GenSpawn.Spawn(pawn, spot, map);
        }

        /// <summary>
        /// v7.13: the map cell vanilla used as "root" when it placed the ship.
        /// GravshipUtility.GenerateGravship stores every thing's offset relative
        /// to the primary engine (AddThing(engine, engine.Position - origin)),
        /// and PlaceGravshipInMap spawns at root + offset, so the landed primary
        /// engine's Position IS that root. PawnPlacements' local offsets can
        /// therefore be replayed verbatim.
        /// </summary>
        internal static IntVec3 GravshipRoot(Map map)
        {
            if (map == null) return IntVec3.Invalid;
            Building_GravEngine fallback = null;
            List<Thing> things = map.listerThings.AllThings;
            for (int i = 0; i < things.Count; i++)
            {
                Building_GravEngine engine = things[i] as Building_GravEngine;
                if (engine == null || !engine.Spawned || engine.Destroyed) continue;
                if (fallback == null) fallback = engine;
                CompRBUGravEnginePrimary comp = RBUGravEngineSet.PrimaryComp(engine);
                if (comp != null && comp.IsPrimary) return engine.Position;
            }
            return fallback != null ? fallback.Position : IntVec3.Invalid;
        }

        /// <summary>
        /// v7.5 / v7.11: put the crew back inside the landed hull.
        ///
        /// v7.11: the old implementation used RBUGravEngineSet.PrimaryCached,
        /// which filters engines by Faction.OfPlayer. On a freshly generated
        /// landing map the hull has no faction yet (EnsureAlliedToPlayer used
        /// to run AFTER the crew was restored), so no engine was found and
        /// SafeDropSpot placed the crew at a random outdoor cell. Scan the map
        /// directly, use the union of every engine's substructure, and only
        /// then fall back to a ring around an engine / a safe drop spot.
        /// </summary>
        internal static IntVec3 CrewSpawnCell(Map map)
        {
            if (map == null) return IntVec3.Invalid;

            List<Building_GravEngine> engines = new List<Building_GravEngine>();
            List<Thing> things = map.listerThings.AllThings;
            for (int i = 0; i < things.Count; i++)
            {
                Building_GravEngine engine = things[i] as Building_GravEngine;
                if (engine == null || !engine.Spawned || engine.Destroyed) continue;
                if (!engines.Contains(engine)) engines.Add(engine);
            }
            if (engines.Count == 0) return SafeDropSpot(map);

            HashSet<IntVec3> shipCells = null;
            try { shipCells = RBUGravEngineSet.ShipCellsNoRegen(engines); }
            catch (Exception ex) { RBULog.Warning("[RBU] Could not read the landed hull's substructure: " + ex.Message); }
            IntVec3 inside = FirstUsableCell(map, shipCells);
            if (inside.IsValid) return inside;

            // The substructure cache is often empty on the very frame vanilla
            // finishes placing the hull. A ring around an engine is still
            // inside the ship for any practical hull layout.
            for (int e = 0; e < engines.Count; e++)
            {
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(engines[e].Position, 14f, true))
                {
                    if (!cell.InBounds(map)) continue;
                    if (cell.Fogged(map)) continue;
                    if (!cell.Standable(map)) continue;
                    if (cell.GetFirstPawn(map) != null) continue;
                    return cell;
                }
            }
            return SafeDropSpot(map);
        }

        private static IntVec3 FirstUsableCell(Map map, HashSet<IntVec3> cells)
        {
            if (cells == null) return IntVec3.Invalid;
            foreach (IntVec3 cell in cells)
            {
                if (!cell.InBounds(map)) continue;
                if (cell.Fogged(map)) continue;
                if (!cell.Standable(map)) continue;
                if (cell.GetFirstPawn(map) != null) continue;
                return cell;
            }
            return IntVec3.Invalid;
        }
    }
}
