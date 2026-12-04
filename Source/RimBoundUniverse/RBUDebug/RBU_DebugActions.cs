using System;
using System.IO;
using System.Xml.Linq;
using LudeonTK;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUTravel;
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

        [DebugAction("RBU", "P1: Open star map", allowedGameStates = AllowedGameStates.Playing)]
        private static void OpenStarMap()
        {
            Find.WindowStack.Add(new UniverseMapWindow());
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
            string[] layerNames = { "RBU_LowAtmosphere", "RBU_MidAtmosphere", "RBU_HighAtmosphere" };
            foreach (string name in layerNames)
            {
                if (DefDatabase<RimWorld.PlanetLayerDef>.GetNamedSilentFail(name) == null)
                {
                    RBULog.Error("Missing PlanetLayerDef: " + name);
                    ok = false;
                }
            }
            if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_SuperiorPassibility") == null) ok = false;
            if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_ImpassableHabitat") == null) ok = false;
            if (DefDatabase<TerrainDef>.GetNamedSilentFail("RBU_Air") == null) ok = false;
            if (DefDatabase<MapGeneratorDef>.GetNamedSilentFail("RBU_Atmosphere") == null) ok = false;
            ReportP1("Atmosphere and research defs", ok, ok ? "All P1 defs loaded." : "One or more P1 defs missing.");
        }

        [DebugAction("RBU", "P1: Verify atmosphere layers", allowedGameStates = AllowedGameStates.Playing)]
        private static void VerifyAtmosphereLayers()
        {
            string[] tags = { "RBU_LowAtmosphere", "RBU_MidAtmosphere", "RBU_HighAtmosphere" };
            if (Find.WorldGrid == null)
            {
                ReportP1("Atmosphere layers", false, "No WorldGrid.");
                return;
            }
            bool ok = true;
            string detail = string.Empty;
            foreach (string tag in tags)
            {
                RimWorld.Planet.PlanetLayer layer;
                if (!Find.WorldGrid.TryGetLayerByTag(tag, out layer) || layer == null)
                {
                    RBULog.Error("Missing registered PlanetLayer for tag " + tag);
                    ok = false;
                    continue;
                }
                detail += tag + ":tiles=" + layer.TilesCount + ",links=" + layer.Connections.Count + "  ";
                if (layer.TilesCount <= 0 || layer.Connections.Count == 0) ok = false;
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
