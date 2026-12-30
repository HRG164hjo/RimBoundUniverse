using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUUI;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.0.5: star-map destination picker. Planetary jumps open directly in
    /// the current system map; interstellar jumps open on the universe map,
    /// then the system map. Selecting a planet (or moon) is the only way to
    /// confirm a target and start the launch ritual.
    /// </summary>
    public sealed class UniverseMapWindow : Window
    {
        private string status = string.Empty;
        private bool universeView;
        private int systemX;
        private int systemY;
        private int planetIndex;
        private int moonIndex = -1;
        private string targetSystem = string.Empty;
        // v7.13: home system coordinates, resolved once from the system
        // document so the universe-map badge never drifts with the view pan.
        private int homeSystemX;
        private int homeSystemY;
        private readonly List<PlanetProfile> planets = new List<PlanetProfile>();
        private bool prepared;
        private Vector2 detailScroll;
        /// <summary>v7.8: roster instances that did not settle on the previewed planet.</summary>
        private List<RBUPlanetFactions.Slot> absentFactions;
        private Vector2 factionScroll;
        private Vector2 playerFactionScroll;
        private bool showHiddenFactions;
        /// <summary>v7.9: planets in this universe that have an active save.</summary>
        private List<RBUPlanetFactionRoster.PlayerFactionActivity> playerActivity;
        private string playerActivityKey;
        // v7.4: DrawTargetInfo runs every OnGUI frame; cache the resolved list.
        private List<FactionDef> factionCache;
        private string factionCacheKey;
        private readonly Dictionary<string, List<PlanetProfile>> planetCache =
            new Dictionary<string, List<PlanetProfile>>(StringComparer.Ordinal);
        private readonly Dictionary<string, MoonProfile> moonCache =
            new Dictionary<string, MoonProfile>(StringComparer.Ordinal);
        private const int ProfileCacheLimit = 64;

        public RBUJumpMode Mode = RBUJumpMode.Interplanetary;
        public Building_GravEngine Engine;

        public UniverseMapWindow()
        {
        }

        public UniverseMapWindow(RBUJumpMode mode, Building_GravEngine engine)
        {
            Mode = mode;
            Engine = engine;
            universeView = mode == RBUJumpMode.Interstellar;
        }

        public override Vector2 InitialSize => new Vector2(1240f, 840f);

        public static bool HasAnchor
        {
            get
            {
                GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
                return anchor != null && !string.IsNullOrEmpty(anchor.UniverseId);
            }
        }

        private GameComponent_UniverseAnchor Anchor => GameComponent_UniverseAnchor.Current;

        private void Prepare(GameComponent_UniverseAnchor anchor)
        {
            if (prepared || anchor == null) return;
            prepared = true;
            SystemDocument current = UniverseStore.LoadSystem(anchor.UniverseId, anchor.SystemId);
            systemX = current != null ? current.X : anchor.SystemX;
            systemY = current != null ? current.Y : anchor.SystemY;
            homeSystemX = systemX;
            homeSystemY = systemY;
            RefreshPlanets(anchor);
        }

        private void RefreshPlanets(GameComponent_UniverseAnchor anchor)
        {
            planets.Clear();
            targetSystem = UniverseIds.SystemId(anchor.UniverseId, systemX, systemY);
            List<PlanetProfile> cached;
            if (planetCache.TryGetValue(targetSystem, out cached))
            {
                planets.AddRange(cached);
            }
            else
            {
                int count = Math.Max(1, UniverseIds.PlanetCount(targetSystem));
                for (int i = 0; i < count; i++)
                    planets.Add(StellarCatalog.DerivePlanet(anchor.UniverseId, targetSystem, i, systemX, systemY));
                if (planetCache.Count >= ProfileCacheLimit) planetCache.Clear();
                planetCache[targetSystem] = new List<PlanetProfile>(planets);
            }
            int planetCount = planets.Count;
            if (planetIndex >= planetCount) planetIndex = 0;
            if (moonIndex >= 0 && planetIndex < planetCount && moonIndex >= planets[planetIndex].MoonCount)
                moonIndex = -1;
        }

        private string TargetPlanetId
        {
            get
            {
                if (moonIndex >= 0 && planetIndex < planets.Count)
                    return UniverseIds.MoonId(UniverseIds.PlanetSeed(targetSystem, planetIndex), moonIndex);
                return UniverseIds.PlanetId(targetSystem, planetIndex);
            }
        }

        /// <summary>
        /// v7.13: the body the crew is standing on, in the currently displayed
        /// system. Returns -1 when the picker is showing a different system, so
        /// no "you are here" badge is drawn there. The anchor stores a moon id
        /// plus its parent's planet index, so a moon save resolves to its
        /// parent planet here and to the moon itself in CurrentMoonIndex.
        /// </summary>
        private int CurrentPlanetIndex(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || planets.Count == 0 ||
                !string.Equals(targetSystem, anchor.SystemId, StringComparison.Ordinal)) return -1;
            for (int i = 0; i < planets.Count; i++)
                if (string.Equals(UniverseIds.PlanetId(targetSystem, i), anchor.ActivePlanetId,
                        StringComparison.Ordinal)) return i;
            return Mathf.Clamp(anchor.ActivePlanetIndex, 0, planets.Count - 1);
        }

        /// <summary>v7.13: -1 means "on the planet itself", not on a moon.</summary>
        private int CurrentMoonIndex(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || anchor.ActiveMoonIndex < 0 ||
                !string.Equals(targetSystem, anchor.SystemId, StringComparison.Ordinal))
                return -1;
            if (!string.IsNullOrEmpty(anchor.ActiveMoonId)) return anchor.ActiveMoonIndex;
            // Older/newer anchors only carry the "M-" body id; never dereference
            // a null ActivePlanetId here.
            return !string.IsNullOrEmpty(anchor.ActivePlanetId) &&
                   anchor.ActivePlanetId.StartsWith("M-", StringComparison.Ordinal)
                ? anchor.ActiveMoonIndex : -1;
        }

        public override void DoWindowContents(Rect inRect)
        {
            GameComponent_UniverseAnchor anchor = Anchor;
            if (anchor == null)
            {
                RBUTheme.DrawPanel(inRect.ContractedBy(8f), RBUTheme.Warning);
                RBUTheme.DrawLabel(inRect.ContractedBy(20f), RBUText.T("Map_NoAnchor"),
                    RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
                return;
            }
            Prepare(anchor);

            string blindEyeWarning = ShouldWarnBlindEye(anchor) ? RBUText.T("Map_BlindEyeWarning") : string.Empty;
            float blindEyeWarningHeight = string.IsNullOrEmpty(blindEyeWarning)
                ? 0f
                : RBUTheme.LabelHeight(blindEyeWarning, inRect.width, GameFont.Small);
            float extraFooterHeight = string.IsNullOrEmpty(blindEyeWarning)
                ? 0f
                : blindEyeWarningHeight + 4f;

            RBUTheme.Fill(new Rect(inRect.x, inRect.y + 4f, 3f, 24f), RBUTheme.Accent);
            RBUTheme.DrawLabel(new Rect(inRect.x + 12f, inRect.y, inRect.width - 12f, 32f),
                Mode == RBUJumpMode.Interplanetary
                    ? RBUText.T("Map_TitlePlanetary")
                    : RBUText.T("Map_TitleInterstellar"),
                RBUTheme.TextPrimary, GameFont.Medium, TextAnchor.MiddleLeft, true);

            float footerHeight = 122f + extraFooterHeight;
            float contentTop = inRect.y + 40f;
            float contentHeight = Mathf.Max(120f, inRect.height - 40f - footerHeight - 4f);
            // 1:1 star map: as tall as the available content area, leaving a
            // readable minimum width for the target info column.
            const float infoMinWidth = 300f;
            float maxMapSide = Mathf.Min(contentHeight, inRect.width - infoMinWidth - 12f);
            float mapSide = Mathf.Max(120f, maxMapSide);
            Rect mapRect = new Rect(inRect.x, contentTop, mapSide, mapSide);
            Rect infoRect = new Rect(mapRect.xMax + 10f, contentTop,
                inRect.width - mapSide - 10f, contentHeight);

            // v7.13: "you are here" belongs on the destination picker, not on
            // the jump transition. Resolve the crew's real body once per frame
            // and pin a shrunken player-faction icon to it.
            int currentPlanet = CurrentPlanetIndex(anchor);
            int currentMoon = CurrentMoonIndex(anchor);
            if (universeView)
            {
                RBUStarSystemView.DrawUniverse(mapRect, anchor.UniverseId, systemX, systemY, Vector2.zero,
                    delegate(int x, int y)
                    {
                        systemX = x;
                        systemY = y;
                        planetIndex = 0;
                        moonIndex = -1;
                        universeView = false;
                        RefreshPlanets(anchor);
                        status = string.Empty;
                    }, systemX, systemY, anchor.Universe.CoordinateLimit,
                    anchor.Universe.StarDensity, UniverseSettings.MapScaleAt(anchor.Universe.MapScale), true,
                    showCurrentSystemMarker: true,
                    currentSystemX: homeSystemX, currentSystemY: homeSystemY);
            }
            else
            {
                RBUStarSystemView.Draw(mapRect, targetSystem, planets, planetIndex,
                    delegate(int index)
                    {
                        planetIndex = Mathf.Clamp(index, 0, Math.Max(0, planets.Count - 1));
                        moonIndex = -1;
                        status = string.Empty;
                    },
                    delegate(int planet, int moon)
                    {
                        planetIndex = Mathf.Clamp(planet, 0, Math.Max(0, planets.Count - 1));
                        moonIndex = moon;
                        status = string.Empty;
                    }, moonIndex, true, currentPlanet, currentMoon);
            }

            DrawTargetInfo(infoRect, anchor);

            float footerTop = inRect.yMax - footerHeight + 6f;
            Rect strip = new Rect(inRect.x, footerTop, inRect.width, 26f);
            RBUTheme.Fill(strip, new Color(0.035f, 0.055f, 0.090f, 0.92f));
            RBUTheme.Fill(new Rect(strip.x, strip.y, 2f, strip.height), RBUTheme.Accent);
            RBUTheme.DrawFrame(strip, RBUTheme.Border);
            string targetLabel = targetSystem + " / " + TargetPlanetId;
            RBUTheme.DrawLabel(new Rect(strip.x + 10f, strip.y, strip.width - 16f, strip.height),
                RBUText.T("Map_SelectedTarget", targetLabel), RBUTheme.TextPrimary, GameFont.Small,
                TextAnchor.MiddleLeft, true);
            footerTop += 32f;

            bool sameSystem = string.Equals(targetSystem, anchor.SystemId, StringComparison.Ordinal);
            bool modeMatches = Mode == RBUJumpMode.Interplanetary ? sameSystem : !sameSystem;
            string footerMessage = modeMatches
                ? RBUText.T("Map_Warning")
                : (Mode == RBUJumpMode.Interplanetary
                    ? RBUText.T("Map_PlanetaryMismatch")
                    : RBUText.T("Map_InterstellarMismatch"));
            RBUTheme.DrawLabel(new Rect(inRect.x, footerTop, inRect.width, 22f), footerMessage,
                modeMatches ? RBUTheme.Warning : RBUTheme.Danger, GameFont.Small,
                TextAnchor.MiddleLeft, true);
            footerTop += 26f;

            if (!string.IsNullOrEmpty(blindEyeWarning))
            {
                RBUTheme.DrawLabel(new Rect(inRect.x, footerTop, inRect.width, blindEyeWarningHeight),
                    blindEyeWarning, RBUTheme.Danger, GameFont.Small, TextAnchor.MiddleLeft, false);
                footerTop += blindEyeWarningHeight + 4f;
            }

            if (universeView)
            {
                if (RBUTheme.DrawButton(new Rect(inRect.x, footerTop, 300f, 32f), RBUText.T("Map_PickStar")))
                    status = RBUText.T("Map_PickStarHint");
                if (RBUTheme.DrawButton(new Rect(inRect.x + 310f, footerTop, 170f, 32f), RBUText.T("Map_Cancel")))
                    Close();
            }
            else
            {
                bool canBegin = modeMatches &&
                                !string.Equals(TargetPlanetId, anchor.ActivePlanetId, StringComparison.Ordinal);
                if (RBUTheme.DrawButton(new Rect(inRect.x, footerTop, 360f, 32f), RBUText.T("Map_Begin"), true))
                {
                    if (!canBegin)
                    {
                        status = RBUText.T("Map_Invalid");
                    }
                    else
                    {
                        RBUGravshipLaunchState state = new RBUGravshipLaunchState
                        {
                            Mode = Mode,
                            FromSystemId = anchor.SystemId,
                            ToSystemId = targetSystem,
                            ToPlanetId = TargetPlanetId,
                            SystemX = systemX,
                            SystemY = systemY,
                            PlanetIndex = planetIndex,
                            MoonIndex = moonIndex,
                            Primary = Engine
                        };
                        RBUGravshipLaunchUtility.ConfirmDestination(state);
                        status = RBUGravshipLaunchUtility.LaunchRitualOpened
                            ? RBUText.T("Map_Opening") : RBUText.T("Map_Fail");
                        if (RBUGravshipLaunchUtility.LaunchRitualOpened) Close();
                    }
                }
                float nextX = inRect.x + 370f;
                if (Mode == RBUJumpMode.Interstellar)
                {
                    if (RBUTheme.DrawButton(new Rect(nextX, footerTop, 170f, 32f),
                            RBUText.T("Map_BackToUniverse")))
                        universeView = true;
                    nextX += 180f;
                }
                if (RBUTheme.DrawButton(new Rect(nextX, footerTop, 160f, 32f), RBUText.T("Map_Cancel")))
                    Close();
            }

            if (!string.IsNullOrEmpty(status))
                RBUTheme.DrawLabel(new Rect(inRect.x, inRect.yMax - 22f, inRect.width, 18f), status,
                    RBUTheme.Warning, GameFont.Small, TextAnchor.MiddleLeft, true);
        }

        private bool ShouldWarnBlindEye(GameComponent_UniverseAnchor anchor)
        {
            if (anchor == null || universeView) return false;
            if (!WNACompat.FleetBlindEyeActive()) return false;
            bool sameSystem = string.Equals(targetSystem, anchor.SystemId, StringComparison.Ordinal);
            bool modeMatches = Mode == RBUJumpMode.Interplanetary ? sameSystem : !sameSystem;
            if (!modeMatches) return false;
            string targetId = TargetPlanetId;
            if (string.IsNullOrEmpty(targetId) ||
                string.Equals(targetId, anchor.ActivePlanetId, StringComparison.Ordinal))
                return false;
            return !UniverseTravelController.DestinationSaveExists(targetId);
        }

        private void DrawTargetInfo(Rect rect, GameComponent_UniverseAnchor anchor)
        {
            RBUTheme.DrawPanel(rect, RBUTheme.Accent);
            Rect inner = rect.ContractedBy(10f);
            PlanetProfile profile = planetIndex < planets.Count ? planets[planetIndex] : null;
            MoonProfile moon = null;
            if (moonIndex >= 0 && profile != null)
            {
                string moonKey = (anchor.UniverseId ?? string.Empty) + "|" + (targetSystem ?? string.Empty) +
                                 "|" + planetIndex + "|" + moonIndex + "|" + systemX + "|" + systemY;
                MoonProfile cachedMoon;
                if (!moonCache.TryGetValue(moonKey, out cachedMoon))
                {
                    cachedMoon = StellarCatalog.DeriveMoon(anchor.UniverseId, targetSystem, planetIndex,
                        moonIndex, systemX, systemY);
                    if (moonCache.Count >= ProfileCacheLimit) moonCache.Clear();
                    moonCache[moonKey] = cachedMoon;
                }
                moon = cachedMoon;
            }

            string worldDefName = moon != null
                ? moon.WorldTypeDefName
                : profile != null ? profile.WorldTypeDefName : null;
            string displayName = moon != null
                ? moon.DisplayName
                : profile != null ? profile.DisplayName : RBUText.T("Create_NoPlanet");
            RBUStarSystemView.DrawWorldPreview(new Rect(inner.x, inner.y + 1f, 36f, 36f), worldDefName);
            RBUTheme.DrawLabel(new Rect(inner.x + 44f, inner.y, inner.width - 44f - 140f, 24f),
                displayName, RBUTheme.TextPrimary, GameFont.Medium, TextAnchor.MiddleLeft, true);
            Color previousColor = GUI.color;
            GUI.color = RBUTheme.TextPrimary;
            Widgets.CheckboxLabeled(new Rect(inner.xMax - 140f, inner.y, 140f, 26f),
                RBUText.T("Setup_ShowHidden"), ref showHiddenFactions);
            GUI.color = previousColor;
            if (profile != null)
            {
                string classLabel = RBUText.PlanetClass(
                    moon != null ? moon.PlanetClass : profile.PlanetClass);
                RBUTheme.DrawLabel(new Rect(inner.x + 44f, inner.y + 21f, inner.width - 44f, 18f),
                    classLabel, RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
            }
            RBUTheme.DrawDivider(new Rect(inner.x, inner.y + 42f, inner.width, 1f));

            float detailTop = inner.y + 48f;
            float detailHeight = Mathf.Max(70f, inner.height * 0.42f);
            Rect view = new Rect(inner.x, detailTop, inner.width, detailHeight);
            if (profile != null)
            {
                // v7.5: only RBU_WorldTypeDef worlds get a rolled biome share;
                // vanilla-class worlds hide the row instead of showing a value
                // that generation never applies.
                RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(worldDefName);
                List<string> lines = new List<string>();
                lines.Add(RBUText.T("Create_WorldClass", WorldClassName(profile, moon)));
                lines.Add(RBUText.T("Create_Rainfall", profile.Rainfall));
                if (world != null)
                    lines.Add(RBUText.T("Create_Biome",
                        RBUBiomeDisplay.PreferenceOrDistribution(profile.BiomePreference, profile.BiomeDistribution)));
                lines.Add(RBUText.T("Create_Temperature",
                    profile.TemperatureSetting, profile.TemperatureOffset));
                lines.Add(RBUText.T("Create_Population", profile.Population));
                lines.Add(RBUText.T("Create_Landmarks", profile.LandmarkDensity));
                lines.Add(RBUText.T("Create_Pollution",
                    (moon != null ? moon.Pollution : profile.Pollution).ToStringPercent()));
                lines.Add(RBUText.T("Create_PlanetSizeRow", profile.PlanetSizeClass,
                    profile.PlanetRadius.ToString("0"), profile.PlanetSubdivisions));
                lines.Add(RBUText.T("Create_CoverageShort", profile.PlanetCoverage.ToStringPercent()));
                if (moon != null)
                    lines.Add(RBUText.T("Create_MoonAtmosphere",
                        moon.Habitable ? RBUText.T("Create_Breathable") : RBUText.T("Create_VacuumShell")));
                RBUTheme.DrawStatList(view, ref detailScroll, lines);
            }

            float remaining = inner.yMax - view.yMax - 8f;
            float playerHeight = Mathf.Min(96f, Mathf.Max(56f, remaining * 0.42f));
            Rect factionBlock = new Rect(inner.x, view.yMax + 8f, inner.width,
                Mathf.Max(40f, remaining - playerHeight - 8f));
            Rect playerRect = new Rect(inner.x, factionBlock.yMax + 8f, inner.width, playerHeight);
            DrawFactionList(factionBlock, profile, anchor);
            DrawPlayerFactionPane(playerRect, anchor);
        }

        private void DrawFactionList(Rect rect, PlanetProfile profile, GameComponent_UniverseAnchor anchor)
        {
            RBUTheme.DrawLabel(new Rect(rect.x, rect.y, rect.width, 20f), RBUText.T("Setup_Factions"),
                RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
            Rect list = new Rect(rect.x, rect.y + 22f, rect.width, Mathf.Max(24f, rect.height - 22f));
            List<FactionDef> defs = profile != null ? FactionDefsFor(profile, anchor) : new List<FactionDef>();
            int absentRows = profile != null && absentFactions != null ? absentFactions.Count : 0;
            if (defs.Count == 0 && absentRows == 0)
            {
                RBUTheme.DrawLabel(list, RBUText.T("Create_NoFactions"), RBUTheme.TextMuted,
                    GameFont.Small, TextAnchor.MiddleLeft, true);
                return;
            }
            const float rowStep = 28f;
            float viewWidth = list.width - 16f;
            Widgets.BeginScrollView(list, ref factionScroll,
                new Rect(0f, 0f, viewWidth, (defs.Count + absentRows) * rowStep + 4f));
            for (int i = 0; i < defs.Count; i++)
            {
                Rect row = new Rect(0f, i * rowStep, viewWidth, rowStep - 2f);
                RBUTheme.Fill(row, (i & 1) == 1 ? RBUTheme.RowAltFill : RBUTheme.RowFill);
                RBUTheme.DrawFactionBadge(new Rect(row.x + 2f, row.y + 1f, 22f, 22f), defs[i]);
                string instance = FactionInstanceNameIndex.NameFor(anchor.UniverseId, defs[i].defName);
                RBUTheme.DrawLabel(new Rect(row.x + 30f, row.y, row.width - 34f, row.height),
                    string.IsNullOrEmpty(instance)
                        ? defs[i].LabelCap.ToString()
                        : RBUText.T("Create_FactionInstanceName", instance, defs[i].LabelCap),
                    RBUTheme.TextPrimary, GameFont.Small, TextAnchor.MiddleLeft, true);
            }
            // v7.8: greyed list of factions that did not settle here.
            for (int i = 0; i < absentRows; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(absentFactions[i].DefName);
                int flat = defs.Count + i;
                Rect row = new Rect(0f, flat * rowStep, viewWidth, rowStep - 2f);
                RBUTheme.Fill(row, (flat & 1) == 1 ? RBUTheme.RowAltFill : RBUTheme.RowFill);
                if (def != null)
                    RBUTheme.DrawFactionBadge(new Rect(row.x + 2f, row.y + 1f, 22f, 22f), def, true);
                string text = RBUText.T("Create_FactionAbsent",
                    def != null ? def.LabelCap : absentFactions[i].DefName);
                RBUTheme.DrawLabel(new Rect(row.x + 30f, row.y, row.width - 34f, row.height),
                    text, RBUTheme.TextMuted, GameFont.Small, TextAnchor.MiddleLeft, true);
            }
            Widgets.EndScrollView();
        }

        /// <summary>
        /// v7.9: the player faction is not a native faction of any single planet,
        /// so it is not listed above. Instead this pane shows where it is
        /// currently active - one row per planet that has an RBU save, which is
        /// exactly where the travel path can drop the crew back in.
        /// </summary>
        private void DrawPlayerFactionPane(Rect rect, GameComponent_UniverseAnchor anchor)
        {
            RBUTheme.DrawPanel(rect, RBUTheme.AccentGold);
            Rect inner = rect.ContractedBy(8f);
            RBUTheme.DrawLabel(new Rect(inner.x, inner.y, inner.width, 18f),
                RBUText.T("Setup_PlayerActivity"), RBUTheme.TextSecondary, GameFont.Small,
                TextAnchor.MiddleLeft, true);

            string key = (anchor != null ? anchor.UniverseId : string.Empty) + "|" + UniverseStore.SaveStamp;
            if (playerActivity == null || !string.Equals(playerActivityKey, key, StringComparison.Ordinal))
            {
                playerActivity = RBUPlanetFactionRoster.PlayerActivity(
                    UniverseStore.LoadCached(anchor != null ? anchor.UniverseId : null));
                playerActivityKey = key;
            }

            Rect body = new Rect(inner.x, inner.y + 20f, inner.width, inner.height - 20f);
            if (playerActivity.Count == 0)
            {
                RBUTheme.DrawLabel(body, RBUText.T("Setup_PlayerActivityNone"), RBUTheme.TextMuted,
                    GameFont.Small, TextAnchor.MiddleLeft, true);
                return;
            }

            float viewWidth = body.width - 16f;
            Widgets.BeginScrollView(body, ref playerFactionScroll,
                new Rect(0f, 0f, viewWidth, playerActivity.Count * 24f + 4f));
            for (int i = 0; i < playerActivity.Count; i++)
            {
                RBUPlanetFactionRoster.PlayerFactionActivity activity = playerActivity[i];
                Rect row = new Rect(0f, i * 24f, viewWidth, 22f);
                if (activity.IsCurrent)
                {
                    RBUTheme.Fill(row, RBUTheme.SelectedFill);
                    RBUTheme.Fill(new Rect(row.x, row.y, 2f, row.height), RBUTheme.AccentGold);
                }
                if (activity.FactionDef != null)
                    RBUTheme.DrawFactionBadge(new Rect(row.x + 2f, row.y + 1f, 20f, 20f), activity.FactionDef);
                string label = RBUText.T(activity.IsCurrent
                    ? "Setup_PlayerActivityRowCurrent"
                    : "Setup_PlayerActivityRow", activity.DisplayName);
                RBUTheme.DrawLabel(new Rect(row.x + 28f, row.y, row.width - 32f, row.height), label,
                    activity.IsCurrent ? RBUTheme.AccentGold : RBUTheme.TextPrimary, GameFont.Small,
                    TextAnchor.MiddleLeft, true);
            }
            Widgets.EndScrollView();
        }

        private string WorldClassName(PlanetProfile profile, MoonProfile moon)
        {
            string defName = moon != null ? moon.WorldTypeDefName : profile != null ? profile.WorldTypeDefName : null;
            if (string.IsNullOrEmpty(defName)) return RBUText.T("Create_UndefinedClass");
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(defName);
            return world != null && !string.IsNullOrEmpty(world.Label)
                ? world.Label : RBUText.T("Create_UndefinedClass");
        }

        private List<FactionDef> FactionDefsFor(PlanetProfile profile, GameComponent_UniverseAnchor anchor)
        {
            List<FactionDef> result = new List<FactionDef>();
            if (profile == null || anchor == null) return result;
            string key = (anchor.UniverseId ?? string.Empty) + "|" + (profile.PlanetId ?? string.Empty) +
                         "|" + (profile.WorldTypeDefName ?? string.Empty) +
                         "|" + showHiddenFactions + "|" + UniverseStore.SaveStamp;
            if (factionCache != null &&
                string.Equals(factionCacheKey, key, StringComparison.Ordinal))
                return factionCache;

            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(profile.WorldTypeDefName);
            UniverseDocument doc = UniverseStore.LoadCached(anchor.UniverseId);
            List<string> names = doc != null && doc.FactionDefNames.Count > 0
                ? doc.FactionDefNames : new List<string>();
            // v7.8: show only the instances that settled on this planet.
            List<RBUPlanetFactions.Slot> slots = RBUPlanetFactionRoster.SlotsFor(doc, null);
            RBUPlanetFactions.Selection selection = slots.Count > 0
                ? RBUPlanetFactionRoster.Resolve(profile.PlanetId, slots)
                : null;
            absentFactions = selection != null ? selection.Absent : null;
            IEnumerable<FactionDef> source = selection != null
                ? RBUPlanetFactionRoster.PresentDefs(selection, true)
                : names.Count > 0
                    ? ResolveDefs(names)
                    : FactionGenerator.ConfigurableFactions;
            foreach (FactionDef def in source)
            {
                if (def == null || result.Contains(def)) continue;
                if (def.hidden && !showHiddenFactions) continue;
                if (world != null && world.DisallowedFactions.Contains(def.defName) &&
                    !world.ForcedFactions.Contains(def.defName)) continue;
                result.Add(def);
            }
            factionCache = result;
            factionCacheKey = key;
            return result;
        }

        private static List<FactionDef> ResolveDefs(List<string> names)
        {
            List<FactionDef> result = new List<FactionDef>();
            foreach (string name in names)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(name);
                if (def != null) result.Add(def);
            }
            return result;
        }
    }
}
