using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// Replacement for the vanilla world-creation parameter page (v3.4).
    ///
    /// The player browses a Starbound-style 2D star system and clicks a planet;
    /// only the light-weight deterministic catalog profile is displayed (rainfall,
    /// biome distribution, temperature, population, landmarks, pollution, map
    /// size). The full RimWorld world is generated only when Generate is pressed.
    /// Map size and starting season remain configurable through the vanilla
    /// advanced-settings dialog.
    /// </summary>
    public sealed class Page_RBUCreateWorld : Page
    {
        private string universeId;
        private int systemX;
        private int systemY;
        private int planetIndex;
        private string systemId;
        private List<PlanetProfile> planets = new List<PlanetProfile>();
        private PlanetProfile profile;
        private int moonIndex = -1;
        private MoonProfile moonProfile;
        private float pollution;
        private string status = string.Empty;
        private int rerollCounter;
        // v4.9: boundary captured from the universe document (or settings for a
        // brand-new universe). Existing universes keep their stored value.
        private int coordinateLimit = UniverseSettings.DefaultCoordinateLimit;
        private float starDensity = UniverseSettings.DefaultStarDensity;
        // v4.6/v4.7: universe-level navigation state.
        private bool universeView;
        private Vector2 universePan;
        private bool universeDragging;
        private bool universeDragged;
        // v4.7: focused star in the universe view (reticle + Zoom-in target).
        private int universeFocusX;
        private int universeFocusY;
        private float universeLastClickTime = -1f;
        private int universeLastClickX = int.MinValue;
        private int universeLastClickY = int.MinValue;
        // v4.8: coordinate jump input + scrollable info card.
        private string jumpXBuffer = string.Empty;
        private string jumpYBuffer = string.Empty;
        private Vector2 universeInfoScroll;

        public override string PageTitle => "Create World (RBU)";

        // v4.6: taller window so the star map can use a 4:3 aspect ratio.
        public override Vector2 InitialSize => new Vector2(1100f, 1000f);

        public Page_RBUCreateWorld()
        {
            universeId = ResolveUniverseId();
            pollution = ModsConfig.BiotechActive ? 0.05f : 0f;
            // v4.9: read the universe's stored size (created by the setup page).
            UniverseDocument doc = UniverseStore.LoadOrCreate(universeId, string.Empty);
            if (doc != null)
            {
                coordinateLimit = doc.CoordinateLimit;
                starDensity = doc.StarDensity;
            }
            PickRandomSystem();
            PickPlanet(0);
        }

        private static string ResolveUniverseId()
        {
            if (RBUUniverseSetupState.Completed && !string.IsNullOrEmpty(RBUUniverseSetupState.UniverseId))
                return RBUUniverseSetupState.UniverseId;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            return anchor != null && !string.IsNullOrEmpty(anchor.UniverseId)
                ? anchor.UniverseId
                : UniverseIds.NewUniverseId(Guid.NewGuid().ToString("N"));
        }

        private void PickRandomSystem()
        {
            ulong seed = UniverseIds.Hash64("RBU:PICK:" + (universeId ?? string.Empty) + ":" + rerollCounter + ":" + DateTime.UtcNow.Ticks);
            // v4.9: random systems span the universe's configured size.
            ulong span = (ulong)((long)coordinateLimit * 2L + 1L);
            systemX = (int)(seed % span) - coordinateLimit;
            systemY = (int)((seed >> 16) % span) - coordinateLimit;
            systemId = UniverseIds.SystemId(universeId, systemX, systemY);
            RefreshPlanets();
            planetIndex = 0;
            PickPlanet(0);
        }

        private void RefreshPlanets()
        {
            planets.Clear();
            int count = Math.Max(1, UniverseIds.PlanetCount(systemId));
            for (int i = 0; i < count; i++)
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet(universeId, systemId, i, systemX, systemY);
                // A planet already in the catalog keeps its stored physical
                // size even if the size setting has changed since then.
                PlanetDocument existing = UniverseStore.LoadPlanetIfExists(
                    universeId, UniverseIds.PlanetId(systemId, i));
                if (existing != null)
                {
                    profile.PlanetRadius = existing.PlanetRadius;
                    profile.PlanetSubdivisions = existing.PlanetSubdivisions;
                    profile.PlanetSizeClass = existing.PlanetSizeClass;
                    profile.SeaLevelShift = existing.SeaLevelShift;
                    profile.TerrainVariation = existing.TerrainVariation;
                    profile.TerrainSeed = existing.TerrainSeed;
                    if (!string.IsNullOrEmpty(existing.StarTypeDefName)) profile.StarTypeDefName = existing.StarTypeDefName;
                    if (!string.IsNullOrEmpty(existing.WorldTypeDefName)) profile.WorldTypeDefName = existing.WorldTypeDefName;
                    profile.Rainfall = existing.Rainfall;
                    profile.TemperatureSetting = existing.TemperatureSetting;
                    profile.Pollution = existing.Pollution;
                }
                planets.Add(profile);
            }
        }

        private void PickPlanet(int delta)
        {
            if (planets.Count == 0) RefreshPlanets();
            int count = planets.Count;
            planetIndex = (planetIndex + delta % count + count) % count;
            profile = planets[planetIndex];
            moonIndex = -1;
            moonProfile = null;
            RBUWorldGenContext.SetPreview(profile);
            status = string.Empty;
        }

        private void PickMoon(int planet, int moon)
        {
            if (planet < 0 || planet >= planets.Count) return;
            PlanetProfile parent = planets[planet];
            if (moon < 0 || moon >= parent.MoonCount) return;
            planetIndex = planet;
            profile = parent;
            moonIndex = moon;
            moonProfile = StellarCatalog.DeriveMoon(universeId, systemId, planetIndex, moonIndex, systemX, systemY);
            MoonDocument existing = UniverseStore.LoadMoonIfExists(universeId, moonProfile.MoonId);
            if (existing != null)
            {
                // An already catalogued moon keeps its stored physical profile.
                moonProfile.Radius = existing.PlanetRadius;
                moonProfile.Subdivisions = existing.PlanetSubdivisions;
                moonProfile.SizeClass = existing.PlanetSizeClass;
                moonProfile.Habitable = existing.Habitable;
                moonProfile.BiomePreference = existing.BiomePreference;
                moonProfile.SeaLevelShift = existing.SeaLevelShift;
                moonProfile.TerrainVariation = existing.TerrainVariation;
                moonProfile.TerrainSeed = existing.TerrainSeed;
                if (!string.IsNullOrEmpty(existing.StarTypeDefName)) moonProfile.StarTypeDefName = existing.StarTypeDefName;
                if (!string.IsNullOrEmpty(existing.WorldTypeDefName)) moonProfile.WorldTypeDefName = existing.WorldTypeDefName;
                moonProfile.Rainfall = existing.Rainfall;
                moonProfile.TemperatureSetting = existing.TemperatureSetting;
                moonProfile.Pollution = existing.Pollution;
            }
            RBUWorldGenContext.SetPreview(moonProfile);
            status = string.Empty;
        }

        public override void DoWindowContents(Rect rect)
        {
            DrawPageTitle(rect);
            Rect main = GetMainRect(rect);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(main.x, main.y, main.width - 360f, 28f),
                universeView
                    ? "Universe map  -  focused: " + RBUNames.SystemName(
                        UniverseIds.SystemId(universeId, universeFocusX, universeFocusY)) +
                      "  (" + universeFocusX + ", " + universeFocusY + ")"
                    : "Star system: " + RBUNames.SystemName(systemId) +
                      "  (" + systemX + ", " + systemY + ")" + "   star=" + StarLabel());
            Text.Font = GameFont.Small;
            // v4.7: Zoom out from a star system; Zoom in (or double-click) into
            // the focused star on the universe map.
            if (Widgets.ButtonText(new Rect(main.xMax - 350f, main.y, 170f, 30f),
                    universeView ? "Zoom in to system" : "Zoom out to universe"))
            {
                if (universeView)
                {
                    EnterFocusedSystem();
                }
                else
                {
                    universeView = true;
                    universePan = Vector2.zero;
                    universeFocusX = systemX;
                    universeFocusY = systemY;
                    universeLastClickTime = -1f;
                    jumpXBuffer = systemX.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    jumpYBuffer = systemY.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    status = string.Empty;
                }
            }
            if (Widgets.ButtonText(new Rect(main.xMax - 170f, main.y, 170f, 30f), "Random system"))
            {
                rerollCounter++;
                PickRandomSystem();
                universeView = false;
            }

            float y = main.y + 38f;
            // v4.6: star map uses a 4:3 aspect ratio (was a wide 1.9:1 strip).
            // Height is derived from the map width so the ratio holds at any
            // window size; the taller InitialSize keeps the summary/buttons in view.
            float mapWidth = main.width * 0.62f;
            float mapHeight = mapWidth * 0.75f;
            Rect mapRect = new Rect(main.x, y, mapWidth, mapHeight);
            Rect infoRect = new Rect(main.x + main.width * 0.64f, y, main.width * 0.36f, mapHeight);

            if (universeView)
            {
                HandleUniverseInput(mapRect);
                RBUStarSystemView.DrawUniverse(mapRect, universeId, systemX, systemY, universePan,
                    delegate(int x, int y)
                    {
                        if (universeDragged) return;
                        FocusUniverseStar(x, y);
                    }, universeFocusX, universeFocusY, coordinateLimit,
                    UniverseSettings.OccupancyFromDensity(starDensity));
                DrawUniverseInfo(infoRect);
            }
            else
            {
                RBUStarSystemView.Draw(mapRect, systemId, planets, planetIndex, delegate(int index)
                {
                    PickPlanet(index - planetIndex);
                }, delegate(int planet, int moon)
                {
                    PickMoon(planet, moon);
                }, moonIndex);

                DrawPlanetInfo(infoRect);
            }

            y += mapHeight + 12f;
            Widgets.Label(new Rect(main.x, y, main.width, 24f),
                "Selected: " + (moonProfile != null ? moonProfile.DisplayName :
                                profile != null ? profile.DisplayName : "-") +
                "   class=" + (moonProfile != null ? moonProfile.PlanetClass :
                              profile != null ? profile.PlanetClass : "-") +
                "   moons=" + (profile != null ? profile.MoonCount.ToString() : "-") +
                (moonProfile != null ? "   [click a moon dot to select; click its planet to return]" : ""));
            y += 30f;

            Rect summaryRect = new Rect(main.x, y, main.width, 150f);
            Widgets.BeginScrollView(summaryRect, ref scroll, new Rect(0f, 0f, main.width - 20f, 150f));
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(new Rect(0f, 0f, main.width - 20f, 150f));
            if (profile != null)
            {
                listing.Label("Rainfall: " + EnumLabel<OverallRainfall>(profile.Rainfall));
                listing.Label("Biome distribution: " + (string.IsNullOrEmpty(profile.BiomeDistribution) ? profile.BiomePreference : profile.BiomeDistribution));
                listing.Label("Temperature: " + EnumLabel<OverallTemperature>(profile.TemperatureSetting) + " (offset " + profile.TemperatureOffset + "C)");
                listing.Label("Population density: " + EnumLabel<OverallPopulation>(profile.Population));
                listing.Label("Landmarks: " + EnumLabel<LandmarkDensity>(profile.LandmarkDensity));
                listing.Label("Pollution: " + ShownPollution().ToStringPercent());
                listing.Label("Planet size: " + profile.PlanetSizeClass + " (radius " +
                    profile.PlanetRadius.ToString("0") + ", subdivisions " + profile.PlanetSubdivisions + ")");
                listing.Label("Coverage: " + profile.PlanetCoverage.ToStringPercent() +
                    " (full sphere); sea level " + profile.SeaLevelShift.ToString("0") +
                    " m, terrain variation " + profile.TerrainVariation.ToString("0") + " m");
                listing.Label("Map size: " + Find.GameInitData.mapSize + " x " + Find.GameInitData.mapSize + " (planet default " + profile.MapSize + ")");
                if (moonProfile != null)
                {
                    listing.Label("Moon size: " + moonProfile.SizeClass + " (radius " +
                        moonProfile.Radius.ToString("0") + ", subdivisions " + moonProfile.Subdivisions + ")");
                    listing.Label("Moon atmosphere: " + (moonProfile.Habitable ? "single breathable shell" : "single vacuum shell") +
                        "   biome: " + moonProfile.BiomePreference);
                }
            }
            listing.End();
            Widgets.EndScrollView();
            y += 160f;

            if (Widgets.ButtonText(new Rect(main.x, y, 280f, 32f), "Advanced settings (map size / season)"))
            {
                Find.WindowStack.Add(new Dialog_AdvancedGameConfig());
            }
            if (!string.IsNullOrEmpty(status))
            {
                Widgets.Label(new Rect(main.x + 300f, y, main.width - 300f, 32f), status);
            }

            float bottomY = rect.yMax - 38f;
            float center = rect.center.x;
            if (Widgets.ButtonText(new Rect(center - 308f, bottomY, 150f, 38f), "Back"))
            {
                DoBack();
            }
            if (Widgets.ButtonText(new Rect(center + 8f, bottomY, 150f, 38f), "Generate"))
            {
                GenerateWorld();
            }
        }

        /// <summary>v4.6: drag the universe map to pan. Pan is measured in grid
        /// cells; a released drag suppresses the click that follows it.</summary>
        private void HandleUniverseInput(Rect rect)
        {
            Event e = Event.current;
            if (e == null) return;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                universeDragging = true;
                universeDragged = false;
            }
            if (e.type == EventType.MouseDrag && universeDragging)
            {
                universePan += e.delta / RBUStarSystemView.UniverseCell;
                universeDragged = true;
                e.Use();
            }
            if (e.type == EventType.MouseUp && e.button == 0)
            {
                universeDragging = false;
            }
        }

        /// <summary>
        /// v4.7: a single click focuses a star (the reticle follows it). A second
        /// click on the same star within 0.4 s is treated as a double-click and
        /// enters that system directly.
        /// </summary>
        private void FocusUniverseStar(int x, int y)
        {
            bool doubleClick = x == universeLastClickX && y == universeLastClickY &&
                               universeLastClickTime >= 0f &&
                               Time.realtimeSinceStartup - universeLastClickTime <= 0.4f;
            universeFocusX = x;
            universeFocusY = y;
            universeLastClickX = x;
            universeLastClickY = y;
            universeLastClickTime = Time.realtimeSinceStartup;
            if (doubleClick) EnterFocusedSystem();
        }

        /// <summary>v4.7: enter the focused star's system (Zoom-in button or
        /// double-click) and return to the star-system view.</summary>
        private void EnterFocusedSystem()
        {
            SelectUniverseSystem(universeFocusX, universeFocusY);
        }

        /// <summary>v4.6: make a coordinate the active system; reload its
        /// deterministic planets and return to the system view.</summary>
        private void SelectUniverseSystem(int x, int y)
        {
            systemX = x;
            systemY = y;
            systemId = UniverseIds.SystemId(universeId, systemX, systemY);
            RefreshPlanets();
            universeView = false;
            universeLastClickTime = -1f;
            PickPlanet(0);
        }

        /// <summary>
        /// v4.8: right-hand card modelled on Starbound's navigation console.
        /// Shows the focused star's name/type and its system's planets, plus a
        /// coordinate jump field. The list scrolls when a system has many worlds.
        /// </summary>
        private void DrawUniverseInfo(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.035f, 0.075f, 0.065f, 0.96f));
            Rect inner = rect.ContractedBy(12f);

            string focusSystemId = UniverseIds.SystemId(universeId, universeFocusX, universeFocusY);
            RBUStarTypeData focusStar = RBUTypeCatalog.PickStar(focusSystemId);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 28f),
                RBUNames.SystemName(focusSystemId));
            Text.Font = GameFont.Small;
            float y = inner.y + 30f;
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f),
                (focusStar != null && !string.IsNullOrEmpty(focusStar.Label) ? focusStar.Label : "star") +
                "  (" + universeFocusX + ", " + universeFocusY + ")");
            y += 22f;
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f),
                "Home system: " + RBUNames.SystemName(systemId) + "  (" + systemX + ", " + systemY + ")");
            y += 28f;

            // Scrollable planet list for the focused system.
            int planetCount = UniverseIds.PlanetCount(focusSystemId);
            float viewHeight = Mathf.Max(60f, inner.yMax - y - 92f);
            Rect listRect = new Rect(inner.x, y, inner.width, viewHeight);
            float contentHeight = planetCount * 24f + 22f;
            Widgets.BeginScrollView(listRect, ref universeInfoScroll,
                new Rect(0f, 0f, inner.width - 16f, contentHeight));
            float row = 0f;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(0f, row, inner.width - 16f, 18f), "Planets in this system:");
            row += 20f;
            for (int i = 0; i < planetCount; i++)
            {
                PlanetProfile p = StellarCatalog.DerivePlanet(
                    universeId, focusSystemId, i, universeFocusX, universeFocusY);
                RBUWorldTypeData wt = RBUTypeCatalog.ResolveWorld(p.WorldTypeDefName);
                string className = wt != null && !string.IsNullOrEmpty(wt.Label) ? wt.Label : p.PlanetClass;
                Widgets.Label(new Rect(0f, row, inner.width - 16f, 22f),
                    "  " + RBUNames.ToRoman(i + 1) + "  " + p.DisplayName + "  [" + className + "]" +
                    (p.MoonCount > 0 ? "  m" + p.MoonCount : string.Empty));
                row += 24f;
            }
            Text.Font = GameFont.Small;
            Widgets.EndScrollView();
            y += viewHeight + 6f;

            // Coordinate jump (Starbound-style): target becomes map centre.
            Widgets.Label(new Rect(inner.x, y, inner.width, 20f), "Jump to coordinate (x, y):");
            y += 22f;
            Rect xRect = new Rect(inner.x, y, inner.width * 0.32f - 4f, 26f);
            Rect yRect = new Rect(inner.x + inner.width * 0.34f, y, inner.width * 0.32f - 4f, 26f);
            Rect goRect = new Rect(inner.x + inner.width * 0.68f, y, inner.width * 0.32f, 26f);
            jumpXBuffer = Widgets.TextField(xRect, jumpXBuffer);
            jumpYBuffer = Widgets.TextField(yRect, jumpYBuffer);
            if (Widgets.ButtonText(goRect, "Jump"))
            {
                JumpToCoordinate();
            }
            y += 30f;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(inner.x, y, inner.width, 18f),
                "Enter a coordinate to centre the map; areas past the edge stay blank.");
            Text.Font = GameFont.Small;
        }

        /// <summary>
        /// v4.8: centre the universe map on a typed coordinate. The target is
        /// clamped within the coordinate boundary; stars beyond the boundary
        /// are skipped by DrawUniverse and render as empty space.
        /// </summary>
        private void JumpToCoordinate()
        {
            int x, y;
            if (!int.TryParse(jumpXBuffer, out x) || !int.TryParse(jumpYBuffer, out y))
            {
                status = "Invalid coordinate. Enter integer x and y.";
                return;
            }
            int limit = coordinateLimit;
            x = Mathf.Clamp(x, -limit, limit);
            y = Mathf.Clamp(y, -limit, limit);
            universeFocusX = x;
            universeFocusY = y;
            // baseX/baseY in DrawUniverse = system + pan, so this centres (x, y).
            universePan = new Vector2(x - systemX, y - systemY);
            universeLastClickTime = -1f;
            jumpXBuffer = x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            jumpYBuffer = y.ToString(System.Globalization.CultureInfo.InvariantCulture);
            status = "Centred on (" + x + ", " + y + ")";
        }

        private void DrawPlanetInfo(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.035f, 0.075f, 0.065f, 0.96f));
            Rect inner = rect.ContractedBy(12f);
            float y = inner.y;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, y, inner.width, 28f), profile != null ? profile.DisplayName : "No planet");
            Text.Font = GameFont.Small;
            y += 34f;

            if (profile == null) return;

            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "[" + profile.PlanetClass + "]  " +
                EnumLabel<OverallTemperature>(profile.TemperatureSetting) + " / " +
                EnumLabel<OverallRainfall>(profile.Rainfall));
            y += 28f;
            RBUWorldTypeData shownWorldType = RBUTypeCatalog.ResolveWorld(
                moonProfile != null ? moonProfile.WorldTypeDefName : profile.WorldTypeDefName);
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "World class: " +
                (shownWorldType != null ? shownWorldType.Label : "undefined class"));
            y += 28f;
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "Biome: " +
                (string.IsNullOrEmpty(profile.BiomeDistribution) ? profile.BiomePreference : profile.BiomeDistribution));
            y += 28f;
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "Moons: " + profile.MoonCount +
                "   Size: " + profile.PlanetSizeClass + " (r=" + profile.PlanetRadius.ToString("0") + ")");
            y += 28f;
            if (moonProfile != null)
            {
                Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "Moon: " + moonProfile.SizeClass +
                    " (r=" + moonProfile.Radius.ToString("0") + ")  " +
                    (moonProfile.Habitable ? "habitable" : "vacuum"));
                y += 28f;
            }
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "Population: " +
                EnumLabel<OverallPopulation>(profile.Population) + "   Landmarks: " +
                EnumLabel<LandmarkDensity>(profile.LandmarkDensity));
            y += 28f;
            Widgets.Label(new Rect(inner.x, y, inner.width, 22f), "Pollution: " + ShownPollution().ToStringPercent());

            y += 38f;
            if (Widgets.ButtonText(new Rect(inner.x, y, inner.width * 0.48f - 4f, 32f), "Previous"))
            {
                PickPlanet(-1);
            }
            if (Widgets.ButtonText(new Rect(inner.x + inner.width * 0.52f + 4f, y, inner.width * 0.48f - 4f, 32f), "Next"))
            {
                PickPlanet(1);
            }

            y += 42f;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(inner.x, y, inner.width, 40f),
                "Click a planet on the map to inspect it. Generate creates the full world only for the selected planet.");
            Text.Font = GameFont.Small;
        }

        private float ShownPollution()
        {
            if (moonProfile != null) return moonProfile.Pollution;
            if (profile != null) return profile.Pollution;
            return pollution;
        }

        private string StarLabel()
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            return star != null && !string.IsNullOrEmpty(star.Label) ? star.Label : "undefined star";
        }

        private static string EnumLabel<T>(int ordinal) where T : struct
        {
            string[] names = Enum.GetNames(typeof(T));
            if (ordinal < 0 || ordinal >= names.Length) return names.Length > 3 ? names[3] : names[0];
            return names[ordinal];
        }

        private void GenerateWorld()
        {
            if (profile == null)
            {
                status = "No planet selected.";
                return;
            }
            if (moonProfile != null)
            {
                RBUWorldGenContext.Begin(moonProfile);
                TravelBridge.PendingMoonProfile = moonProfile;
                GameComponent_UniverseAnchor.PendingNewMoonId = moonProfile.MoonId;
                GameComponent_UniverseAnchor.PendingNewMoonIndex = moonProfile.Index;
                GameComponent_UniverseAnchor.PendingNewPlanetId = null;
                GameComponent_UniverseAnchor.PendingNewPlanetIndex = moonProfile.Index;
            }
            else
            {
                RBUWorldGenContext.Begin(profile);
                TravelBridge.PendingMoonProfile = null;
                GameComponent_UniverseAnchor.PendingNewMoonId = null;
                GameComponent_UniverseAnchor.PendingNewMoonIndex = -1;
                GameComponent_UniverseAnchor.PendingNewPlanetId = profile.PlanetId;
                GameComponent_UniverseAnchor.PendingNewPlanetIndex = planetIndex;
            }
            GameComponent_UniverseAnchor.PendingNewSystemId = systemId;
            GameComponent_UniverseAnchor.PendingNewSystemX = systemX;
            GameComponent_UniverseAnchor.PendingNewSystemY = systemY;
            GameComponent_UniverseAnchor.PendingNewSeedText =
                moonProfile != null ? moonProfile.SeedString : profile.SeedString;

            List<FactionDef> universeFactions = BuildUniverseFactions();
            LongEventHandler.QueueLongEvent(delegate
            {
                Find.GameInitData.ResetWorldRelatedMapInitData();
                Current.Game.World = WorldGenerator.GenerateWorld(
                    profile.PlanetCoverage,
                    profile.SeedString,
                    (OverallRainfall)Clamp(profile.Rainfall, 7),
                    (OverallTemperature)Clamp(profile.TemperatureSetting, 7),
                    (OverallPopulation)Clamp(profile.Population, 7),
                    (LandmarkDensity)Clamp(profile.LandmarkDensity, 7),
                    universeFactions,
                    pollution);
                LongEventHandler.ExecuteWhenFinished(delegate
                {
                    Find.World.renderer.RegenerateAllLayersNow();
                    Next();
                    Close();
                });
            }, "GeneratingWorld", true, null);
        }

        /// <summary>One instance per FactionDef selected on the universe setup page.</summary>
        private List<FactionDef> BuildUniverseFactions()
        {
            List<FactionDef> result = new List<FactionDef>();
            UniverseDocument doc = UniverseStore.LoadOrCreate(universeId, string.Empty);
            if (doc == null || doc.FactionDefNames.Count == 0) return result;
            foreach (string defName in doc.FactionDefNames)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
                if (def != null) result.Add(def);
            }
            RBULog.Message("RBU worldgen: " + result.Count + " faction def(s) from universe " + universeId);
            return result;
        }

        private static int Clamp(int value, int count)
        {
            return Math.Max(0, Math.Min(count - 1, value));
        }

        private void Next()
        {
            if (next != null) Find.WindowStack.Add(next);
            if (nextAct != null) nextAct();
            TutorSystem.Notify_Event("PageClosed");
            TutorSystem.Notify_Event("GoToNextPage");
        }

        protected override void DoBack()
        {
            TutorSystem.Notify_Event("PageClosed");
            TutorSystem.Notify_Event("GoToPrevPage");
            if (prev != null) Find.WindowStack.Add(prev);
            Close();
        }

        private Vector2 scroll;
    }
}
