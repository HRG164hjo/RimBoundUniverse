using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUTravel;

internal static class Program
{
    private static int failures;

    private static void Main()
    {
        string tempRoot = Path.Combine(AppContext.BaseDirectory, "p0data_" + Guid.NewGuid().ToString("N"));
        Verse.GenFilePaths.SaveDataFolderPath = tempRoot;
        Directory.CreateDirectory(tempRoot);
        // Headless equivalent of RBUTypeCatalogBridge loading the XML Defs.
        RBUTypeCatalog.RegisterDefaults();

        try
        {
            Verify("Seed determinism", VerifySeedDeterminism);
            Verify("External universe/system/planet round-trip", () => VerifyExternalRoundTrip());
            Verify("Atomic write rollback", VerifyAtomicRollback);
            Verify("Relation record XML round-trip", VerifyRelationRecord);
            Verify("P1 star catalog determinism", VerifyStarCatalog);
            Verify("P1 planet profile extremes", VerifyPlanetExtremes);
            Verify("P1 migration manifest round-trip", VerifyMigrationManifest);
            Verify("P1 planet profile coordinates", VerifyProfileCoordinates);
            Verify("P1 atmosphere settings defs", VerifyAtmosphereSettingsDefs);
            Verify("P1 naming rules", VerifyNamingRules);
            Verify("P1 planet summary fields", VerifyPlanetSummaryFields);
            Verify("P1 universe creation round-trip", VerifyUniverseCreationRoundTrip);
            Verify("P1 main tab and gizmo wiring", VerifyNewUiWiring);
            Verify("Setup one-shot flag reset", VerifySetupFlagReset);
            Verify("Empty universe seed allowed", VerifyEmptyUniverseSeed);
            Verify("Biome bias replaces hard single-biome override", VerifyBiomeBias);
            Verify("Visual star-system selector wiring", VerifyVisualSelectorWiring);
            Verify("v3.5 RBU_Universes folder and migration", VerifyUniverseFolderMigration);
            Verify("v3.5 full-sphere coverage and size tiers", VerifyPlanetSizes);
            Verify("v3.5 planet size XML and legacy upgrade", VerifyPlanetSizeXml);
            Verify("v3.5 faction limit configuration", VerifyFactionLimitConfig);
            Verify("v3.6 size settings apply only to new planets", VerifySizeSettingsScope);
            Verify("v3.6 vanilla baseline and size validation", VerifySizeBaseline);
            Verify("v3.7 size tiers and 9:9:5:1 weights", VerifyTierWeights);
            Verify("v3.7 faction cap removed compatibly", VerifyFactionLimitConfig);
            Verify("v3.7 permanent-enemy factions included by default", VerifyFactionDefaultParity);
            Verify("v3.8 moon tiers and 3:4:3 weights", VerifyMoonTiers);
            Verify("v3.8 moon habitability 0/34/67", VerifyMoonHabitability);
            Verify("v3.8 moon profile and file round-trip", VerifyMoonPersistence);
            Verify("v3.8 single moon shell defs and vacuum biome", VerifyMoonShellDefs);
            Verify("v3.9 type catalog defaults and fixed chance", VerifyTypeCatalogDefaults);
            Verify("v3.9 deterministic star/world type derivation", VerifyTypedDerivation);
            Verify("v3.9 tech-level fallback and faction rules", VerifyTechLevelRules);
            Verify("v3.9 type Def XML and game condition", VerifyTypeDefXml);
            Verify("v3.9 map-gen type snapshot survives reset", VerifyMapGenTypeSnapshot);
            Verify("v3.9 legacy moon layer fallback", VerifyLegacyMoonLayers);
            Verify("v3.9 UI and patch wiring", VerifyV39Wiring);
            Verify("v4.2 Odyssey biomes and research gate", VerifyOdysseyBiomes);
            Verify("v4.3 moon-star climate affinity", VerifyMoonStarAffinity);
            Verify("v4.3 Odyssey world types and affinity", VerifyLavaWorldType);
            Verify("v4.4 star-map selection reticle", VerifySelectionReticle);
            Verify("v4.4 biome isolation XML switch", VerifyBiomeIsolation);
            Verify("v4.4 moon-zone worker scope gate", VerifyMoonZoneScopeGate);
            Verify("v4.5 inspect world class fallback", VerifyInspectWorldClassFallback);
            Verify("v4.6 create-world star map 4:3", VerifyStarMapAspect);
            Verify("v4.6 universe-level navigation", VerifyUniverseNavigation);
            Verify("v4.6 inspect planet name fallback", VerifyInspectPlanetNameFallback);
            Verify("v4.7 star type tiny icons", VerifyStarTinyIcons);
            Verify("v4.7 universe focus and zoom-in", VerifyUniverseFocusZoom);
            Verify("v4.8 starbound-style universe map", VerifyStarboundUniverseMap);
            Verify("v4.8 coordinate jump and planet info", VerifyCoordinateJumpInfo);
            Verify("v4.9 star map clipping and breathing", VerifyMapClippingBreathing);
            Verify("v4.9 occupancy and universe size settings", VerifyOccupancySizeSettings);
            Verify("v4.9 editable planet sizes", VerifyEditablePlanetSizes);
            Verify("v5.0 biome distribution matches world type", VerifyBiomeDistributionSource);
            Verify("v5.0 out-of-scope biome guard", VerifyAllowedBiomeGuard);
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch (Exception) { }
        }

        Console.WriteLine(failures == 0 ? "ALL P0 CHECKS PASSED" : (failures + " P0 CHECK(S) FAILED"));
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    private static void Verify(string name, Func<bool> action)
    {
        bool ok;
        try { ok = action(); }
        catch (Exception ex) { ok = false; Console.WriteLine("  exception: " + ex); }
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        if (!ok) failures++;
    }

    private static bool VerifySeedDeterminism()
    {
        const string universeId = "U-0123456789abcdef";
        const int x = -2147483647;
        const int y = 2147483647;
        string s1 = UniverseIds.SystemId(universeId, x, y);
        string s2 = UniverseIds.SystemId(universeId, x, y);
        ulong p1 = UniverseIds.PlanetSeed(s1, 7);
        ulong p2 = UniverseIds.PlanetSeed(UniverseIds.SystemId(universeId, x, y), 7);
        ulong m1 = UniverseIds.MoonSeed(p1, 3);
        ulong m2 = UniverseIds.MoonSeed(UniverseIds.PlanetSeed(s2, 7), 3);
        Console.WriteLine("  system=" + s1 + " planet=" + p1.ToString("x16") + " moon=" + m1.ToString("x16"));
        return s1 == s2 && p1 == p2 && m1 == m2 && s1.StartsWith("S-") &&
               UniverseIds.Hash64("abc") == UniverseIds.Hash64("abc") &&
               UniverseIds.Hash64("abc") != UniverseIds.Hash64("abd");
    }

    private static bool VerifyExternalRoundTrip()
    {
        string universeId = "U-deadbeef01234567";
        string systemId = UniverseIds.SystemId(universeId, 12, -34);
        string planetId = UniverseIds.PlanetId(systemId, 2);

        UniverseDocument universe = UniverseStore.LoadOrCreate(universeId, "owner-save");
        SystemDocument system = UniverseStore.LoadOrCreateSystem(universeId, systemId, 12, -34, 4);
        PlanetDocument planet = UniverseStore.LoadOrCreatePlanet(universeId, systemId, planetId, 2);
        if (universe == null || system == null || planet == null) return false;

        universe.Revision = 42;
        universe.KnownSystems.Add(systemId);
        universe.GlobalRelations.Add(new RelationRecord("F-aaa", "F-bbb", 35, "Neutral"));
        planet.LocalRelations.Add(new RelationRecord("F-aaa", "F-ccc", -10, "Hostile"));
        planet.Visited = true;

        if (!UniverseStore.SaveUniverse(universeId, universe)) return false;
        if (!UniverseStore.SaveSystem(universeId, system)) return false;
        if (!UniverseStore.SavePlanet(universeId, planet)) return false;

        UniverseDocument universe2 = UniverseDocument.FromXml(AtomicXmlFile.Read(UniversePaths.UniverseFile(universeId)));
        SystemDocument system2 = SystemDocument.FromXml(AtomicXmlFile.Read(UniversePaths.SystemFile(universeId, systemId)));
        PlanetDocument planet2 = PlanetDocument.FromXml(AtomicXmlFile.Read(UniversePaths.PlanetFile(universeId, planetId)));

        Console.WriteLine("  files: " + UniversePaths.UniverseFile(universeId) + ", " +
                          UniversePaths.SystemFile(universeId, systemId) + ", " +
                          UniversePaths.PlanetFile(universeId, planetId));
        return universe2 != null && system2 != null && planet2 != null &&
               universe2.Revision == 42 && universe2.GlobalRelations.Count == 1 &&
               system2.PlanetIds.Count == 4 && planet2.Visited &&
               planet2.LocalRelations.Count == 1 && planet2.LocalRelations[0].Goodwill == -10 &&
               planet2.SeedString == planet.SeedString;
    }

    private static bool VerifyAtomicRollback()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "RBU_P0_Atomic_" + Guid.NewGuid().ToString("N") + ".world");
        try
        {
            XDocument first = new XDocument(new XElement("planet", new XAttribute("id", "P-first")));
            XDocument second = new XDocument(new XElement("planet", new XAttribute("id", "P-second")));
            if (!AtomicXmlFile.Write(path, first)) return false;
            if (!AtomicXmlFile.Write(path, second)) return false;
            if (!File.Exists(path + AtomicXmlFile.BackupSuffix)) return false;
            if (!AtomicXmlFile.RestoreFromBackup(path)) return false;
            XDocument restored = AtomicXmlFile.Read(path);
            return restored?.Root != null && (string)restored.Root.Attribute("id") == "P-first";
        }
        finally
        {
            TryDelete(path);
            TryDelete(path + AtomicXmlFile.BackupSuffix);
            TryDelete(path + ".tmp");
        }
    }

    private static bool VerifyRelationRecord()
    {
        RelationRecord record = new RelationRecord("F-a", "F-b", -75, "Hostile");
        XElement element = record.ToXml();
        RelationRecord back = RelationRecord.FromXml(element);
        return back != null && back.A == "F-a" && back.B == "F-b" && back.Goodwill == -75 && back.Kind == "Hostile" && back.Equals(record);
    }

    private static bool VerifyStarCatalog()
    {
        const string uid = "U-0123456789abcdef";
        string sidA = UniverseIds.SystemId(uid, -2147483647, 2147483647);
        string sidB = UniverseIds.SystemId(uid, -2147483647, 2147483647);
        PlanetProfile a = StellarCatalog.DerivePlanet(uid, sidA, 5);
        PlanetProfile b = StellarCatalog.DerivePlanet(uid, sidB, 5);
        bool same = string.Equals(sidA, sidB, StringComparison.Ordinal) &&
                    a.SeedString == b.SeedString && a.BiomePreference == b.BiomePreference &&
                    a.TemperatureOffset == b.TemperatureOffset && a.PlanetClass == b.PlanetClass &&
                    a.MoonCount == b.MoonCount && a.PlanetCoverage.Equals(b.PlanetCoverage);
        Console.WriteLine("  system=" + sidA + " biome=" + a.BiomePreference + " class=" + a.PlanetClass +
                          " temp=" + a.TemperatureOffset + " moons=" + a.MoonCount);
        return same && UniverseIds.PlanetCount(sidA) >= 1 && UniverseIds.PlanetCount(sidA) <= 7;
    }

    private static bool VerifyPlanetExtremes()
    {
        const string uid = "U-extreme-test";
        int extremeCount = 0;
        for (int i = 0; i < 64; i++)
        {
            string sid = UniverseIds.SystemId(uid, i, -i);
            for (int p = 0; p < 5; p++)
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet(uid, sid, p);
                if (Math.Abs(profile.TemperatureOffset) >= 20) extremeCount++;
                if (profile.PlanetCoverage != 1f) return false;
                if (profile.PlanetRadius < 59f || profile.PlanetRadius > 121f) return false;
                if (profile.PlanetSubdivisions < 8 || profile.PlanetSubdivisions > 10) return false;
                if (profile.MoonCount < 0 || profile.MoonCount > 2) return false;
                if (string.IsNullOrEmpty(profile.BiomePreference) || string.IsNullOrEmpty(profile.SeedString)) return false;
            }
        }
        Console.WriteLine("  extreme planets among 320: " + extremeCount);
        return extremeCount > 0 && extremeCount < 320;
    }

    private static bool VerifyMigrationManifest()
    {
        MigrationManifest m = new MigrationManifest
        {
            UniverseId = "U-manifest",
            FromPlanetId = "P-aaa",
            ToPlanetId = "P-bbb",
            FromSystemId = "S-aaa",
            ToSystemId = "S-bbb",
            TargetSaveName = "RBU_P-bbb",
            CreatedTick = 12345L,
            CreatedUtc = "2026-12-03T00:00:00Z"
        };
        m.Pawns.Add(new MigratedPawn
        {
            Guid = "pawn-1", KindDefName = "Colonist", FactionGuid = "F-player",
            FirstName = "Foo", NickName = "Bar", LastName = "Baz", Gender = "Male",
            AgeBiologicalYears = 32.5f, XenotypeDefName = "Baseline"
        });
        m.Pawns[0].Skills.Add(new MigratedSkill { DefName = "Shooting", Level = 12, Passion = "Minor" });
        m.Pawns[0].Traits.Add(new MigratedTrait { DefName = "Tough", Degree = 0 });
        m.Pawns[0].Hediffs.Add(new MigratedHediff { DefName = "Cratch", Severity = 0.3f });
        m.Pawns[0].Inventory.Add(new MigratedThing { DefName = "Silver", StackCount = 500, HitPoints = 100 });
        m.Items.Add(new MigratedThing { DefName = "Steel", StuffDefName = "", StackCount = 250, HitPoints = 100 });

        XDocument doc = new XDocument(m.ToXml());
        MigrationManifest back = MigrationManifest.FromXml(doc);
        bool ok = back != null && back.UniverseId == "U-manifest" && back.ToPlanetId == "P-bbb" &&
                  back.CreatedTick == 12345L && back.Pawns.Count == 1 && back.Items.Count == 1 &&
                  back.Pawns[0].FirstName == "Foo" && back.Pawns[0].Skills.Count == 1 &&
                  back.Pawns[0].Skills[0].Level == 12 && back.Pawns[0].Traits.Count == 1 &&
                  back.Pawns[0].Hediffs.Count == 1 && back.Pawns[0].Inventory.Count == 1 &&
                  back.Items[0].StackCount == 250 && back.Items[0].DefName == "Steel";
        Console.WriteLine("  pawns=" + (back == null ? -1 : back.Pawns.Count) +
                          " items=" + (back == null ? -1 : back.Items.Count));
        return ok;
    }

    private static bool VerifyProfileCoordinates()
    {
        const string uid = "U-coord-test";
        const int x = -2147483647;
        const int y = 2147483647;
        string sid = UniverseIds.SystemId(uid, x, y);
        PlanetProfile p = StellarCatalog.DerivePlanet(uid, sid, 4, x, y);
        XElement xml = p.ToXml();
        PlanetProfile back = PlanetProfile.FromXml(xml);
        bool ok = p.SystemX == x && p.SystemY == y && back != null &&
                  back.SystemX == x && back.SystemY == y && back.Index == 4 &&
                  back.SeedString == p.SeedString;
        Console.WriteLine("  coords=" + back?.SystemX + "," + back?.SystemY + " index=" + back?.Index);
        return ok;
    }

    private static bool VerifyAtmosphereSettingsDefs()
    {
        string path = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse/Main/Core/Defs/PlanetLayerSettingsDefs/RBU_PlanetLayerSettings.xml";
        XDocument doc = AtomicXmlFile.Read(path);
        if (doc == null || doc.Root == null) return false;
        string[] names = { "RBU_LowAtmosphereSettings", "RBU_MidAtmosphereSettings", "RBU_HighAtmosphereSettings" };
        foreach (string name in names)
        {
            XElement def = doc.Root.Elements("PlanetLayerSettingsDef")
                .FirstOrDefault(e => (string)e.Element("defName") == name);
            if (def == null || def.Element("settings") == null) return false;
        }
        return true;
    }

    private static bool VerifyNamingRules()
    {
        string sid = UniverseIds.SystemId("U-names", 7, -3);
        string system = RBUNames.SystemName(sid);
        bool ok = !string.IsNullOrEmpty(system) &&
                  string.Equals(system, RBUNames.SystemName(sid), StringComparison.Ordinal) &&
                  RBUNames.PlanetName(system, 0).EndsWith("-I", StringComparison.Ordinal) &&
                  RBUNames.PlanetName(system, 8).EndsWith("-IX", StringComparison.Ordinal) &&
                  RBUNames.MoonName(system, 3, 2).EndsWith("-IV-c", StringComparison.Ordinal) &&
                  RBUNames.ToRoman(1) == "I" && RBUNames.ToRoman(4) == "IV" &&
                  RBUNames.ToRoman(9) == "IX" && RBUNames.ToRoman(1987) == "MCMLXXXVII";
        Console.WriteLine("  " + system + " | " + RBUNames.PlanetName(system, 8) + " | " + RBUNames.MoonName(system, 3, 2));
        return ok;
    }

    private static bool VerifyPlanetSummaryFields()
    {
        const string uid = "U-summary";
        string sid = UniverseIds.SystemId(uid, 1, 2);
        PlanetProfile p = StellarCatalog.DerivePlanet(uid, sid, 1, 1, 2);
        PlanetProfile again = StellarCatalog.DerivePlanet(uid, sid, 1, 1, 2);
        XElement xml = p.ToXml();
        PlanetProfile back = PlanetProfile.FromXml(xml);
        bool ok = p.Rainfall >= 0 && p.Rainfall <= 6 &&
                  p.Population >= 0 && p.Population <= 6 &&
                  p.LandmarkDensity >= 0 && p.LandmarkDensity <= 6 &&
                  p.Pollution >= 0f && p.Pollution <= 1f &&
                  (p.MapSize == 200 || p.MapSize == 225 || p.MapSize == 250 ||
                   p.MapSize == 275 || p.MapSize == 300 || p.MapSize == 325) &&
                  !string.IsNullOrEmpty(p.BiomeDistribution) &&
                  p.Rainfall == again.Rainfall && p.MapSize == again.MapSize &&
                  back != null && back.Rainfall == p.Rainfall && back.MapSize == p.MapSize &&
                  Math.Abs(back.Pollution - p.Pollution) < 0.001f &&
                  string.Equals(back.BiomeDistribution, p.BiomeDistribution, StringComparison.Ordinal) &&
                  !string.IsNullOrEmpty(p.DisplayName) && !string.IsNullOrEmpty(p.SystemName);
        Console.WriteLine("  rain=" + p.Rainfall + " pop=" + p.Population + " landmarks=" + p.LandmarkDensity +
                          " pollution=" + p.Pollution.ToString("0.##") + " map=" + p.MapSize +
                          " biomes=" + p.BiomeDistribution);
        return ok;
    }

    private static bool VerifyUniverseCreationRoundTrip()
    {
        string uid = "U-created-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        UniverseDocument doc = UniverseStore.LoadOrCreate(uid, "save-1");
        if (doc == null) return false;
        doc.SeedText = "my-custom-seed";
        doc.Seed = UniverseIds.Hash64("RBU:USERSEED:" + doc.SeedText);
        doc.FactionDefNames.AddRange(new[] { "FactionA", "FactionB", "FactionC" });
        if (!UniverseStore.SaveUniverse(uid, doc)) return false;
        UniverseDocument back = UniverseDocument.FromXml(AtomicXmlFile.Read(UniversePaths.UniverseFile(uid)));
        bool listed = UniverseStore.ListUniverses().Any(u => u.Id == uid);
        bool ok = back != null && back.SeedText == "my-custom-seed" &&
                  back.FactionDefNames.Count == 3 && back.FactionDefNames[1] == "FactionB" &&
                  back.Seed == doc.Seed && listed;
        Console.WriteLine("  seedText=" + back?.SeedText + " factions=" + back?.FactionDefNames.Count + " listed=" + listed);
        return ok;
    }

    private static bool VerifyNewUiWiring()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string mainButton = Path.Combine(root, "Main/Core/Defs/MainButtonDefs/RBU_MainButton.xml");
        XDocument doc = AtomicXmlFile.Read(mainButton);
        if (doc == null || doc.Root == null) return false;
        bool hasDef = doc.Root.Elements("MainButtonDef").Any(e => (string)e.Element("defName") == "RBU_Universe" &&
            (string)e.Element("tabWindowClass") == "RimBoundUniverse.RBUUI.MainTabWindow_RBUUniverse");
        string dll = Path.Combine(root, "Main/Core/Assemblies/RimBoundUniverse.dll");
        bool ok = hasDef && File.Exists(dll) && new FileInfo(dll).Length > 10000;
        Console.WriteLine("  mainButtonDef=" + hasDef + " dllBytes=" + (File.Exists(dll) ? new FileInfo(dll).Length : 0));
        return ok;
    }

    private static bool VerifySetupFlagReset()
    {
        RBUUniverseSetupState.Reset();
        RBUUniverseSetupState.SetupPageShown = true;
        RBUUniverseSetupState.ChooseExisting("U-setup-flag");
        bool shownAfterChoice = RBUUniverseSetupState.SetupPageShown;
        bool completedAfterChoice = RBUUniverseSetupState.Completed;
        RBUUniverseSetupState.SetupPageShown = true;
        RBUUniverseSetupState.Consume();
        bool ok = !shownAfterChoice && completedAfterChoice &&
                  !RBUUniverseSetupState.SetupPageShown && !RBUUniverseSetupState.Completed;
        Console.WriteLine("  shownAfterChoice=" + shownAfterChoice + " completedAfterChoice=" + completedAfterChoice +
                          " shownAfterConsume=" + RBUUniverseSetupState.SetupPageShown);
        return ok;
    }

    private static bool VerifyEmptyUniverseSeed()
    {
        string emptyId = UniverseIds.NewUniverseId(string.Empty);
        UniverseDocument doc = UniverseStore.LoadOrCreate(emptyId, string.Empty);
        if (doc == null) return false;
        doc.SeedText = string.Empty;
        doc.Seed = UniverseIds.Hash64("RBU:USERSEED:" + doc.SeedText);
        if (!UniverseStore.SaveUniverse(emptyId, doc)) return false;
        UniverseDocument back = UniverseDocument.FromXml(AtomicXmlFile.Read(UniversePaths.UniverseFile(emptyId)));
        bool ok = back != null && string.IsNullOrEmpty(back.SeedText) && back.Seed == doc.Seed;
        Console.WriteLine("  emptySeedId=" + emptyId + " seed=" + back?.Seed.ToString("x16"));
        return ok;
    }

    private static bool VerifyBiomeBias()
    {
        PlanetProfile p = new PlanetProfile
        {
            BiomePreference = "TropicalRainforest",
            BiomeDistribution = "Tropical rainforest 65%, Cold bog 21%, Boreal forest 14%"
        };
        RBUWorldGenContext.Begin(p);
        double bias = RBUWorldGenContext.BiomeBias;
        RBUWorldGenContext.Reset();
        bool ok = bias > 0.0 && bias < 0.5 && RBUWorldGenContext.BiomeBias == 0.0;
        Console.WriteLine("  bias=" + bias.ToString("0.##") + " reset=" + RBUWorldGenContext.BiomeBias);
        return ok;
    }

    private static bool VerifyVisualSelectorWiring()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string flow = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_UniverseSetupFlow.cs"));
        string setup = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUUI/Page_RBUUniverseSetup.cs"));
        string world = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));
        string dllPath = Path.Combine(root, "Main/Core/Assemblies/RimBoundUniverse.dll");
        byte[] dll = File.Exists(dllPath) ? File.ReadAllBytes(dllPath) : new byte[0];
        string dllText = System.Text.Encoding.ASCII.GetString(dll);
        bool ok = flow.Contains("Patch_WindowStackAdd") &&
                  setup.Contains("WorldFactionsUIUtility.DoWindowContents") &&
                  world.Contains("RBUStarSystemView.Draw") &&
                  dllText.Contains("RBUStarSystemView");
        Console.WriteLine("  flowGate=" + flow.Contains("Patch_WindowStackAdd") +
                          " vanillaFactions=" + setup.Contains("WorldFactionsUIUtility.DoWindowContents") +
                          " starView=" + dllText.Contains("RBUStarSystemView"));
        return ok;
    }

    private static bool VerifyUniverseFolderMigration()
    {
        if (!string.Equals(Path.GetFileName(UniversePaths.Root), "RBU_Universes", StringComparison.Ordinal)) return false;
        string uid = "U-legacy-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        string legacyDir = Path.Combine(UniversePaths.LegacyRoot, uid);
        Directory.CreateDirectory(legacyDir);
        XDocument doc = new XDocument(new XElement("universe",
            new XAttribute("id", uid), new XAttribute("seed", "0"),
            new XAttribute("revision", "0"), new XAttribute("createdUtc", "2026-01-01")));
        doc.Save(Path.Combine(legacyDir, uid + ".universe"));
        int moved = UniversePaths.MigrateLegacyUniverses();
        string target = UniversePaths.UniverseFile(uid);
        bool ok = moved >= 1 && File.Exists(target) &&
                  File.Exists(Path.Combine(legacyDir, uid + ".universe"));
        Console.WriteLine("  migrated=" + moved + " target=" + target);
        return ok;
    }

    private static bool VerifyPlanetSizes()
    {
        HashSet<float> radii = new HashSet<float>();
        HashSet<int> subdivisions = new HashSet<int>();
        HashSet<string> classes = new HashSet<string>();
        for (int i = 0; i < 96; i++)
        {
            string sid = UniverseIds.SystemId("U-size", i, -i);
            for (int p = 0; p < 4; p++)
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet("U-size", sid, p);
                if (profile.PlanetCoverage != 1f) return false;
                if (profile.PlanetRadius < 59f || profile.PlanetRadius > 121f) return false;
                if (profile.PlanetSubdivisions < 8 || profile.PlanetSubdivisions > 10) return false;
                if (string.IsNullOrEmpty(profile.PlanetSizeClass)) return false;
                if (profile.SeaLevelShift < -650.01f || profile.SeaLevelShift > 300.01f) return false;
                if (profile.TerrainVariation < 119f || profile.TerrainVariation > 401f) return false;
                radii.Add(profile.PlanetRadius);
                subdivisions.Add(profile.PlanetSubdivisions);
                classes.Add(profile.PlanetSizeClass);
            }
        }
        Console.WriteLine("  radii=" + string.Join(",", radii.OrderBy(x => x)) +
                          " subdivisions=" + string.Join(",", subdivisions.OrderBy(x => x)) +
                          " classes=" + classes.Count);
        return radii.Count == 4 && radii.Contains(60f) && radii.Contains(80f) &&
               radii.Contains(100f) && radii.Contains(120f) &&
               subdivisions.Count >= 3 && classes.Count == 4;
    }

    private static bool VerifyPlanetSizeXml()
    {
        string uid = "U-sizexml";
        string sid = UniverseIds.SystemId(uid, 3, -7);
        string pid = UniverseIds.PlanetId(sid, 2);
        PlanetDocument document = UniverseStore.LoadOrCreatePlanet(uid, sid, pid, 2);
        if (document == null || document.PlanetCoverage != 1f) return false;
        PlanetDocument back = PlanetDocument.FromXml(AtomicXmlFile.Read(UniversePaths.PlanetFile(uid, pid)));
        bool ok = back != null &&
                  Math.Abs(back.PlanetRadius - document.PlanetRadius) < 0.01f &&
                  back.PlanetSubdivisions == document.PlanetSubdivisions &&
                  back.PlanetSizeClass == document.PlanetSizeClass &&
                  Math.Abs(back.SeaLevelShift - document.SeaLevelShift) < 0.01f &&
                  Math.Abs(back.TerrainVariation - document.TerrainVariation) < 0.01f &&
                  back.TerrainSeed == document.TerrainSeed;

        string legacyUid = "U-legacyplanet";
        string legacySid = UniverseIds.SystemId(legacyUid, 1, 1);
        string legacyPid = UniverseIds.PlanetId(legacySid, 0);
        UniversePaths.EnsureUniverseDirectory(legacyUid);
        XElement old = new XElement("planet",
            new XAttribute("id", legacyPid), new XAttribute("planetCoverage", "0.6"),
            new XAttribute("seedString", "old"), new XAttribute("planetIndex", "0"));
        AtomicXmlFile.Write(UniversePaths.PlanetFile(legacyUid, legacyPid), old);
        PlanetDocument upgraded = UniverseStore.LoadOrCreatePlanet(legacyUid, legacySid, legacyPid, 0);
        Console.WriteLine("  size=" + document.PlanetSizeClass + " radius=" + document.PlanetRadius +
                          " upgradedCoverage=" + (upgraded != null ? upgraded.PlanetCoverage.ToString() : "null"));
        return ok && upgraded != null && upgraded.PlanetCoverage == 1f && upgraded.PlanetRadius > 0f;
    }

    private static bool VerifyFactionLimitConfig()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string path = Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_FactionLimit.cs");
        if (!File.Exists(path)) return false;
        string text = File.ReadAllText(path);
        bool ok = text.Contains("UncapFactionCount") &&
                  text.Contains("HarmonyPriority(Priority.Last)") &&
                  text.Contains("AcceptanceReport.WasAccepted") &&
                  text.Contains("IndexOf(\"CanAddFaction\"") &&
                  text.Contains("GetNestedTypes") &&
                  text.Contains("object __instance") &&
                  text.Contains("List<FactionDef>") &&
                  !text.Contains("MaxBasicFactions") &&
                  !text.Contains("ReplaceFactionLimit");
        Console.WriteLine("  late postfix uncap with per-def cap preserved=" + ok);
        return ok;
    }

    private static bool VerifyTierWeights()
    {
        bool ok = PlanetSizeRules.Weights.Length == 4 &&
                  PlanetSizeRules.Weights[0] == 9 && PlanetSizeRules.Weights[1] == 9 &&
                  PlanetSizeRules.Weights[2] == 5 && PlanetSizeRules.Weights[3] == 1 &&
                  PlanetSizeRules.Tiers[0].Radius == 60f &&
                  PlanetSizeRules.Tiers[1].Radius == 80f &&
                  PlanetSizeRules.Tiers[2].Radius == 100f &&
                  PlanetSizeRules.Tiers[3].Radius == 120f;

        // 24:24:13:3 weighting is the expected shape over a large deterministic
        // sample; allow small sampling drift but require Huge to be rarest.
        int[] counts = new int[4];
        for (int i = 0; i < 6000; i++)
        {
            PlanetSize size = PlanetSizeRules.Legacy("weight-" + i);
            for (int t = 0; t < PlanetSizeRules.Tiers.Length; t++)
                if (size.Label == PlanetSizeRules.Tiers[t].Label) counts[t]++;
        }
        Console.WriteLine("  radii=" + string.Join("/", PlanetSizeRules.Tiers.Select(t => t.Radius.ToString("0.#"))) +
                          " weights=" + string.Join(":", PlanetSizeRules.Weights) +
                          " sample=" + string.Join("/", counts));
        ok &= counts[0] > counts[2] && counts[1] > counts[2] && counts[2] > counts[3] && counts[3] > 0;
        return ok;
    }

    private static bool VerifyFactionDefaultParity()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string path = Path.Combine(root, "Source/RimBoundUniverse/RBUUI/Page_RBUUniverseSetup.cs");
        if (!File.Exists(path)) return false;
        // Ignore XML-doc comments: they intentionally mention the old filter.
        string code = string.Join("\n", File.ReadAllLines(path).Where(
            line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        bool ok = code.Contains("startingCountAtWorldCreation <= 0") &&
                  !code.Contains("CanEverBeNonHostile") &&
                  !code.Contains("!def.displayInFactionSelection") &&
                  code.Contains("replacesFaction");
        Console.WriteLine("  vanilla default-faction parity (permanent enemies kept)=" + ok);
        return ok;
    }

    private static bool VerifySizeSettingsScope()
    {
        const string uid = "U-sizesettings";
        string sid = UniverseIds.SystemId(uid, 5, -9);
        string pid = UniverseIds.PlanetId(sid, 1);
        bool ok = true;
        try
        {
            // Fixed Small: a newly derived planet and its stored catalog agree.
            PlanetSizeRules.Configure(PlanetSizeMode.Small, new[] { true, true, true, true });
            PlanetProfile small = StellarCatalog.DerivePlanet(uid, sid, 1);
            ok &= small.PlanetRadius == 60f && small.PlanetSizeClass == "Small" && small.PlanetSubdivisions == 8;

            PlanetDocument stored = UniverseStore.LoadOrCreatePlanet(uid, sid, pid, 1);
            ok &= stored != null && Math.Abs(stored.PlanetRadius - 60f) < 0.01f;

            // Changing the setting to Vanilla must not touch the stored planet.
            PlanetSizeRules.Configure(PlanetSizeMode.Vanilla, new[] { true, true, true, true });
            PlanetProfile vanilla = StellarCatalog.DerivePlanet(uid, sid, 1);
            ok &= vanilla.PlanetRadius == 100f && vanilla.PlanetSubdivisions == 10;
            PlanetDocument reread = UniverseStore.LoadPlanetIfExists(uid, pid);
            ok &= reread != null && Math.Abs(reread.PlanetRadius - 60f) < 0.01f &&
                  reread.PlanetSizeClass == "Small";

            // A different, not-yet-catalogued planet does get the new setting.
            string newPid = UniverseIds.PlanetId(sid, 2);
            PlanetDocument newDoc = UniverseStore.LoadOrCreatePlanet(uid, sid, newPid, 2);
            ok &= newDoc != null && Math.Abs(newDoc.PlanetRadius - 100f) < 0.01f &&
                  newDoc.PlanetSizeClass == "Vanilla";

            // Random mode restricted to Huge only.
            PlanetSizeRules.Configure(PlanetSizeMode.Random, new[] { false, false, false, true });
            PlanetProfile huge = StellarCatalog.DerivePlanet(uid, sid, 3);
            ok &= huge.PlanetRadius == 120f && huge.PlanetSizeClass == "Huge";

            // Legacy upgrade is fixed-hash based, independent of the current mode.
            string legacyPid = UniverseIds.PlanetId(sid, 4);
            UniversePaths.EnsureUniverseDirectory(uid);
            XElement legacy = new XElement("planet", new XAttribute("id", legacyPid),
                new XAttribute("planetCoverage", "0.5"), new XAttribute("seedString", "legacy"));
            AtomicXmlFile.Write(UniversePaths.PlanetFile(uid, legacyPid), legacy);
            PlanetDocument upgraded = UniverseStore.LoadOrCreatePlanet(uid, sid, legacyPid, 4);
            float legacyRadius = PlanetSizeRules.Legacy(legacyPid).Radius;
            ok &= upgraded != null && Math.Abs(upgraded.PlanetRadius - legacyRadius) < 0.01f;

            Console.WriteLine("  stored=" + reread.PlanetSizeClass + " new=" + newDoc.PlanetSizeClass +
                              " legacy=" + (upgraded != null ? upgraded.PlanetSizeClass : "null"));
        }
        finally
        {
            PlanetSizeRules.Reset();
        }
        return ok;
    }

    private static bool VerifySizeBaseline()
    {
        bool ok = PlanetSizeRules.VanillaRadius == 100f &&
                  PlanetSizeRules.VanillaSubdivisions == 10 &&
                  PlanetSizeRules.VanillaOrbitRadius == 130f &&
                  PlanetSizeRules.VanillaOrbitSubdivisions == 5 &&
                  PlanetSizeRules.VanillaSize.ApproxTiles == 590490;
        try
        {
            ok &= PlanetSizeRules.Tiers[0].ApproxTiles == 65610 &&
                  PlanetSizeRules.Tiers[1].ApproxTiles == 196830 &&
                  PlanetSizeRules.Tiers[2].ApproxTiles == 590490;

            // Invalid mode and no enabled tier must fall back safely.
            PlanetSizeRules.Configure((PlanetSizeMode)99, new[] { false, false, false, false });
            ok &= PlanetSizeRules.Mode == PlanetSizeMode.Random && PlanetSizeRules.IsEnabled(1);
            PlanetProfile fallback = StellarCatalog.DerivePlanet("U-fallback", "S-fallback", 0);
            ok &= fallback.PlanetRadius > 0f;
        }
        finally
        {
            PlanetSizeRules.Reset();
        }
        Console.WriteLine("  vanilla=" + PlanetSizeRules.VanillaSize + " tiles=" + PlanetSizeRules.VanillaSize.ApproxTiles);
        return ok;
    }

    private static bool VerifyMoonTiers()
    {
        bool ok = MoonSizeRules.Tiers.Length == 3 &&
                  MoonSizeRules.Tiers[0].Radius == 40f && MoonSizeRules.Tiers[0].Subdivisions == 7 &&
                  MoonSizeRules.Tiers[1].Radius == 50f && MoonSizeRules.Tiers[1].Subdivisions == 8 &&
                  MoonSizeRules.Tiers[2].Radius == 60f && MoonSizeRules.Tiers[2].Subdivisions == 9 &&
                  MoonSizeRules.Weights.Length == 3 &&
                  MoonSizeRules.Weights[0] == 3 && MoonSizeRules.Weights[1] == 4 && MoonSizeRules.Weights[2] == 3;
        int[] counts = new int[3];
        for (int i = 0; i < 6000; i++)
        {
            PlanetSize size = MoonSizeRules.Pick("moon-size-" + i);
            for (int t = 0; t < MoonSizeRules.Tiers.Length; t++)
                if (size.Label == MoonSizeRules.Tiers[t].Label) counts[t]++;
        }
        Console.WriteLine("  radii=" + string.Join("/", MoonSizeRules.Tiers.Select(t => t.Radius.ToString("0.#"))) +
                          " tiles=" + string.Join("/", MoonSizeRules.Tiers.Select(t => t.ApproxTiles.ToString())) +
                          " weights=" + string.Join(":", MoonSizeRules.Weights) +
                          " sample=" + string.Join("/", counts));
        ok &= counts[1] > counts[0] && counts[1] > counts[2] && counts[0] > 0 && counts[2] > 0;
        return ok;
    }

    private static bool VerifyMoonHabitability()
    {
        int[] total = new int[3];
        int[] habitable = new int[3];
        for (int i = 0; i < 4000; i++)
        {
            string id = "moon-hab-" + i;
            PlanetSize size = MoonSizeRules.Pick(id);
            int t = size.Label == MoonSizeRules.Tiers[0].Label ? 0 :
                    size.Label == MoonSizeRules.Tiers[1].Label ? 1 : 2;
            total[t]++;
            bool h = MoonSizeRules.IsHabitable(id, size.Label);
            if (t == 0 && h) return false;
            if (h) habitable[t]++;
        }
        double medium = total[1] > 0 ? (double)habitable[1] / total[1] : 0.0;
        double large = total[2] > 0 ? (double)habitable[2] / total[2] : 0.0;
        Console.WriteLine("  small=" + habitable[0] + "/" + total[0] +
                          " medium=" + medium.ToString("0.###") +
                          " large=" + large.ToString("0.###"));
        return total[1] > 0 && total[2] > 0 && medium > 0.27 && medium < 0.41 &&
               large > 0.60 && large < 0.74;
    }

    private static bool VerifyMoonPersistence()
    {
        string uid = "U-moon-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        string sid = UniverseIds.SystemId(uid, 3, -4);
        MoonProfile profile = StellarCatalog.DeriveMoon(uid, sid, 2, 0, 3, -4);
        if (!profile.MoonId.StartsWith("M-", StringComparison.Ordinal)) return false;
        if (UniverseStore.LoadOrCreateMoon(uid, sid, profile.MoonId, 0, profile) == null) return false;

        string path = UniversePaths.MoonFile(uid, profile.MoonId);
        MoonDocument back = MoonDocument.FromXml(AtomicXmlFile.Read(path));
        bool ok = back != null &&
                  Math.Abs(back.PlanetRadius - profile.Radius) < 0.01f &&
                  back.PlanetSubdivisions == profile.Subdivisions &&
                  back.PlanetSizeClass == profile.SizeClass &&
                  back.Habitable == profile.Habitable &&
                  back.SeedString == profile.SeedString &&
                  back.BiomePreference == profile.BiomePreference &&
                  back.MoonIndex == 0 &&
                  string.Equals(back.DisplayName, profile.DisplayName, StringComparison.Ordinal);
        back.Visited = true;
        ok &= UniverseStore.SaveMoon(uid, back);
        MoonDocument reread = UniverseStore.LoadMoonIfExists(uid, profile.MoonId);
        ok &= reread != null && reread.Visited;
        Console.WriteLine("  id=" + profile.MoonId + " " + profile.SizeClass +
                          " habitable=" + profile.Habitable + " biome=" + profile.BiomePreference);
        return ok;
    }

    private static bool VerifyMoonShellDefs()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        XDocument layers = AtomicXmlFile.Read(Path.Combine(root, "Main/Core/Defs/PlanetLayerDefs/RBU_PlanetLayers.xml"));
        XDocument settings = AtomicXmlFile.Read(Path.Combine(root, "Main/Core/Defs/PlanetLayerSettingsDefs/RBU_PlanetLayerSettings.xml"));
        XDocument biomes = AtomicXmlFile.Read(Path.Combine(root, "Main/Core/Defs/BiomeDefs/RBU_Biomes.xml"));
        XDocument terrains = AtomicXmlFile.Read(Path.Combine(root, "Main/Core/Defs/TerrainDefs/RBU_Terrain.xml"));
        if (layers == null || settings == null || biomes == null || terrains == null) return false;
        Func<XDocument, string, bool> hasDef = (doc, name) =>
            doc.Root.Elements().Any(e => (string)e.Element("defName") == name);
        bool lunarZones = hasDef(biomes, "RBU_RockyMoonZone") &&
                          hasDef(biomes, "RBU_SoilyMoonZone") &&
                          hasDef(biomes, "RBU_SandyMoonZone") &&
                          !hasDef(biomes, "RBU_VacuumRegolith");
        bool defs = hasDef(layers, "RBU_Atmosphere") && hasDef(layers, "RBU_VacuumAtmosphere") &&
                    hasDef(settings, "RBU_MoonAtmosphereSettings") &&
                    hasDef(settings, "RBU_MoonVacuumSettings") && lunarZones;
        string biomeText = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/BiomeDefs/RBU_Biomes.xml"));
        string worker = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUMapGen/BiomeWorker_RBUMoonZone.cs"));
        string injector = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_PlanetLayers.cs"));
        string gen = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_WorldGeneration.cs"));
        bool vacstone = biomeText.Contains("<terrain>Vacstone_Rough</terrain>") &&
                        biomeText.Contains("<li>Vacstone</li>") &&
                        !biomeText.Contains("RBU_Regolith") &&
                        !hasDef(terrains, "RBU_Regolith") && !hasDef(terrains, "RBU_RegolithFine");
        bool ok = defs && vacstone && biomeText.Contains("<inVacuum>true</inVacuum>") &&
                  biomeText.Contains("BiomeWorker_RBUMoonZone") &&
                  worker.Contains("RBU_VacuumAtmosphere") &&
                  injector.Contains("RequiredPlanetLayers") &&
                  (injector.Contains("BeginMoon") || injector.Contains("RBUWorldGenContext.Vacuum")) &&
                  gen.Contains("MoonSizeRules.VacuumBiome") && gen.Contains("RBUWorldGenContext.Vacuum");
        Console.WriteLine("  moonShellDefs=" + defs + " lunarZones=" + lunarZones +
                          " vacstone=" + vacstone +
                          " dynamicLayerChain=" + injector.Contains("RequiredPlanetLayers"));
        return ok;
    }

    private static bool VerifyTypeCatalogDefaults()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string[] starNames =
        {
            "RBU_Star_Gentle", "RBU_Star_Temperate", "RBU_Star_Radioactive",
            "RBU_Star_Frozen", "RBU_Star_Fiery", "RBU_Star_Dark"
        };
        string[] worldNames =
        {
            "RBU_World_Temperate", "RBU_World_Oceanic", "RBU_World_Arid", "RBU_World_Frozen",
            "RBU_World_Volcanic", "RBU_World_Radioactive", "RBU_World_Barren",
            "RBU_Moon_Temperate", "RBU_Moon_Vacuum"
        };
        foreach (string name in starNames)
            if (RBUTypeCatalog.ResolveStar(name) == null) return false;
        foreach (string name in worldNames)
            if (RBUTypeCatalog.ResolveWorld(name) == null) return false;

        RBUStarTypeData dark = RBUTypeCatalog.ResolveStar("RBU_Star_Dark");
        RBUStarTypeData radioactive = RBUTypeCatalog.ResolveStar("RBU_Star_Radioactive");
        RBUStarTypeData gentle = RBUTypeCatalog.ResolveStar("RBU_Star_Gentle");
        bool ok = dark != null && dark.Dark && dark.LightGlow == 0f &&
                  radioactive != null && Math.Abs(radioactive.Pollution - 0.95f) < 0.001f &&
                  gentle != null && gentle.SelectionWeight == 30f &&
                  gentle.SelectionWeight > dark.SelectionWeight;
        foreach (string name in starNames)
        {
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(name);
            ok &= star != null && star.AllowedWorldTypes.Count > 0 &&
                  Math.Abs(star.EffectiveFixedWorldTypeChance - 1f) < 0.001f;
        }

        HashSet<string> picked = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 3000; i++)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar("S-catalog-" + i);
            if (star == null) return false;
            picked.Add(star.DefName);
        }
        ok &= picked.Count == starNames.Length;

        string starXml = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/RBUDefs/RBU_StarTypes.xml"));
        int colorCount = 0;
        for (int i = 0; (i = starXml.IndexOf("<iconColor>", i, StringComparison.Ordinal)) >= 0; i += 11) colorCount++;
        bool starIcons = colorCount == 6 &&
                         !starXml.Contains("starColorR") && !starXml.Contains("starColorG") &&
                         !starXml.Contains("starColorB") &&
                         starXml.Contains("<iconPath>stars/gentlestar</iconPath>") &&
                         starXml.Contains("<iconPath>stars/temperatestar</iconPath>") &&
                         starXml.Contains("<iconPath>stars/radioactivestar</iconPath>") &&
                         starXml.Contains("<iconPath>stars/frozenstar</iconPath>") &&
                         starXml.Contains("<iconPath>stars/fireystar</iconPath>") &&
                         starXml.Contains("<iconPath>stars/darkstar</iconPath>");
        foreach (string name in starNames)
        {
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(name);
            starIcons &= star != null && star.IconR == 1f && star.IconG == 1f &&
                         star.IconB == 1f && star.IconA == 1f;
        }
        ok &= starIcons;

        string sid = UniverseIds.SystemId("U-fixedchance", 1, 1);
        RBUStarTypeData probe = RBUTypeCatalog.ResolveStar("RBU_Star_Gentle");
        float original = probe.FixedWorldTypeChance;
        try
        {
            ok &= RBUTypeCatalog.PickWorld(sid, 0, probe, RBUWorldKind.Planet) != null;
            probe.FixedWorldTypeChance = 0f;
            ok &= RBUTypeCatalog.PickWorld(sid, 0, probe, RBUWorldKind.Planet) == null;
        }
        finally { probe.FixedWorldTypeChance = original; }

        RBUWorldTypeData vacuumMoon = RBUTypeCatalog.ResolveWorld("RBU_Moon_Vacuum");
        RBUWorldTypeData habitableMoon = RBUTypeCatalog.ResolveWorld("RBU_Moon_Temperate");
        bool lunarBiomes = vacuumMoon != null && vacuumMoon.AllowedBiomes.Count == 2 &&
            vacuumMoon.AllowedBiomes.Any(b => b.DefName == "RBU_RockyMoonZone" && b.Weight == 6f) &&
            vacuumMoon.AllowedBiomes.Any(b => b.DefName == "RBU_SandyMoonZone" && b.Weight == 4f) &&
            habitableMoon != null && habitableMoon.AllowedBiomes.Count == 5 &&
            habitableMoon.AllowedBiomes.Any(b => b.DefName == "RBU_SoilyMoonZone" && b.Weight == 2f) &&
            habitableMoon.AllowedBiomes.Any(b => b.DefName == "RBU_SandyMoonZone" && b.Weight == 1f);
        HashSet<string> pickedVacuum = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 500; i++)
            pickedVacuum.Add(RBUTypeCatalog.PickBiome(vacuumMoon, UniverseIds.Hash64("RBU:BIOMECHECK:" + i), 0));
        lunarBiomes &= pickedVacuum.SetEquals(new[] { "RBU_RockyMoonZone", "RBU_SandyMoonZone" });
        ok &= lunarBiomes;

        int iconChannels = 0;
        foreach (string name in starNames)
        {
            RBUStarTypeData star = RBUTypeCatalog.ResolveStar(name);
            if (star != null && star.IconR == 1f && star.IconG == 1f && star.IconB == 1f && star.IconA == 1f) iconChannels++;
        }
        Console.WriteLine("  stars=" + picked.Count + " worlds=" + worldNames.Length +
                          " darkGlow=" + dark.LightGlow + " radioPollution=" + radioactive.Pollution +
                          " lunarBiomes=" + lunarBiomes + " starIcons=" + starIcons +
                          " colorCount=" + colorCount + " iconChannels=" + iconChannels);
        return ok;
    }

    private static bool VerifyTypedDerivation()
    {
        const string uid = "U-typed";
        for (int i = 0; i < 120; i++)
        {
            string sid = UniverseIds.SystemId(uid, i, -i);
            for (int p = 0; p < 4; p++)
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet(uid, sid, p, i, -i);
                RBUStarTypeData star = RBUTypeCatalog.ResolveStar(profile.StarTypeDefName);
                RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(profile.WorldTypeDefName);
                if (star == null || world == null) return false;
                if (profile.Rainfall < 0 || profile.Rainfall > 6 ||
                    profile.TemperatureSetting < 0 || profile.TemperatureSetting > 6) return false;
                if (profile.Pollution < 0f || profile.Pollution > 1f) return false;
                bool biomeAllowed = world.AllowedBiomes.Any(b =>
                    string.Equals(b.DefName, profile.BiomePreference, StringComparison.Ordinal));
                if (!biomeAllowed || world.BannedBiomes.Contains(profile.BiomePreference)) return false;

                XElement xml = profile.ToXml();
                PlanetProfile back = PlanetProfile.FromXml(xml);
                if (back == null || back.StarTypeDefName != profile.StarTypeDefName ||
                    back.WorldTypeDefName != profile.WorldTypeDefName) return false;
            }
        }

        string msid = UniverseIds.SystemId(uid, 7, -7);
        for (int m = 0; m < 12; m++)
        {
            MoonProfile moon = StellarCatalog.DeriveMoon(uid, msid, 1, m, 7, -7);
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(moon.WorldTypeDefName);
            if (world == null) return false;
            if (!moon.Habitable && !string.Equals(world.DefName, "RBU_Moon_Vacuum", StringComparison.Ordinal)) return false;
            if (!moon.Habitable && moon.BiomePreference != "RBU_RockyMoonZone" &&
                moon.BiomePreference != "RBU_SandyMoonZone") return false;
            bool moonBiomeAllowed = false;
            for (int b = 0; b < world.AllowedBiomes.Count; b++)
            {
                if (string.Equals(world.AllowedBiomes[b].DefName, moon.BiomePreference, StringComparison.Ordinal))
                {
                    moonBiomeAllowed = true;
                    break;
                }
            }
            if (!moonBiomeAllowed) return false;
            if (moon.Pollution < 0f || moon.Pollution > 1f) return false;
            XElement xml = moon.ToXml();
            MoonProfile back = MoonProfile.FromXml(xml);
            if (back == null || back.StarTypeDefName != moon.StarTypeDefName ||
                back.WorldTypeDefName != moon.WorldTypeDefName) return false;
        }
        Console.WriteLine("  planet/moon type fields persisted from 480 derivations");
        return true;
    }

    private static bool VerifyTechLevelRules()
    {
        RBUWorldTypeData world = new RBUWorldTypeData();
        bool ok = world.EffectiveMinTechLevel == RBUTechLevel.Animal;
        world.MinTechLevelHabitat = null;
        ok &= world.EffectiveMinTechLevel == RBUTechLevel.Archotech;
        world.MinTechLevelHabitat = RBUTechLevel.Undefined;
        ok &= world.EffectiveMinTechLevel == RBUTechLevel.Animal;
        world.MinTechLevelHabitat = RBUTechLevel.Spacer;
        ok &= world.EffectiveMinTechLevel == RBUTechLevel.Spacer;

        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string rules = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/RBUFactionRules.cs"));
        ok &= rules.Contains("forced wins") &&
              rules.Contains("IsStoryForced") &&
              rules.Contains("requiredCountAtGameStart") &&
              rules.Contains("if (forced) return true;") &&
              rules.Contains("if (disallowed) return false;");
        Console.WriteLine("  null=Archotech undefined=Animal forced-wins=" + rules.Contains("forced wins"));
        return ok;
    }

    private static bool VerifyOdysseyBiomes()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string loadPath = Path.Combine(root, "LoadFolders.xml");
        string biomePath = Path.Combine(root, "Main/Odyssey/Defs/BiomeDefs/RBU_BiomesOdyssey.xml");
        if (!File.Exists(loadPath) || !File.Exists(biomePath)) return false;
        if (!File.ReadAllText(loadPath).Contains("ludeon.rimworld.odyssey")) return false;

        XDocument doc = XDocument.Load(biomePath);
        string[] names = { "RBU_LavaOcean", "RBU_ToxicOcean", "RBU_ToxicLake", "RBU_Garden" };
        foreach (string name in names)
        {
            if (!doc.Root.Elements("BiomeDef").Any(e => (string)e.Element("defName") == name)) return false;
        }
        string text = File.ReadAllText(biomePath);
        foreach (string token in new[] { "LavaDeep", "CooledLava", "VolcanicRock", "ToxicWaterDeep",
                     "ToxicWaterOceanDeep", "ToxicWaterShallow", "ToxicWaterOceanShallow", "HotSpring",
                     "SoilRich", "Mud", "Soil", "RBU_ResearchGatedBiome" })
        {
            if (!text.Contains(token)) return false;
        }
        if (text.Contains("RBU_Regolith")) return false;

        string patch = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_TerrainUnlocking.cs"));
        bool gate = patch.Contains("GateOf") && patch.Contains("IsProblemTile") && patch.Contains("map.Biome");
        string gateSrc = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUDefs/RBU_ResearchGatedBiome.cs"));
        gate &= gateSrc.Contains("requirePassibility") && gateSrc.Contains("requireHabitat");

        RBUTypeCatalog.RegisterDefaults();
        RBUWorldTypeData temperate = RBUTypeCatalog.ResolveWorld("RBU_World_Temperate");
        RBUWorldTypeData oceanic = RBUTypeCatalog.ResolveWorld("RBU_World_Oceanic");
        RBUWorldTypeData radioactive = RBUTypeCatalog.ResolveWorld("RBU_World_Radioactive");
        bool prefs = temperate != null && temperate.AllowedBiomes.Any(b => b.DefName == "RBU_Garden") &&
                     oceanic != null && oceanic.AllowedBiomes.Any(b => b.DefName == "RBU_Garden") &&
                     radioactive != null && radioactive.AllowedBiomes.Any(b => b.DefName == "RBU_ToxicOcean") &&
                     radioactive.AllowedBiomes.Any(b => b.DefName == "RBU_ToxicLake");

        string worldXml = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/RBUDefs/RBU_WorldTypes.xml"));
        bool xmlPrefs = worldXml.Contains("<def>RBU_Garden</def>") &&
                        worldXml.Contains("<def>RBU_ToxicOcean</def>") &&
                        worldXml.Contains("<def>RBU_ToxicLake</def>");
        bool workers = File.Exists(Path.Combine(root, "Source/RimBoundUniverse/RBUMapGen/BiomeWorker_RBULavaOcean.cs")) &&
                       File.Exists(Path.Combine(root, "Source/RimBoundUniverse/RBUMapGen/BiomeWorker_RBUToxic.cs"));

        Console.WriteLine("  odysseyDefs=" + names.Length + " gate=" + gate + " prefs=" + prefs +
                          " xmlPrefs=" + xmlPrefs + " workers=" + workers);
        return gate && prefs && xmlPrefs && workers;
    }

    private static bool VerifyTypeDefXml()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string defRoot = Path.Combine(root, "Main/Core/Defs");
        string[] files = Directory.GetFiles(defRoot, "*.xml", SearchOption.AllDirectories);
        foreach (string file in files)
        {
            try { XDocument.Load(file); }
            catch (Exception ex) { Console.WriteLine("  bad XML " + file + ": " + ex.Message); return false; }
        }

        string starPath = Path.Combine(defRoot, "RBUDefs/RBU_StarTypes.xml");
        string worldPath = Path.Combine(defRoot, "RBUDefs/RBU_WorldTypes.xml");
        XDocument starsDoc = XDocument.Load(starPath);
        XDocument worldsDoc = XDocument.Load(worldPath);
        int stars = starsDoc.Root.Elements().Count(e => e.Name.LocalName.EndsWith(".RBU_StarTypeDef"));
        int worlds = worldsDoc.Root.Elements().Count(e => e.Name.LocalName.EndsWith(".RBU_WorldTypeDef"));
        string text = File.ReadAllText(starPath) + File.ReadAllText(worldPath);
        bool ok = stars == 6 && worlds >= 9 &&
                  text.Contains("<minTechLevelHabitat IsNull=\"True\" />") &&
                  text.Contains("<requiredPlanetLayers>") &&
                  !text.Contains("<def>Wasteland</def>") &&
                  !text.Contains("<def>Swamp</def>");

        XDocument conditions = XDocument.Load(Path.Combine(defRoot, "GameConditionDefs/RBU_GameConditions.xml"));
        bool darkCondition = conditions.Root.Elements("GameConditionDef").Any(e =>
            (string)e.Element("defName") == "RBU_DarkStar" &&
            (string)e.Element("conditionClass") == "RimBoundUniverse.RBUDefs.GameCondition_RBUDark");
        Console.WriteLine("  defXmlFiles=" + files.Length + " stars=" + stars + " worlds=" + worlds +
                          " darkCondition=" + darkCondition);
        return ok && darkCondition;
    }

    private static bool VerifyMapGenTypeSnapshot()
    {
        RBUWorldGenContext.Reset();
        PlanetProfile profile = new PlanetProfile
        {
            PlanetId = "P-snapshot",
            SeedString = "snapshot-seed",
            StarTypeDefName = "RBU_Star_Dark",
            WorldTypeDefName = "RBU_World_Barren",
            Rainfall = 3,
            TemperatureSetting = 3,
            Pollution = 0.5f,
            BiomePreference = "ExtremeDesert"
        };
        RBUWorldGenContext.Begin(profile);
        bool ok = RBUWorldGenContext.Active &&
                  RBUWorldGenContext.MapGenStarTypeDefName == "RBU_Star_Dark" &&
                  RBUWorldGenContext.MapGenWorldTypeDefName == "RBU_World_Barren";
        RBUWorldGenContext.Reset();
        ok &= !RBUWorldGenContext.Active && RBUWorldGenContext.MapGenTypePending &&
              RBUWorldGenContext.MapGenStarTypeDefName == "RBU_Star_Dark" &&
              RBUWorldGenContext.MapGenWorldTypeDefName == "RBU_World_Barren";
        bool consumed = RBUWorldGenContext.ConsumeMapGenTypePending();
        ok &= consumed && !RBUWorldGenContext.MapGenTypePending &&
              !RBUWorldGenContext.ConsumeMapGenTypePending();
        Console.WriteLine("  snapshot=" + RBUWorldGenContext.MapGenStarTypeDefName +
                          " pendingAfterReset=" + consumed);
        return ok;
    }

    private static bool VerifyLegacyMoonLayers()
    {
        MoonProfile moon = new MoonProfile
        {
            MoonId = "M-layers",
            SeedString = "moon-seed",
            Habitable = false,
            Radius = 40f,
            Subdivisions = 7,
            BiomePreference = "RBU_VacuumRegolith"
        };
        RBUWorldGenContext.Begin(moon);
        List<string> vacuum = new List<string>(RBUWorldGenContext.RequiredPlanetLayers);
        RBUWorldGenContext.Reset();

        moon.Habitable = true;
        moon.BiomePreference = "TemperateForest";
        RBUWorldGenContext.Begin(moon);
        List<string> habitable = new List<string>(RBUWorldGenContext.RequiredPlanetLayers);
        RBUWorldGenContext.Reset();

        bool ok = vacuum.SequenceEqual(new[] { "Surface", "RBU_VacuumShell", "Orbit" }) &&
                  habitable.SequenceEqual(new[] { "Surface", "RBU_MoonAtmosphere", "Orbit" });
        Console.WriteLine("  vacuum=" + string.Join(">", vacuum) + " habitable=" + string.Join(">", habitable));
        return ok;
    }

    private static bool VerifyV39Wiring()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string inspect = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_InspectPlanet.cs"));
        string starMap = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));
        string page = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));
        string injector = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/RBUWorldConditionInjector.cs"));
        string layers = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_PlanetLayers.cs"));
        bool ok = inspect.Contains("WITab_Planet") && inspect.Contains("World class:") &&
                  starMap.Contains("ContentFinder<Texture2D>.Get") && starMap.Contains("IconRadius") &&
                  page.Contains("StarLabel()") && page.Contains("ShownPollution()") &&
                  injector.Contains("MapGenStarTypeDefName") && injector.Contains("RBU_DarkStar") &&
                  layers.Contains("RequiredPlanetLayers");
        Console.WriteLine("  inspect=" + inspect.Contains("World class:") +
                          " iconFallback=" + starMap.Contains("ContentFinder<Texture2D>.Get") +
                          " conditionSnapshot=" + injector.Contains("MapGenStarTypeDefName"));
        return ok;
    }

    private static bool VerifyMoonStarAffinity()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // All three v4.3 habitable moons must be registered in the Verse-free catalog.
        string[] moons = { "RBU_Moon_Tropical", "RBU_Moon_Arid", "RBU_Moon_Cold" };
        foreach (string name in moons)
        {
            RBUWorldTypeData data = RBUTypeCatalog.ResolveWorld(name);
            if (data == null || data.WorldKind != RBUWorldKind.Moon || !data.Habitable ||
                data.AllowedBiomes.Count == 0) return false;
        }

        RBUWorldTypeData tropical = RBUTypeCatalog.ResolveWorld("RBU_Moon_Tropical");
        RBUWorldTypeData arid = RBUTypeCatalog.ResolveWorld("RBU_Moon_Arid");
        RBUWorldTypeData cold = RBUTypeCatalog.ResolveWorld("RBU_Moon_Cold");
        bool biomes = tropical.AllowedBiomes.Any(b => b.DefName == "TropicalRainforest") &&
                      tropical.AllowedBiomes.Any(b => b.DefName == "TropicalSwamp") &&
                      arid.AllowedBiomes.Any(b => b.DefName == "Desert") &&
                      arid.AllowedBiomes.Any(b => b.DefName == "AridShrubland") &&
                      cold.AllowedBiomes.Any(b => b.DefName == "Tundra") &&
                      cold.AllowedBiomes.Any(b => b.DefName == "ColdBog");

        // Climate affinity: wet -> Tropical, hot/dry -> Arid, cold -> Cold.
        RBUStarTypeData temperate = RBUTypeCatalog.ResolveStar("RBU_Star_Temperate");
        RBUStarTypeData fiery = RBUTypeCatalog.ResolveStar("RBU_Star_Fiery");
        RBUStarTypeData frozen = RBUTypeCatalog.ResolveStar("RBU_Star_Frozen");
        RBUStarTypeData gentle = RBUTypeCatalog.ResolveStar("RBU_Star_Gentle");
        Func<RBUStarTypeData, string, bool> allows = (star, def) => star != null &&
            star.AllowedWorldTypes.Any(e => e.DefName == def && e.Weight > 0f);
        bool affinity = allows(temperate, "RBU_Moon_Tropical") &&
                        allows(fiery, "RBU_Moon_Arid") &&
                        allows(frozen, "RBU_Moon_Cold") &&
                        allows(gentle, "RBU_Moon_Temperate");
        // Moon_Vacuum must not dominate a habitable moon's candidate pool.
        float tropicalWeight = temperate.AllowedWorldTypes
            .Where(e => e.DefName.StartsWith("RBU_Moon_", StringComparison.Ordinal))
            .Sum(e => e.Weight);
        float tropicalVacuum = temperate.AllowedWorldTypes
            .Where(e => e.DefName == "RBU_Moon_Vacuum").Sum(e => e.Weight);
        affinity &= tropicalVacuum < tropicalWeight;

        // XML mirrors the code defaults.
        string starXml = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/RBUDefs/RBU_StarTypes.xml"));
        bool xml = starXml.Contains("<def>RBU_Moon_Tropical</def>") &&
                   starXml.Contains("<def>RBU_Moon_Arid</def>") &&
                   starXml.Contains("<def>RBU_Moon_Cold</def>");

        // Deterministic derivation must actually produce each new moon type.
        HashSet<string> derived = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 2500; i++)
        {
            string sid = UniverseIds.SystemId("U-moonaffinity", i, -i);
            for (int m = 0; m < 3; m++)
            {
                MoonProfile moon = StellarCatalog.DeriveMoon("U-moonaffinity", sid, i % 5, m, i, -i);
                if (moon.Habitable) derived.Add(moon.WorldTypeDefName);
            }
        }
        bool produced = moons.All(name => derived.Contains(name));

        Console.WriteLine("  biomes=" + biomes + " affinity=" + affinity + " xml=" + xml +
                          " produced=" + string.Join("/", derived.OrderBy(x => x)));
        return biomes && affinity && xml && produced;
    }

    private static bool VerifyLavaWorldType()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // v4.3: the four Odyssey world types live under the DLC-conditional
        // folder. Each is assigned to the star whose climate matches its biomes.
        string odysseyXml = Path.Combine(root, "Main/Odyssey/Defs/RBUDefs/RBU_WorldTypeOdyssey.xml");
        if (!File.Exists(odysseyXml)) return false;
        string xml = File.ReadAllText(odysseyXml);
        string[] defs = { "RBU_World_LavaHell", "RBU_World_Grassland",
                          "RBU_World_Clouded", "RBU_World_Scarlands" };
        foreach (string def in defs)
            if (!xml.Contains("<defName>" + def + "</defName>")) return false;
        bool biomeRefs = xml.Contains("<def>LavaField</def>") &&
                         xml.Contains("<def>Grasslands</def>") &&
                         xml.Contains("<def>Glowforest</def>") &&
                         xml.Contains("<def>Scarlands</def>") &&
                         xml.Contains("<def>RBU_LavaOcean</def>");
        // Grassland + Clouded were corrected from the extreme template to
        // habitable envelopes; LavaHell/Scarlands keep the extreme one.
        bool envelopes = xml.Contains("<defName>RBU_World_Grassland</defName>") &&
                         xml.Contains("<habitable>true</habitable>") &&
                         xml.Contains("<li>RBU_Atmosphere</li>");

        string starXml = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/RBUDefs/RBU_StarTypes.xml"));
        bool affinity = starXml.Contains("<def>RBU_World_LavaHell</def>") &&
                        starXml.Contains("<def>RBU_World_Grassland</def>") &&
                        starXml.Contains("<def>RBU_World_Clouded</def>") &&
                        starXml.Contains("<def>RBU_World_Scarlands</def>");
        bool loadFolders = File.ReadAllText(Path.Combine(root, "LoadFolders.xml"))
            .Contains("Main/Odyssey");

        // Worker: lava only scores positively while RBU explicitly prefers it;
        // ordinary world generation still gets -100 (no surface pollution).
        string worker = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUMapGen/BiomeWorker_RBULavaOcean.cs"));
        bool workerOk = worker.Contains("RBUWorldGenContext.BiomePreference") &&
                        worker.Contains("RBU_LavaOcean") &&
                        worker.Contains("return -100f");

        Console.WriteLine("  defs=" + defs.Length + " biomeRefs=" + biomeRefs +
                          " envelopes=" + envelopes + " affinity=" + affinity +
                          " loadFolders=" + loadFolders + " workerOk=" + workerOk);
        return biomeRefs && envelopes && affinity && loadFolders && workerOk;
    }

    // ---------------------------------------------------------------- v4.4 ---
    private static bool VerifySelectionReticle()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string view = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));
        bool textures = view.Contains("\"ui/select\"") && view.Contains("\"ui/select0\"");
        bool blink = view.Contains("ReticleBlinkHz = 6f") && view.Contains("DrawSelectionReticle");
        bool assets = File.Exists(Path.Combine(root, "Textures/ui/select.png")) &&
                      File.Exists(Path.Combine(root, "Textures/ui/select0.png"));
        // The reticle must be drawn AFTER the body icon (on top), not behind it.
        int bodyPlanet = view.IndexOf("DrawBodyIcon(pos, size, WorldIcon", StringComparison.Ordinal);
        int reticlePlanet = view.IndexOf("if (i == selectedIndex) DrawSelectionReticle(pos)", StringComparison.Ordinal);
        bool onTop = bodyPlanet >= 0 && reticlePlanet > bodyPlanet;
        // Old green halo must be gone from the selection paths.
        bool noHalo = !view.Contains("Circle(new Color(0.55f, 1f, 0.65f, 0.35f))");
        Console.WriteLine("  textures=" + textures + " blink=" + blink + " assets=" + assets +
                          " onTop=" + onTop + " noHalo=" + noHalo);
        return textures && blink && assets && onTop && noHalo;
    }

    private static bool VerifyBiomeIsolation()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // Extension + shared utility exist and gate on the active WorldType.
        string ext = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUDefs/RBU_BiomeIsolation.cs"));
        bool utility = ext.Contains("class RBU_BiomeIsolation : DefModExtension") &&
                       ext.Contains("restrictToDeclaredWorldTypes") &&
                       ext.Contains("class RBU_BiomeIsolationUtility") &&
                       ext.Contains("IsAllowedNow") && ext.Contains("AllowedBiomes") &&
                       ext.Contains("if (!RBUWorldGenContext.Active) return false");

        // Every RBU-owned biome opts in through XML; this is the adjustable switch.
        string core = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/BiomeDefs/RBU_Biomes.xml"));
        string odyssey = File.ReadAllText(Path.Combine(root, "Main/Odyssey/Defs/BiomeDefs/RBU_BiomesOdyssey.xml"));
        string switchTag = "Class=\"RimBoundUniverse.RBUDefs.RBU_BiomeIsolation\"";
        int coreSwitches = CountOccurrences(core, switchTag);
        int odysseySwitches = CountOccurrences(odyssey, switchTag);
        bool allBiomes = coreSwitches >= 3 && odysseySwitches >= 4;

        // The BiomeFrom patch enforces isolation for vanilla-worker RBU biomes.
        string patch = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUHarmony/Patch_WorldGeneration.cs"));
        bool enforced = patch.Contains("RBU_BiomeIsolationUtility.IsManaged(__result)") &&
                        patch.Contains("RBU_BiomeIsolationUtility.IsAllowedNow(__result)");

        Console.WriteLine("  utility=" + utility + " coreSwitches=" + coreSwitches +
                          " odysseySwitches=" + odysseySwitches + " allBiomes=" + allBiomes +
                          " enforced=" + enforced);
        return utility && allBiomes && enforced;
    }

    private static bool VerifyMoonZoneScopeGate()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string worker = File.ReadAllText(Path.Combine(root, "Source/RimBoundUniverse/RBUMapGen/BiomeWorker_RBUMoonZone.cs"));
        // No more unconditional 100f - the score must pass through the scope gate.
        bool gated = worker.Contains("RBU_BiomeIsolationUtility.GateScore(biome, 100f)") &&
                     !worker.Contains("return 100f;");
        bool usingExt = worker.Contains("using RimBoundUniverse.RBUDefs");

        // Grassland world declares Grasslands/Ocean/Lake at 6:3:1 and no moon zone.
        string odyssey = File.ReadAllText(Path.Combine(root, "Main/Odyssey/Defs/RBUDefs/RBU_WorldTypeOdyssey.xml"));
        int idx = odyssey.IndexOf("<defName>RBU_World_Grassland</defName>", StringComparison.Ordinal);
        int end = odyssey.IndexOf("</RimBoundUniverse.RBUDefs.RBU_WorldTypeDef>", idx, StringComparison.Ordinal);
        string block = idx >= 0 && end > idx ? odyssey.Substring(idx, end - idx) : string.Empty;
        bool grassBiomes = block.Contains("<def>Grasslands</def><weight>6</weight>") &&
                           block.Contains("<def>Ocean</def><weight>3</weight>") &&
                           block.Contains("<def>Lake</def><weight>1</weight>") &&
                           !block.Contains("MoonZone");
        Console.WriteLine("  gated=" + gated + " usingExt=" + usingExt + " grassBiomes=" + grassBiomes);
        return gated && usingExt && grassBiomes;
    }

    private static int CountOccurrences(string text, string pattern)
    {
        int count = 0, i = 0;
        while ((i = text.IndexOf(pattern, i, StringComparison.Ordinal)) >= 0)
        {
            count++;
            i += pattern.Length;
        }
        return count;
    }

    private static bool VerifyInspectWorldClassFallback()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string inspect = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUHarmony/Patch_InspectPlanet.cs"));

        // WorldClassLabel must not depend solely on the anchor document: during
        // Create World the anchor is null, so it must fall back to the snapshot.
        bool hasAnchorDoc = inspect.Contains("anchor.Moon ?? anchor.Planet");
        bool hasSnapshotFallback = inspect.Contains("RBUWorldGenContext.MapGenWorldTypeDefName");
        bool hasPlanetClassFallback = inspect.Contains("doc.PlanetClass");
        // SeedString must also survive a missing anchor.
        bool hasSeedFallback = inspect.Contains("return RBUWorldGenContext.SeedString;");
        // No early single-source return ("if (anchor == null) return \"undefined class\"").
        bool noEarlyUndefined = !inspect.Contains("if (anchor == null) return \"undefined class\"");

        // The snapshot source itself must be populated by RememberTypeData and
        // the Reset() body must not clear LastWorldTypeDefName.
        string ctx = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/RBUWorldGenContext.cs"));
        int resetStart = ctx.IndexOf("public static void Reset()", StringComparison.Ordinal);
        string resetBody = resetStart >= 0 ? ctx.Substring(resetStart, Math.Min(1500, ctx.Length - resetStart)) : string.Empty;
        bool snapshotSurvivesReset = ctx.Contains("LastWorldTypeDefName = WorldTypeDefName;") &&
                                     !resetBody.Contains("LastWorldTypeDefName = null");

        Console.WriteLine("  anchorDoc=" + hasAnchorDoc + " snapshotFallback=" + hasSnapshotFallback +
                          " planetClassFallback=" + hasPlanetClassFallback +
                          " seedFallback=" + hasSeedFallback +
                          " noEarlyUndefined=" + noEarlyUndefined +
                          " snapshotSurvivesReset=" + snapshotSurvivesReset);
        return hasAnchorDoc && hasSnapshotFallback && hasPlanetClassFallback &&
               hasSeedFallback && noEarlyUndefined && snapshotSurvivesReset;
    }

    private static bool VerifyStarMapAspect()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string page = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));

        bool aspect43 = page.Contains("float mapHeight = mapWidth * 0.75f;");
        bool derivedWidth = page.Contains("float mapWidth = main.width * 0.62f;");
        bool tallerWindow = page.Contains("new Vector2(1100f, 1000f)");
        bool noFixedHeight = !page.Contains("float mapHeight = 350f");

        Console.WriteLine("  aspect43=" + aspect43 + " derivedWidth=" + derivedWidth +
                          " tallerWindow=" + tallerWindow + " noFixedHeight=" + noFixedHeight);
        return aspect43 && derivedWidth && tallerWindow && noFixedHeight;
    }

    private static bool VerifyUniverseNavigation()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string view = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));
        string page = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));

        // Universe grid must derive every star deterministically from coordinates.
        bool drawUniverse = view.Contains("internal static void DrawUniverse(");
        bool deterministicId = view.Contains("UniverseIds.SystemId(universeId, wx, wy)");
        // v4.8: per-star name labels moved to the right-hand card (system name
        // shown there); reticle now uses the isFocus flag.
        bool namedStars = view.Contains("RBUNames.SystemName(focusSystemId)") ||
                          page.Contains("RBUNames.SystemName(focusSystemId)");
        bool reticle = view.Contains("if (isFocus) DrawSelectionReticle(pos)") ||
                       view.Contains("if (wx == focusX && wy == focusY) DrawSelectionReticle(pos)");

        // Page side: toggle, drag-to-pan, click-to-select.
        bool toggle = page.Contains("Zoom out to universe") && page.Contains("Zoom in to system");
        bool drag = page.Contains("universePan += e.delta") && page.Contains("universeDragged = true");
        bool select = page.Contains("UniverseIds.SystemId(universeId, systemX, systemY)") &&
                      page.Contains("private void SelectUniverseSystem(int x, int y)");

        Console.WriteLine("  drawUniverse=" + drawUniverse + " deterministicId=" + deterministicId +
                          " namedStars=" + namedStars + " reticle=" + reticle +
                          " toggle=" + toggle + " drag=" + drag + " select=" + select);
        return drawUniverse && deterministicId && namedStars && reticle && toggle && drag && select;
    }

    private static bool VerifyInspectPlanetNameFallback()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string inspect = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUHarmony/Patch_InspectPlanet.cs"));
        string ctx = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/RBUWorldGenContext.cs"));

        // PlanetName must fall back to the map-gen name snapshot when the anchor
        // is not yet initialised (same phase the seed/class fallbacks cover).
        bool nameFallback = inspect.Contains("RBUWorldGenContext.MapGenDisplayName");
        bool noEarlyNull = !inspect.Contains("if (anchor == null) return null;");
        // The snapshot must be captured from the profile and survive Reset().
        bool captured = ctx.Contains("LastDisplayName = DisplayName;") &&
                        ctx.Contains("DisplayName = profile.DisplayName;");
        int resetStart = ctx.IndexOf("public static void Reset()", StringComparison.Ordinal);
        string resetBody = resetStart >= 0 ? ctx.Substring(resetStart, Math.Min(1500, ctx.Length - resetStart)) : string.Empty;
        bool survivesReset = !resetBody.Contains("LastDisplayName = null");
        bool mapGenProp = ctx.Contains("public static string MapGenDisplayName");

        Console.WriteLine("  nameFallback=" + nameFallback + " noEarlyNull=" + noEarlyNull +
                          " captured=" + captured + " survivesReset=" + survivesReset +
                          " mapGenProp=" + mapGenProp);
        return nameFallback && noEarlyNull && captured && survivesReset && mapGenProp;
    }

    private static bool VerifyStarTinyIcons()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // Every StarType must declare a tiny icon, and the PNG must exist.
        string xml = File.ReadAllText(Path.Combine(root, "Main/Core/Defs/RBUDefs/RBU_StarTypes.xml"));
        string[] stars = { "gentlestar", "temperatestar", "radioactivestar",
                           "frozenstar", "fireystar", "darkstar" };
        bool xmlOk = true;
        bool filesOk = true;
        foreach (string s in stars)
        {
            xmlOk &= xml.Contains("<tinyIconPath>stars/" + s + "tiny</tinyIconPath>");
            filesOk &= File.Exists(Path.Combine(root, "Textures/stars/" + s + "tiny.png"));
        }
        int tinyCount = 0;
        int idx = 0;
        while ((idx = xml.IndexOf("<tinyIconPath>", idx, StringComparison.Ordinal)) >= 0)
        {
            tinyCount++;
            idx += 14;
        }
        bool sixTiny = tinyCount == 6;

        // Data + draw path must consume TinyIconPath with a full-icon fallback.
        string data = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/RBUTypeDefData.cs"));
        string defs = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUDefs/RBUTypeDefs.cs"));
        string view = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));
        bool fieldOk = data.Contains("public string TinyIconPath;") &&
                       defs.Contains("public string tinyIconPath;") &&
                       defs.Contains("TinyIconPath = tinyIconPath");
        bool drawOk = view.Contains("Icon(StarTinyIconPath(sid))") &&
                      view.Contains("string.IsNullOrEmpty(star.TinyIconPath) ? star.IconPath : star.TinyIconPath");

        Console.WriteLine("  xmlOk=" + xmlOk + " filesOk=" + filesOk + " sixTiny=" + sixTiny +
                          " fieldOk=" + fieldOk + " drawOk=" + drawOk);
        return xmlOk && filesOk && sixTiny && fieldOk && drawOk;
    }

    private static bool VerifyUniverseFocusZoom()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string page = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));

        // Single click focuses (reticle), double click enters within 0.4 s.
        bool focus = page.Contains("private void FocusUniverseStar(int x, int y)") &&
                     page.Contains("universeFocusX = x;") && page.Contains("universeFocusY = y;");
        bool doubleClick = page.Contains("Time.realtimeSinceStartup - universeLastClickTime <= 0.4f") &&
                           page.Contains("if (doubleClick) EnterFocusedSystem();");
        bool zoomIn = page.Contains("private void EnterFocusedSystem()") &&
                      page.Contains("SelectUniverseSystem(universeFocusX, universeFocusY)");
        bool noDirectSelect = !page.Contains("if (universeDragged) return;\n                        SelectUniverseSystem(x, y);");
        bool hint = page.Contains("Zoom in to system");

        Console.WriteLine("  focus=" + focus + " doubleClick=" + doubleClick +
                          " zoomIn=" + zoomIn + " noDirectSelect=" + noDirectSelect + " hint=" + hint);
        return focus && doubleClick && zoomIn && noDirectSelect && hint;
    }

    private static bool VerifyStarboundUniverseMap()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string view = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));

        // Scatter: deterministic jitter + occupancy from the system seed.
        // v4.9: occupancy moved to settings permille; boundary passed in per universe.
        bool jitter = view.Contains("RBU:UVIS:") && view.Contains("visual % 1000UL") &&
                      view.Contains("* UniverseCell * 0.72f") &&
                      view.Contains("(ulong)occupancyPermille");
        bool forced = view.Contains("isFocus || isCurrent");
        // Edge blank: coordinates beyond the per-universe boundary are skipped.
        bool edgeBlank = view.Contains("UniverseCoordinateLimit = UniverseSettings.DefaultCoordinateLimit") &&
                         view.Contains("wx < -coordinateLimit || wx > coordinateLimit");
        // No per-star name label on the map.
        bool noLabels = !view.Contains("RBUNames.SystemName(sid)");

        Console.WriteLine("  jitter=" + jitter + " forced=" + forced +
                          " edgeBlank=" + edgeBlank + " noLabels=" + noLabels);
        return jitter && forced && edgeBlank && noLabels;
    }

    private static bool VerifyCoordinateJumpInfo()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string page = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));

        // Coordinate jump: input fields + centre-the-map logic.
        bool fields = page.Contains("jumpXBuffer = Widgets.TextField") &&
                      page.Contains("jumpYBuffer = Widgets.TextField");
        bool jump = page.Contains("private void JumpToCoordinate()") &&
                    page.Contains("universePan = new Vector2(x - systemX, y - systemY)");
        bool clamp = page.Contains("Mathf.Clamp(x, -limit, limit)") &&
                     page.Contains("Mathf.Clamp(y, -limit, limit)");
        // Right card shows focused system name, star type and derived planets.
        bool focusName = page.Contains("RBUNames.SystemName(focusSystemId)");
        bool starType = page.Contains("RBUTypeCatalog.PickStar(focusSystemId)");
        bool planets = page.Contains("UniverseIds.PlanetCount(focusSystemId)") &&
                       page.Contains("StellarCatalog.DerivePlanet(");
        bool scroll = page.Contains("Widgets.BeginScrollView(listRect");

        Console.WriteLine("  fields=" + fields + " jump=" + jump + " clamp=" + clamp +
                          " focusName=" + focusName + " starType=" + starType +
                          " planets=" + planets + " scroll=" + scroll);
        return fields && jump && clamp && focusName && starType && planets && scroll;
    }

    private static bool VerifyMapClippingBreathing()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string view = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/RBUStarSystemView.cs"));

        bool clip = view.Contains("GUI.BeginGroup(map)") && view.Contains("GUI.EndGroup()") &&
                    view.Contains("new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f)");
        // v5.0: 0.25 Hz breathing (2*PI*0.25 rad/s).
        bool breathing = view.Contains("6.28318f * 0.25f") &&
                         view.Contains("Mathf.Sin(Time.realtimeSinceStartup * breathOmega + phase)") &&
                         view.Contains("9f * (0.9f + 0.16f * localPulse)") &&
                         view.Contains("0.78f + 0.22f * localPulse");
        bool alphaParam = view.Contains("float alpha = 1f") &&
                          view.Contains("new Color(1f, 1f, 1f, alpha)");

        Console.WriteLine("  clip=" + clip + " breathing=" + breathing + " alphaParam=" + alphaParam);
        return clip && breathing && alphaParam;
    }

    private static bool VerifyOccupancySizeSettings()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // v5.1: no StarOccupancy alias; piecewise mapping keeps 6% -> 72% and
        // maps 10% -> 100% with no saturation in the high band.
        bool noAlias;
        string settingsSrc = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/UniverseSettings.cs"));
        noAlias = !settingsSrc.Contains("public static float StarOccupancy") &&
                  !settingsSrc.Contains("DefaultStarOccupancy");
        bool defaults = UniverseSettings.DefaultStarDensity == 0.06f &&
                        Math.Abs(UniverseSettings.OccupancyFromDensity(0.06f) - 0.72f) < 0.001f &&
                        UniverseSettings.DefaultCoordinateLimit == 1000 &&
                        UniverseSettings.MinCoordinateLimit == 127 &&
                        UniverseSettings.MaxCoordinateLimit == int.MaxValue;
        // Every step in the high band must increase occupancy; 10% must hit 100%.
        bool monotonic = true;
        float prev = UniverseSettings.OccupancyFromDensity(0.06f);
        for (int i = 61; i <= 100; i++)
        {
            float cur = UniverseSettings.OccupancyFromDensity(i / 1000f);
            if (cur <= prev) monotonic = false;
            prev = cur;
        }
        bool fullRange = Math.Abs(UniverseSettings.OccupancyFromDensity(0.10f) - 1.0f) < 0.001f;
        UniverseSettings.Configure(0.08f, 5000);
        bool configured = UniverseSettings.StarDensity == 0.08f &&
                          UniverseSettings.CoordinateLimit == 5000 &&
                          Math.Abs(UniverseSettings.OccupancyFromDensity(0.08f) - 0.86f) < 0.001f;
        UniverseSettings.Configure(0.001f, 1);
        bool clamped = UniverseSettings.StarDensity == UniverseSettings.MinStarDensity &&
                       UniverseSettings.CoordinateLimit == UniverseSettings.DefaultCoordinateLimit;
        UniverseSettings.Reset();

        // UniverseDocument persists both boundary and star density.
        string store = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/UniverseStore.cs"));
        bool field = store.Contains("public int CoordinateLimit = UniverseSettings.DefaultCoordinateLimit;") &&
                     store.Contains("public float StarDensity = UniverseSettings.DefaultStarDensity;");
        bool xml = store.Contains("new XAttribute(\"coordinateLimit\"") &&
                   store.Contains("root.Attribute(\"coordinateLimit\")") &&
                   store.Contains("new XAttribute(\"starDensity\"") &&
                   store.Contains("root.Attribute(\"starDensity\")");
        bool captureAtCreate = store.Contains("CoordinateLimit = UniverseSettings.CoordinateLimit") &&
                               store.Contains("StarDensity = UniverseSettings.StarDensity");

        // Page applies the stored boundary/density to random systems, map and jumps.
        string page = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUUI/Page_RBUCreateWorld.cs"));
        bool pageUse = page.Contains("coordinateLimit = doc.CoordinateLimit;") &&
                       page.Contains("starDensity = doc.StarDensity;") &&
                       page.Contains("UniverseSettings.OccupancyFromDensity(starDensity)") &&
                       page.Contains("int limit = coordinateLimit;");

        Console.WriteLine("  noAlias=" + noAlias + " defaults=" + defaults + " monotonic=" + monotonic +
                          " fullRange=" + fullRange + " configured=" + configured + " clamped=" + clamped +
                          " field=" + field + " xml=" + xml + " captureAtCreate=" + captureAtCreate +
                          " pageUse=" + pageUse);
        return noAlias && defaults && monotonic && fullRange && configured && clamped &&
               field && xml && captureAtCreate && pageUse;
    }

    private static bool VerifyEditablePlanetSizes()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";

        // Static defaults remain immutable for legacy checks.
        bool defaultsImmutable = PlanetSizeRules.Tiers[0].Radius == 60f &&
                                 PlanetSizeRules.Tiers[3].Radius == 120f &&
                                 PlanetSizeRules.Weights[0] == 9 && PlanetSizeRules.Weights[3] == 1;

        PlanetSizeRules.ConfigureSizes(
            new[] { 44f, 80f, 100f, 120f }, new[] { 7, 9, 10, 10 }, new[] { 1, 2, 3, 4 });
        bool edited = PlanetSizeRules.Tier(0).Radius == 44f && PlanetSizeRules.Tier(0).Subdivisions == 7 &&
                      PlanetSizeRules.Weight(0) == 1 && PlanetSizeRules.Weight(3) == 4;
        // Legacy must stay on immutable defaults even after editing.
        PlanetSize legacy = PlanetSizeRules.Legacy("size-edit-test");
        bool legacyStable = legacy.Radius == 60f || legacy.Radius == 80f ||
                            legacy.Radius == 100f || legacy.Radius == 120f;
        PlanetSizeRules.Reset();
        bool reset = PlanetSizeRules.Weight(0) == 9 && PlanetSizeRules.Tier(0).Radius == 60f;

        // Settings dialog no longer shows the allow/disable checkboxes.
        string mod = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUMod.cs"));
        bool noAllow = !mod.Contains("Tiers allowed in Random mode") &&
                       !mod.Contains("AllowSmall") && !mod.Contains("AllowMedium") &&
                       !mod.Contains("AllowLarge") && !mod.Contains("AllowHuge");
        bool editableUi = mod.Contains("tierNames") && mod.Contains("listing.Slider(radii[i]") &&
                          mod.Contains("listing.Slider(weights[i]");
        bool universeSizeUi = mod.Contains("Universe size (radius on each axis)") &&
                              mod.Contains("listing.TextEntry(radiusBuffer)");

        Console.WriteLine("  defaultsImmutable=" + defaultsImmutable + " edited=" + edited +
                          " legacyStable=" + legacyStable + " reset=" + reset +
                          " noAllow=" + noAllow + " editableUi=" + editableUi +
                          " universeSizeUi=" + universeSizeUi);
        return defaultsImmutable && edited && legacyStable && reset && noAllow && editableUi && universeSizeUi;
    }

    private static bool VerifyBiomeDistributionSource()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string catalog = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/StellarCatalog.cs"));

        // Distribution must be derived AFTER ApplyTypes from the final preference
        // and world type, not from a global biome pool before type resolution.
        bool afterTypes = catalog.Contains("ApplyTypes(profile, systemId, planetIndex, seed, biomeIndex") &&
                          catalog.Contains("profile.BiomeDistribution = DeriveBiomeDistribution(seed, profile.BiomePreference, profile.WorldTypeDefName)");
        bool signature = catalog.Contains("private static string DeriveBiomeDistribution(ulong seed, string preference, string worldTypeDefName)");
        bool usesAllowed = catalog.Contains("world.AllowedBiomes") &&
                           catalog.Contains("/ total * 100f") &&
                           !catalog.Contains("BiomeLabels[second]");

        // The derived text must only name biomes the world type allows.
        // Code-default catalog (used by the headless harness) has Temperate with
        // a single TemperateForest biome; the XML-only Grassland is not present.
        RBUWorldTypeData temperate = RBUTypeCatalog.ResolveWorld("RBU_World_Temperate");
        bool derivedOk = temperate != null && temperate.AllowedBiomes.Count > 0;
        string text = StellarCatalog.PublicBiomeDistributionForTest(12345UL, temperate);
        if (derivedOk && !string.IsNullOrEmpty(text))
        {
            bool primaryShown = false;
            foreach (RBUWeightedDef entry in temperate.AllowedBiomes)
                if (text.Contains(entry.DefName + " ")) primaryShown = true;
            derivedOk = primaryShown;
            // No global-pool biome outside the allowed list should appear.
            string[] banned = { "Desert", "Tundra", "BorealForest", "TropicalRainforest" };
            foreach (string b in banned)
            {
                bool allowed = false;
                foreach (RBUWeightedDef entry in temperate.AllowedBiomes)
                    if (entry.DefName == b) allowed = true;
                if (!allowed && text.Contains(b + " ")) derivedOk = false;
            }
        }
        else derivedOk = false;

        Console.WriteLine("  afterTypes=" + afterTypes + " signature=" + signature +
                          " usesAllowed=" + usesAllowed + " derivedOk=" + derivedOk + " text=" + text);
        return afterTypes && signature && usesAllowed && derivedOk;
    }

    private static bool VerifyAllowedBiomeGuard()
    {
        string root = "C:/Applications/Steam/steamapps/common/RimWorld/Mods/RimBoundUniverse";
        string patch = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUHarmony/Patch_WorldGeneration.cs"));
        string catalog = File.ReadAllText(Path.Combine(root,
            "Source/RimBoundUniverse/RBUCore/RBUTypeCatalog.cs"));

        bool guard = patch.Contains("RBUTypeCatalog.IsAllowedBiome(worldType,") &&
                     patch.Contains("RBUTypeCatalog.PickAllowedBiomeByHash(worldType, pickHash") &&
                     patch.Contains("pick.Worker.GetScore(pick, ws, tile) > 0f");
        bool helpers = catalog.Contains("public static bool IsAllowedBiome(") &&
                       catalog.Contains("public static string PickAllowedBiomeByHash(");

        // Behaviour check: the catalog rejects biomes outside the allowed list.
        RBUWorldTypeData temperate = RBUTypeCatalog.ResolveWorld("RBU_World_Temperate");
        bool reject = temperate != null &&
                      !RBUTypeCatalog.IsAllowedBiome(temperate, "Desert") &&
                      RBUTypeCatalog.IsAllowedBiome(temperate, "TemperateForest");
        string picked = RBUTypeCatalog.PickAllowedBiomeByHash(temperate, 42UL, 0);
        bool inList = false;
        if (temperate != null)
            foreach (RBUWeightedDef entry in temperate.AllowedBiomes)
                if (entry.DefName == picked) inList = true;

        Console.WriteLine("  guard=" + guard + " helpers=" + helpers + " reject=" + reject +
                          " picked=" + picked + " inList=" + inList);
        return guard && helpers && reject && inList;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
    }
}
