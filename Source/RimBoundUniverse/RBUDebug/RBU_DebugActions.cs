using System;
using System.IO;
using System.Xml.Linq;
using LudeonTK;
using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDebug
{
    /// <summary>
    /// P0 acceptance checks, exposed through RimWorld's developer action menu
    /// so they can be run without a test harness.
    /// </summary>
    public static class RBU_DebugActions
    {
        [DebugAction("RBU", "P0: Verify seed determinism", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifySeedDeterminism()
        {
            const string universeId = "U-0123456789abcdef";
            const int x = -2147483647;
            const int y = 2147483647;

            string systemA = UniverseIds.SystemId(universeId, x, y);
            string systemB = UniverseIds.SystemId(universeId, x, y);
            ulong planetSeedA = UniverseIds.PlanetSeed(systemA, 7);
            ulong planetSeedB = UniverseIds.PlanetSeed(UniverseIds.SystemId(universeId, x, y), 7);
            ulong moonA = UniverseIds.MoonSeed(planetSeedA, 3);
            ulong moonB = UniverseIds.MoonSeed(UniverseIds.PlanetSeed(systemB, 7), 3);

            bool ok = string.Equals(systemA, systemB, StringComparison.Ordinal) &&
                      planetSeedA == planetSeedB && moonA == moonB &&
                      systemA.StartsWith("S-", StringComparison.Ordinal);

            Report("Seed determinism", ok,
                "system=" + systemA + " planetSeed=" + planetSeedA.ToString("x16") + " moonSeed=" + moonA.ToString("x16"));
        }

        [DebugAction("RBU", "P0: Verify anchor and external round-trip", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyAnchorRoundTrip()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || string.IsNullOrEmpty(anchor.UniverseId))
            {
                Report("Anchor round-trip", false, "No active RBU anchor in this game.");
                return;
            }

            anchor.BeforeSave();
            UniverseDocument universe = UniverseStore.LoadOrCreate(anchor.UniverseId, anchor.OwnerSaveId);
            PlanetDocument planet = UniverseStore.LoadOrCreatePlanet(anchor.UniverseId, anchor.SystemId, anchor.ActivePlanetId, 0);

            bool ok = universe != null && planet != null &&
                      universe.Revision == anchor.UniverseRevision &&
                      planet.Visited &&
                      string.Equals(planet.Id, anchor.ActivePlanetId, StringComparison.Ordinal);

            Report("Anchor round-trip", ok,
                "universe=" + anchor.UniverseId + " revision=" + anchor.UniverseRevision +
                " relations=" + (planet == null ? -1 : planet.LocalRelations.Count) +
                " path=" + UniversePaths.PlanetFile(anchor.UniverseId, anchor.ActivePlanetId));
        }

        [DebugAction("RBU", "P0: Verify atomic write rollback", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyAtomicRollback()
        {
            string dir = Path.Combine(Path.GetTempPath(), "RBU_P0_RollbackTest");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "sample.world");

            try
            {
                XDocument first = new XDocument(new XElement("planet", new XAttribute("id", "P-first")));
                XDocument second = new XDocument(new XElement("planet", new XAttribute("id", "P-second")));

                if (!AtomicXmlFile.Write(path, first))
                {
                    Report("Atomic rollback", false, "Initial write failed.");
                    return;
                }
                if (!AtomicXmlFile.Write(path, second))
                {
                    Report("Atomic rollback", false, "Second write failed.");
                    return;
                }
                if (!File.Exists(path + AtomicXmlFile.BackupSuffix))
                {
                    Report("Atomic rollback", false, "Backup was not created.");
                    return;
                }
                if (!AtomicXmlFile.RestoreFromBackup(path))
                {
                    Report("Atomic rollback", false, "RestoreFromBackup returned false.");
                    return;
                }

                XDocument restored = AtomicXmlFile.Read(path);
                string id = restored?.Root == null ? null : (string)restored.Root.Attribute("id");
                Report("Atomic rollback", string.Equals(id, "P-first", StringComparison.Ordinal), "restored id=" + id);
            }
            catch (Exception ex)
            {
                Report("Atomic rollback", false, ex.Message);
            }
            finally
            {
                TryDelete(path);
                TryDelete(path + AtomicXmlFile.BackupSuffix);
                TryDelete(path + ".tmp");
                try { Directory.Delete(dir, false); } catch (Exception) { }
            }
        }

        [DebugAction("RBU", "P0: Dump RBU state", allowedGameStates = AllowedGameStates.Playing)]
        private static void DumpState()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                Report("State dump", false, "No active RBU anchor.");
                return;
            }
            RBULog.Message("RBU state: universe=" + anchor.UniverseId +
                           " system=" + anchor.SystemId +
                           " planet=" + anchor.ActivePlanetId +
                           " revision=" + anchor.UniverseRevision +
                           " dirty=" + RelationSynchronizer.Dirty +
                           " wnaGuard=" + RBUWorldContext.AllowWnaMaintenance);
        }

        [DebugAction("RBU", "P1: Verify star catalog determinism", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyCatalog()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                ReportP1("Star catalog", false, "No active RBU anchor.");
                return;
            }
            string sidA = UniverseIds.SystemId(anchor.UniverseId, -7, 42);
            string sidB = UniverseIds.SystemId(anchor.UniverseId, -7, 42);
            PlanetProfile a = StellarCatalog.DerivePlanet(anchor.UniverseId, sidA, 3);
            PlanetProfile b = StellarCatalog.DerivePlanet(anchor.UniverseId, sidB, 3);
            bool ok = string.Equals(sidA, sidB, StringComparison.Ordinal) &&
                      a.SeedString == b.SeedString && a.BiomePreference == b.BiomePreference &&
                      a.TemperatureOffset == b.TemperatureOffset && a.MoonCount == b.MoonCount &&
                      a.PlanetCoverage.Equals(b.PlanetCoverage);
            ReportP1("Star catalog", ok,
                "system=" + sidA + " biome=" + a.BiomePreference + " temp=" + a.TemperatureOffset +
                " class=" + a.PlanetClass + " moons=" + a.MoonCount);
        }

        [DebugAction("RBU", "P1: Dump migration manifest", allowedGameStates = AllowedGameStates.Playing)]
        private static void DumpManifest()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                ReportP1("Migration manifest", false, "No active RBU anchor.");
                return;
            }
            MigrationManifest pending = TravelBridge.Pending;
            if (pending == null)
            {
                RBULog.Message("P1 migration manifest: none pending. Current planet=" + anchor.ActivePlanetId);
                return;
            }
            RBULog.Message("P1 migration manifest: " + pending.FromPlanetId + " -> " + pending.ToPlanetId +
                           " pawns=" + pending.Pawns.Count + " items=" + pending.Items.Count +
                           " exists=" + UniverseTravelController.DestinationSaveExists(pending.ToPlanetId));
        }

        [DebugAction("RBU", "P1: Verify atmosphere defs", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyAtmosphereDefs()
        {
            bool ok = true;
            // v6.2: the retired three-tone atmosphere (Low/Mid/High) is gone; a
            // planet now gets exactly one shell, either breathable or vacuum.
            string[] layerNames = { "RBU_Atmosphere", "RBU_VacuumAtmosphere" };
            foreach (string name in layerNames)
            {
                if (DefDatabase<RimWorld.PlanetLayerDef>.GetNamedSilentFail(name) == null)
                {
                    RBULog.Error("Missing PlanetLayerDef: " + name);
                    ok = false;
                }
            }
            if (DefDatabase<PlanetLayerSettingsDef>.GetNamedSilentFail("RBU_AtmosphereSettings") == null) ok = false;
            if (DefDatabase<PlanetLayerSettingsDef>.GetNamedSilentFail("RBU_VacuumShellSettings") == null) ok = false;
            if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_SuperiorPassibility") == null) ok = false;
            if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_ImpassableHabitat") == null) ok = false;
            if (DefDatabase<TerrainDef>.GetNamedSilentFail("RBU_Air") == null) ok = false;
            if (DefDatabase<MapGeneratorDef>.GetNamedSilentFail("RBU_Atmosphere") == null) ok = false;
            ReportP1("Atmosphere and research defs", ok, ok ? "All P1 defs loaded." : "One or more P1 defs missing.");
        }

        [DebugAction("RBU", "P1: Verify atmosphere layers", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyAtmosphereLayers()
        {
            if (Find.WorldGrid == null)
            {
                ReportP1("Atmosphere layers", false, "No WorldGrid.");
                return;
            }
            // v6.2: walk the layers this world actually registered instead of a
            // fixed tag list, otherwise every planet reports "missing" for tags
            // it was never supposed to have.
            bool ok = true;
            string detail = string.Empty;
            int shells = 0;
            foreach (PlanetLayer layer in Find.WorldGrid.PlanetLayers.Values)
            {
                if (layer == null) continue;
                string tag = layer.ScenarioTag;
                int links = layer.Connections.Count;
                detail += tag + ":tiles=" + layer.TilesCount + ",links=" + links + "  ";
                if (layer.TilesCount <= 0) ok = false;

                bool isCavern = string.Equals(tag, RBU_CavernUtility.LayerDefName, StringComparison.Ordinal);
                bool isSurface = string.Equals(tag, "Surface", StringComparison.Ordinal);
                if (isCavern || isSurface) continue;
                shells++;
                // Outward shells live in the zoom chain, so they need at least one
                // link. The cavern layer is deliberately unlinked (drill-only).
                if (links == 0) ok = false;
            }
            if (shells == 0)
            {
                ok = false;
                detail += "no atmosphere shell registered. ";
            }
            ReportP1("Atmosphere layers", ok, ok ? detail : "Layer registration/connection incomplete. " + detail);
        }

        [DebugAction("RBU", "P1: Verify naming rules", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyNaming()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                ReportP1("Naming rules", false, "No active RBU anchor.");
                return;
            }
            string systemId = UniverseIds.SystemId(anchor.UniverseId, 12, -7);
            string systemName = RBUNames.SystemName(systemId);
            string p1 = RBUNames.PlanetName(systemName, 0);
            string p4 = RBUNames.PlanetName(systemName, 3);
            string m = RBUNames.MoonName(systemName, 3, 2);
            bool ok = p1.EndsWith("-I", StringComparison.Ordinal) &&
                      p4.EndsWith("-IV", StringComparison.Ordinal) &&
                      m.EndsWith("-IV-c", StringComparison.Ordinal) &&
                      string.Equals(RBUNames.SystemName(systemId), systemName, StringComparison.Ordinal);
            ReportP1("Naming rules", ok, systemName + " | " + p1 + " | " + p4 + " | " + m);
        }

        [DebugAction("RBU", "P1: Verify planet summary", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyPlanetSummary()
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                ReportP1("Planet summary", false, "No active RBU anchor.");
                return;
            }
            string sid = UniverseIds.SystemId(anchor.UniverseId, 3, 4);
            PlanetProfile a = StellarCatalog.DerivePlanet(anchor.UniverseId, sid, 2, 3, 4);
            PlanetProfile b = StellarCatalog.DerivePlanet(anchor.UniverseId, sid, 2, 3, 4);
            bool ok = a.Rainfall == b.Rainfall && a.Population == b.Population &&
                      a.LandmarkDensity == b.LandmarkDensity && a.MapSize == b.MapSize &&
                      a.MapSize >= 200 && a.MapSize <= 325 &&
                      string.Equals(a.BiomeDistribution, b.BiomeDistribution, StringComparison.Ordinal) &&
                      !string.IsNullOrEmpty(a.DisplayName);
            ReportP1("Planet summary", ok, "rain=" + a.Rainfall + " pop=" + a.Population +
                     " landmarks=" + a.LandmarkDensity + " map=" + a.MapSize + " biomes=" + a.BiomeDistribution);
        }

        private static void ReportP1(string name, bool ok, string detail)
        {
            string message = "P1 " + (ok ? "PASS" : "FAIL") + " - " + name + ": " + detail;
            if (ok) RBULog.Message(message); else RBULog.Error(message);
        }

        /// <summary>
        /// v5.5: verifies the underground layer. It is an inner shell, so it
        /// must be smaller than the surface (<see cref="RBU_CavernUtility.RadiusFactor"/>)
        /// while keeping the same tile count (tile ids stay 1:1 because
        /// subdivisions and viewAngle are inherited), and it must be drill-only:
        /// no LayerConnection at all and CanReachLayer disabled.
        /// </summary>
        [DebugAction("RBU", "P2: Verify cavern layer", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyCavernLayer()
        {
            bool ok = true;
            if (DefDatabase<PlanetLayerDef>.GetNamedSilentFail(RBU_CavernUtility.LayerDefName) == null)
            {
                RBULog.Error("Missing PlanetLayerDef: " + RBU_CavernUtility.LayerDefName);
                ok = false;
            }
            if (DefDatabase<PlanetLayerSettingsDef>.GetNamedSilentFail(RBU_CavernUtility.SettingsDefName) == null)
            {
                RBULog.Error("Missing PlanetLayerSettingsDef: " + RBU_CavernUtility.SettingsDefName);
                ok = false;
            }
            if (DefDatabase<WorldGenStepDef>.GetNamedSilentFail(RBU_CavernUtility.GenStepDefName) == null)
            {
                RBULog.Error("Missing WorldGenStepDef: " + RBU_CavernUtility.GenStepDefName);
                ok = false;
            }
            string[] biomes = { RBU_CavernUtility.RockBiomeName, RBU_CavernUtility.MossBiomeName, RBU_CavernUtility.LakeBiomeName };
            foreach (string biome in biomes)
            {
                if (DefDatabase<BiomeDef>.GetNamedSilentFail(biome) == null)
                {
                    RBULog.Error("Missing cavern BiomeDef: " + biome);
                    ok = false;
                }
            }

            string detail;
            PlanetLayer layer;
            if (Find.WorldGrid != null &&
                Find.WorldGrid.TryGetLayerByTag(RBU_CavernUtility.SetupTag, out layer) && layer != null)
            {
                PlanetLayer surface = Find.WorldGrid.Surface;
                int surfaceTiles = surface != null ? surface.TilesCount : -1;
                float surfaceRadius = surface != null ? surface.Radius : -1f;
                detail = "registered; tiles=" + layer.TilesCount + " surface=" + surfaceTiles +
                         " radius=" + layer.Radius.ToString("F2") + " surfaceRadius=" + surfaceRadius.ToString("F2") +
                         " links=" + layer.Connections.Count +
                         " canReach=" + layer.CanReachLayer;
                if (surfaceTiles > 0 && layer.TilesCount != surfaceTiles)
                {
                    RBULog.Error("RBU caverns: tile count differs from surface; tile ids are not 1:1.");
                    ok = false;
                }
                if (surfaceRadius > 0f)
                {
                    float expected = RBU_CavernUtility.CavernRadiusFor(surfaceRadius);
                    if (Math.Abs(layer.Radius - expected) > expected * 0.02f)
                    {
                        RBULog.Error("RBU caverns: radius " + layer.Radius.ToString("F2") +
                                     " is not the inner shell radius " + expected.ToString("F2") + ".");
                        ok = false;
                    }
                }
                if (layer.Connections.Count > 0)
                {
                    RBULog.Error("RBU caverns: found " + layer.Connections.Count +
                                 " LayerConnection(s); the underground must be drill-only.");
                    ok = false;
                }
                if (layer.CanReachLayer)
                {
                    RBULog.Error("RBU caverns: CanReachLayer is true; gravships could enter the underground.");
                    ok = false;
                }
                if (!RBU_CavernUtility.IsDrillOnlyLayer(layer))
                {
                    RBULog.Error("RBU caverns: IsDrillOnlyLayer returned false.");
                    ok = false;
                }
                // The drills and both shafts must exist once the layer is alive.
                string[] things = { RBU_CavernUtility.ShaftDownDefName, RBU_CavernUtility.ShaftUpDefName };
                foreach (string thing in things)
                {
                    if (DefDatabase<ThingDef>.GetNamedSilentFail(thing) == null)
                    {
                        RBULog.Error("Missing cavern shaft ThingDef: " + thing);
                        ok = false;
                    }
                }
            }
            else
            {
                detail = "not registered in this world (pre-5.2 save, or a world type without RBU_Caverns)";
            }

            string message = "P2 " + (ok ? "PASS" : "FAIL") + " - Cavern layer: " + detail;
            if (ok) RBULog.Message(message); else RBULog.Error(message);
        }

        /// <summary>
        /// v7.0.4: dev-only reminder of the research gate behind the multi-engine
        /// VGE compatibility patches. Debug actions are only visible in dev mode.
        /// </summary>
        [DebugAction("RBU", "Explain multi-engine restriction", allowedGameStates = AllowedGameStates.Playing)]
        private static void ExplainMultiEngineRestriction()
        {
            string advanced = RBUGravEngineSet.AdvancedDone
                ? RBUText.T("Dev_ResearchDone") : RBUText.T("Dev_ResearchPending");
            string interstellar = RBUGravEngineSet.InterstellarDone
                ? RBUText.T("Dev_ResearchDone") : RBUText.T("Dev_ResearchPending");
            string text = RBUText.T("Dev_MultiEngineHintText") + "\n\n" +
                          RBUText.T("Dev_AdvancedResearch", advanced) + "\n" +
                          RBUText.T("Dev_InterstellarResearch", interstellar) + "\n\n" +
                          RBUText.T("Dev_MultiEngineHintFooter");
            Find.WindowStack.Add(new Dialog_MessageBox(text,
                null, null, "Close".Translate(), null,
                RBUText.T("Dev_MultiEngineHintTitle"), true));
        }

        private static void Report(string name, bool ok, string detail)
        {
            string message = "P0 " + (ok ? "PASS" : "FAIL") + " - " + name + ": " + detail;
            if (ok) RBULog.Message(message); else RBULog.Error(message);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }
    }
}
