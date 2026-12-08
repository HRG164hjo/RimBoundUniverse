using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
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
        // v6.0: zoom tier for the universe map (index into UniverseSettings.MapScales).
        private int mapScaleIndex = 1;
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
        private Vector2 planetInfoScroll;
        private Vector2 factionPreviewScroll;
        /// <summary>v6.13: hidden factions are opt-in in the preview too.</summary>
        private bool showHiddenFactions;
        /// <summary>v7.4: rebuilt only when universe/world type/visibility changes.</summary>
        private List<FactionDef> factionPreviewCache;
        private string factionPreviewKey;
        /// <summary>v7.8: instances that did not settle here, shown greyed out.</summary>
        private List<RBUPlanetFactions.Slot> absentPreview;

        public override string PageTitle => RBUText.T("Create_Title");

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
                mapScaleIndex = System.Array.IndexOf(UniverseSettings.MapScales,
                    UniverseSettings.MapScaleAt(doc.MapScale));
                if (mapScaleIndex < 0) mapScaleIndex = 0;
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
            // v6.0: do the subtraction in long before narrowing; with a very
            // large radius the modulo can exceed int.MaxValue.
            systemX = (int)((long)(seed % span) - coordinateLimit);
            systemY = (int)((long)((seed >> 16) % span) - coordinateLimit);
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
            Widgets.Label(new Rect(main.x, main.y, main.width - (universeView ? 560f : 380f), 28f),
                universeView
                    ? "Universe map  -  focused: " + RBUNames.SystemName(
                        UniverseIds.SystemId(universeId, universeFocusX, universeFocusY)) +
                      "  (" + universeFocusX + ", " + universeFocusY + ")"
                    : RBUText.T("Create_StarSystem") + RBUNames.SystemName(systemId) +
                      "  (" + systemX + ", " + systemY + ")" + "   star=" + StarLabel());
            Text.Font = GameFont.Small;
            if (universeView)
            {
                if (Widgets.ButtonText(new Rect(main.xMax - 530f, main.y, 80f, 30f), "Map -"))
                    mapScaleIndex = Mathf.Max(0, mapScaleIndex - 1);
                if (Widgets.ButtonText(new Rect(main.xMax - 450f, main.y, 80f, 30f), "Map +"))
                    mapScaleIndex = Mathf.Min(UniverseSettings.MapScales.Length - 1, mapScaleIndex + 1);
            }
            if (Widgets.ButtonText(new Rect(main.xMax - 350f, main.y, 170f, 30f),
                    universeView ? RBUText.T("Create_ZoomIn") : RBUText.T("Create_ZoomOut")))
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
            if (Widgets.ButtonText(new Rect(main.xMax - 170f, main.y, 170f, 30f), RBUText.T("Create_Random")))
            {
                rerollCounter++;
                PickRandomSystem();
                universeView = false;
            }

            float y = main.y + 38f;
            // v6.26: wider, taller star map. Keep the vertical footprint close
            // to v6.12 so the faction preview still fits, but give bodies and
            // stars more screen area (and therefore larger hit targets).
            float mapWidth = main.width * 0.62f;
            float mapHeight = Mathf.Min(mapWidth * 0.72f, main.height * 0.68f);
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
                    starDensity, UniverseSettings.MapScales[mapScaleIndex], true,
                    showCurrentSystemMarker: false);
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

            float bottomY = rect.yMax - 38f;
            y += mapHeight + 12f;
            Rect factionRect = new Rect(main.x, y, main.width, Mathf.Max(100f, bottomY - y - 92f));
            DrawFactionPreview(factionRect);

            const float advancedWidth = 280f;
            Rect advancedRect = new Rect(rect.center.x - advancedWidth * 0.5f,
                bottomY - 42f, advancedWidth, 32f);
            if (Widgets.ButtonText(advancedRect, RBUText.T("Create_Advanced")))
                Find.WindowStack.Add(new Dialog_AdvancedGameConfig());
            if (!string.IsNullOrEmpty(status))
                Widgets.Label(new Rect(advancedRect.xMax + 12f, advancedRect.y, main.xMax - advancedRect.xMax - 12f, 32f), status);

            const float buttonWidth = 150f;
            const float buttonGap = 16f;
            float pairX = rect.center.x - buttonWidth - buttonGap * 0.5f;
            if (Widgets.ButtonText(new Rect(pairX, bottomY, buttonWidth, 38f), RBUText.T("Create_Back")))
                DoBack();
            if (Widgets.ButtonText(new Rect(pairX + buttonWidth + buttonGap, bottomY, buttonWidth, 38f), RBUText.T("Create_Generate")))
                GenerateWorld();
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
                // v6.1: content must follow the mouse. After the Y-axis flip,
                // screen-down means decreasing world Y, so X and Y pan signs
                // are opposite.
                universePan -= new Vector2(e.delta.x, -e.delta.y) /
                               RBUStarSystemView.UniverseCell;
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
        /// v6.12: the universe-view detail card now describes the FOCUSED STAR
        /// (its climate shifts, fixed-type chance and allowed worlds), not the
        /// planet list. Coordinate jump stays at the bottom.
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
            y += 26f;

            float viewHeight = Mathf.Max(60f, inner.yMax - y - 92f);
            Rect view = new Rect(inner.x, y, inner.width, viewHeight);
            float contentHeight = 260f + (focusStar != null ? focusStar.AllowedWorldTypes.Count * 24f : 0f);
            Widgets.BeginScrollView(view, ref universeInfoScroll,
                new Rect(0f, 0f, inner.width - 16f, contentHeight));
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(new Rect(0f, 0f, inner.width - 16f, contentHeight));
            if (focusStar == null)
            {
                listing.Label(RBUText.T("Create_StarUndefined"));
            }
            else
            {
                listing.Label(RBUText.T("Create_StarType") + (string.IsNullOrEmpty(focusStar.Label) ? RBUText.T("Create_Unknown") : focusStar.Label));
                listing.Label(RBUText.T("Create_TempShift") + focusStar.TemperatureShift);
                listing.Label(RBUText.T("Create_RainShift") + focusStar.RainfallShift);
                listing.Label(RBUText.T("Create_Pollution") + focusStar.Pollution.ToStringPercent());
                listing.Label(RBUText.T("Create_Light") + focusStar.LightGlow.ToString("0.##") + (focusStar.Dark ? RBUText.T("Create_Dark") : string.Empty));
                listing.Label(RBUText.T("Create_FixedPlanet") + focusStar.EffectiveFixedChance(RBUWorldKind.Planet).ToStringPercent());
                listing.Label(RBUText.T("Create_FixedMoon") + focusStar.EffectiveFixedChance(RBUWorldKind.Moon).ToStringPercent());
                if (focusStar.GameConditionDefs.Count > 0)
                    listing.Label(RBUText.T("Create_Conditions") + string.Join(", ", focusStar.GameConditionDefs.ToArray()));
                listing.Gap();
                listing.Label(RBUText.T("Create_AllowedWorldTypes"));
                foreach (RBUWeightedDef entry in focusStar.AllowedWorldTypes)
                {
                    RBUWorldTypeData wt = RBUTypeCatalog.ResolveWorld(entry.DefName);
                    listing.Label("  " + (wt != null && !string.IsNullOrEmpty(wt.Label) ? wt.Label : entry.DefName));
                }
            }
            listing.End();
            Widgets.EndScrollView();
            y += viewHeight + 6f;

            Widgets.Label(new Rect(inner.x, y, inner.width, 20f), RBUText.T("Create_JumpHint"));
            y += 22f;
            Rect xRect = new Rect(inner.x, y, inner.width * 0.32f - 4f, 26f);
            Rect yRect = new Rect(inner.x + inner.width * 0.34f, y, inner.width * 0.32f - 4f, 26f);
            Rect goRect = new Rect(inner.x + inner.width * 0.68f, y, inner.width * 0.32f, 26f);
            jumpXBuffer = Widgets.TextField(xRect, jumpXBuffer);
            jumpYBuffer = Widgets.TextField(yRect, jumpYBuffer);
            if (Widgets.ButtonText(goRect, RBUText.T("Create_Jump")))
                JumpToCoordinate();
            y += 30f;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(inner.x, y, inner.width, 18f),
                RBUText.T("Setup_SeedHint"));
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
                status = RBUText.T("Create_InvalidCoord");
                return;
            }
            int limit = coordinateLimit;
            x = Mathf.Clamp(x, -limit, limit);
            y = Mathf.Clamp(y, -limit, limit);
            universeFocusX = x;
            universeFocusY = y;
            // v6.0: pan is measured in screen cells, each covering mapScale
            // coordinates; divide so this centres (x, y) at any zoom tier.
            int scale = UniverseSettings.MapScales[mapScaleIndex];
            universePan = new Vector2((float)(x - systemX) / scale, (float)(y - systemY) / scale);
            universeLastClickTime = -1f;
            jumpXBuffer = x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            jumpYBuffer = y.ToString(System.Globalization.CultureInfo.InvariantCulture);
            status = RBUText.T("Create_Centred") + x + ", " + y + ")";
        }

        private void DrawPlanetInfo(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.035f, 0.075f, 0.065f, 0.96f));
            Rect inner = rect.ContractedBy(12f);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 28f),
                profile != null ? profile.DisplayName : RBUText.T("Create_NoPlanet"));
            Text.Font = GameFont.Small;
            if (profile == null) return;

            float y = inner.y + 34f;
            Rect view = new Rect(inner.x, y, inner.width, inner.yMax - y - 76f);
            // v7.5: a planet/moon without an RBU_WorldTypeDef is generated by
            // vanilla logic, so the rolled biome share does not describe it and
            // the row is omitted entirely (and not counted in the height).
            RBUWorldTypeData shownWorldType = RBUTypeCatalog.ResolveWorld(
                moonProfile != null ? moonProfile.WorldTypeDefName : profile.WorldTypeDefName);
            // v7.4: measure from the actual row count/localized line height
            // instead of the old 450/500 magic numbers, so long translations
            // and moon-only fields cannot clip.
            int infoRows = 11 + (moonProfile != null ? 2 : 0) - (shownWorldType != null ? 0 : 1);
            float contentHeight = Mathf.Max(view.height,
                infoRows * (Text.LineHeight + 4f) + Text.LineHeight * 2f + 40f);
            Widgets.BeginScrollView(view, ref planetInfoScroll,
                new Rect(0f, 0f, inner.width - 16f, contentHeight));
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(new Rect(0f, 0f, inner.width - 16f, contentHeight));

            listing.Label(RBUText.T("Create_Selected") + (moonProfile != null ? moonProfile.DisplayName : profile.DisplayName) +
                "   class=" + (moonProfile != null ? moonProfile.PlanetClass : profile.PlanetClass) +
                "   moons=" + profile.MoonCount);
            listing.Label(RBUText.T("Create_WorldClass") + (shownWorldType != null ? shownWorldType.Label : RBUText.T("Create_UndefinedClass")));
            listing.Label(RBUText.T("Create_Rainfall") + EnumLabel<OverallRainfall>(profile.Rainfall));
            if (shownWorldType != null)
                listing.Label(RBUText.T("Create_Biome") +
                    (string.IsNullOrEmpty(profile.BiomeDistribution) ? profile.BiomePreference : profile.BiomeDistribution));
            listing.Label(RBUText.T("Create_Temperature") + EnumLabel<OverallTemperature>(profile.TemperatureSetting) +
                " (offset " + profile.TemperatureOffset + "C)");
            listing.Label(RBUText.T("Create_Population") + EnumLabel<OverallPopulation>(profile.Population));
            listing.Label(RBUText.T("Create_Landmarks") + EnumLabel<LandmarkDensity>(profile.LandmarkDensity));
            listing.Label(RBUText.T("Create_Pollution") + ShownPollution().ToStringPercent());
            listing.Label(RBUText.T("Create_PlanetSize") + profile.PlanetSizeClass + RBUText.T("Create_Radius") +
                profile.PlanetRadius.ToString("0") + RBUText.T("Setting_VanillaSubs") + profile.PlanetSubdivisions + ")");
            listing.Label(RBUText.T("Create_Coverage") + profile.PlanetCoverage.ToStringPercent() +
                RBUText.T("Create_FullSphere") + profile.SeaLevelShift.ToString("0") +
                " m, terrain variation " + profile.TerrainVariation.ToString("0") + " m");
            listing.Label(RBUText.T("Create_MapSize") + Find.GameInitData.mapSize + " x " + Find.GameInitData.mapSize +
                " (planet default " + profile.MapSize + ")");
            if (moonProfile != null)
            {
                listing.Label(RBUText.T("Create_MoonSize") + moonProfile.SizeClass + RBUText.T("Create_Radius") +
                    moonProfile.Radius.ToString("0") + RBUText.T("Setting_VanillaSubs") + moonProfile.Subdivisions + ")");
                listing.Label(RBUText.T("Create_MoonAtmosphere") + (moonProfile.Habitable ? RBUText.T("Create_Breathable") : RBUText.T("Create_VacuumShell")) +
                    "   biome: " + moonProfile.BiomePreference);
            }
            listing.Gap();
            Text.Font = GameFont.Tiny;
            listing.Label(RBUText.T("Create_Hint"));
            Text.Font = GameFont.Small;
            listing.End();
            Widgets.EndScrollView();

            float buttonY = inner.yMax - 62f;
            if (Widgets.ButtonText(new Rect(inner.x, buttonY, inner.width * 0.48f - 4f, 32f), "Previous"))
                PickPlanet(-1);
            if (Widgets.ButtonText(new Rect(inner.x + inner.width * 0.52f + 4f, buttonY,
                    inner.width * 0.48f - 4f, 32f), RBUText.T("Create_Next")))
                PickPlanet(1);
        }

        /// <summary>
        /// v6.12: preview the factions the selected world type will actually
        /// generate. Uses the universe's configured faction list (or the setup
        /// page's pending list) and applies the same world-type forced /
        /// disallowed / min-tech rules as the real generator.
        /// </summary>
        private List<FactionDef> BuildFactionPreview()
        {
            string worldDefName = moonProfile != null ? moonProfile.WorldTypeDefName
                : profile != null ? profile.WorldTypeDefName : string.Empty;
            string key = (universeId ?? string.Empty) + "|" + PendingPlanetId() + "|" + worldDefName +
                         "|" + showHiddenFactions + "|" + UniverseStore.SaveStamp;
            if (factionPreviewCache != null &&
                string.Equals(factionPreviewKey, key, StringComparison.Ordinal))
                return factionPreviewCache;

            List<FactionDef> result = new List<FactionDef>();
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(worldDefName);
            // v7.4: read-only cache; this runs every OnGUI frame.
            UniverseDocument doc = UniverseStore.LoadCached(universeId);
            List<string> names = doc != null && doc.FactionDefNames.Count > 0
                ? doc.FactionDefNames
                : RBUUniverseSetupState.FactionDefNames;

            IEnumerable<FactionDef> source;
            if (names.Count > 0 || (doc != null && doc.FactionRecords.Count > 0))
            {
                // v7.8: preview exactly what this planet will spawn; factions
                // whose seed slot did not settle are listed separately below.
                List<RBUPlanetFactions.Slot> slots =
                    RBUPlanetFactionRoster.SlotsFor(doc, RBUUniverseSetupState.FactionDefNames);
                RBUPlanetFactions.Selection selection =
                    RBUPlanetFactionRoster.Resolve(PendingPlanetId(), slots);
                absentPreview = selection.Absent;
                source = RBUPlanetFactionRoster.PresentDefs(selection, true);
            }
            else
            {
                absentPreview = null;
                source = FactionGenerator.ConfigurableFactions;
            }

            foreach (FactionDef def in source)
            {
                if (def == null || result.Contains(def)) continue;
                if (def.hidden && !showHiddenFactions) continue;
                if (world != null)
                {
                    if (world.DisallowedFactions.Contains(def.defName) &&
                        !world.ForcedFactions.Contains(def.defName)) continue;
                    if (!world.ForcedFactions.Contains(def.defName))
                    {
                        RBUTechLevel level = (RBUTechLevel)(byte)def.techLevel;
                        if (level == RBUTechLevel.Undefined) level = RBUTechLevel.Animal;
                        if ((byte)level < (byte)world.EffectiveMinTechLevel) continue;
                    }
                }
                result.Add(def);
            }
            factionPreviewCache = result;
            factionPreviewKey = key;
            return result;
        }

        private void DrawFactionPreview(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.035f, 0.055f, 0.05f, 0.96f));
            Rect inner = rect.ContractedBy(10f);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width - 230f, 28f),
                "Factions on " + (moonProfile != null ? moonProfile.DisplayName :
                                  profile != null ? profile.DisplayName : "this world"));
            Widgets.CheckboxLabeled(new Rect(inner.xMax - 220f, inner.y, 220f, 28f),
                RBUText.T("Setup_ShowHidden"), ref showHiddenFactions);
            Text.Font = GameFont.Small;

            List<FactionDef> defs = BuildFactionPreview();
            List<RBUPlanetFactions.Slot> absent = absentPreview;
            Rect view = new Rect(inner.x, inner.y + 34f, inner.width, inner.height - 34f);
            if (defs.Count == 0 && (absent == null || absent.Count == 0))
            {
                Widgets.Label(view, RBUText.T("Create_NoFactions"));
                return;
            }

            const float rowHeight = 42f;
            float columnWidth = Mathf.Max(240f, inner.width / Mathf.Max(1, Mathf.FloorToInt(inner.width / 280f)));
            int columns = Mathf.Max(1, Mathf.FloorToInt(inner.width / columnWidth));
            int totalRows = defs.Count + (absent != null ? absent.Count : 0);
            float rows = Mathf.CeilToInt(totalRows / (float)columns);
            Widgets.BeginScrollView(view, ref factionPreviewScroll,
                new Rect(0f, 0f, inner.width - 16f, rows * rowHeight + 8f));
            for (int i = 0; i < defs.Count; i++)
            {
                int column = i % columns;
                int row = i / columns;
                Rect cell = new Rect(column * columnWidth, row * rowHeight, columnWidth - 8f, rowHeight - 2f);
                Color previous = GUI.color;
                GUI.color = defs[i].DefaultColor;
                Widgets.DrawTextureFitted(new Rect(cell.x, cell.y, 28f, 28f), defs[i].FactionIcon, 1f);
                GUI.color = previous;
                string instance = FactionInstanceNameIndex.NameFor(universeId, defs[i].defName);
                string label = string.IsNullOrEmpty(instance)
                    ? defs[i].LabelCap
                    : instance + "（" + defs[i].LabelCap + "）";
                Widgets.Label(new Rect(cell.x + 36f, cell.y, cell.width - 40f, rowHeight - 2f), label);
            }

            // v7.8: instances whose seed slot did not settle here.
            if (absent != null)
            {
                for (int i = 0; i < absent.Count; i++)
                {
                    FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(absent[i].DefName);
                    int flat = defs.Count + i;
                    int column = flat % columns;
                    int row = flat / columns;
                    Rect cell = new Rect(column * columnWidth, row * rowHeight, columnWidth - 8f, rowHeight - 2f);
                    if (def != null)
                    {
                        Color previous = GUI.color;
                        GUI.color = new Color(0.35f, 0.35f, 0.35f, 1f);
                        Widgets.DrawTextureFitted(new Rect(cell.x, cell.y, 28f, 28f), def.FactionIcon, 1f);
                        GUI.color = previous;
                    }
                    string label = def != null ? def.LabelCap : absent[i].DefName;
                    Widgets.Label(new Rect(cell.x + 36f, cell.y, cell.width - 40f, rowHeight - 2f),
                        label + " " + RBUText.T("Create_FactionAbsent"));
                    GUI.color = Color.white;
                }
            }
            Widgets.EndScrollView();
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
                status = RBUText.T("Create_NoPlanetSelected");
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

            List<FactionDef> universeFactions = BuildUniverseFactions(PendingPlanetId());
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

        /// <summary>
        /// v7.8: one entry per roster instance that actually settled on THIS
        /// planet. Factions the planet's seed marks as absent are simply not
        /// passed to WorldGenerator, so vanilla never creates them (no leftover
        /// settlement, relation or quest).
        /// </summary>
        private List<FactionDef> BuildUniverseFactions(string planetId)
        {
            UniverseDocument doc = UniverseStore.LoadOrCreate(universeId, string.Empty);
            if (doc == null) return new List<FactionDef>();

            List<RBUPlanetFactions.Slot> slots = RBUPlanetFactionRoster.SlotsFor(doc,
                RBUUniverseSetupState.FactionDefNames);
            RBUPlanetFactions.Selection selection = RBUPlanetFactionRoster.Resolve(planetId, slots);
            List<FactionDef> result = RBUPlanetFactionRoster.PresentDefs(selection, true);

            RBULog.Message("RBU worldgen: " + result.Count + " faction def(s) for " + planetId +
                           " (pool " + selection.PoolSize + ", absent " + selection.AbsentCount + ")");
            return result;
        }

        /// <summary>Planet id this page is about to generate (moon ids included).</summary>
        private string PendingPlanetId()
        {
            return moonProfile != null ? moonProfile.MoonId : profile != null ? profile.PlanetId : string.Empty;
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

    }
}
