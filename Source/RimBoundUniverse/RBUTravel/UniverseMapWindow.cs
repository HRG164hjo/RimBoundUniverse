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

        public override Vector2 InitialSize => new Vector2(900f, 700f);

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
                Widgets.Label(inRect, RBUText.T("Map_NoAnchor"));
                return;
            }
            Prepare(anchor);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), Mode == RBUJumpMode.Interplanetary
                ? RBUText.T("Map_TitlePlanetary") : RBUText.T("Map_TitleInterstellar"));
            Text.Font = GameFont.Small;

            Rect mapRect = new Rect(0f, 36f, inRect.width * 0.66f, inRect.height - 120f);
            Rect infoRect = new Rect(mapRect.xMax + 8f, 36f,
                inRect.width - mapRect.width - 8f, inRect.height - 120f);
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
            float y = inRect.yMax - 78f;
            string targetLabel = targetSystem + " / " + TargetPlanetId;
            Widgets.Label(new Rect(0f, y, inRect.width - 180f, 22f), RBUText.T("Map_SelectedTarget", targetLabel));
            y += 24f;

            bool sameSystem = string.Equals(targetSystem, anchor.SystemId, StringComparison.Ordinal);
            bool modeMatches = Mode == RBUJumpMode.Interplanetary ? sameSystem : !sameSystem;
            if (!modeMatches)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), Mode == RBUJumpMode.Interplanetary
                    ? RBUText.T("Map_PlanetaryMismatch") : RBUText.T("Map_InterstellarMismatch"));
            }
            else
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Map_Warning"));
            }
            y += 26f;

            if (universeView)
            {
                if (Widgets.ButtonText(new Rect(0f, y, 300f, 32f), RBUText.T("Map_PickStar")))
                    status = RBUText.T("Map_PickStarHint");
                if (Widgets.ButtonText(new Rect(310f, y, 180f, 32f), RBUText.T("Map_Cancel"))) Close();
            }
            else
            {
                bool canBegin = modeMatches &&
                                !string.Equals(TargetPlanetId, anchor.ActivePlanetId, StringComparison.Ordinal);
                if (Widgets.ButtonText(new Rect(0f, y, 360f, 32f), RBUText.T("Map_Begin")))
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
                if (Mode == RBUJumpMode.Interstellar &&
                    Widgets.ButtonText(new Rect(370f, y, 180f, 32f), RBUText.T("Map_BackToUniverse")))
                    universeView = true;
                if (Widgets.ButtonText(new Rect(560f, y, 180f, 32f), RBUText.T("Map_Cancel"))) Close();
            }

            if (!string.IsNullOrEmpty(status))
                Widgets.Label(new Rect(0f, inRect.yMax - 20f, inRect.width, 20f), status);
        }

        private void DrawTargetInfo(Rect rect, GameComponent_UniverseAnchor anchor)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.035f, 0.075f, 0.065f, 0.96f));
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

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 26f),
                moon != null ? moon.DisplayName : profile != null ? profile.DisplayName : RBUText.T("Create_NoPlanet"));
            Text.Font = GameFont.Small;
            Widgets.CheckboxLabeled(new Rect(inner.xMax - 150f, inner.y, 150f, 26f),
                RBUText.T("Setup_ShowHidden"), ref showHiddenFactions);

            Rect view = new Rect(inner.x, inner.y + 30f, inner.width, inner.height * 0.52f);
            Widgets.BeginScrollView(view, ref detailScroll, new Rect(0f, 0f, inner.width - 16f, 320f));
            if (profile != null)
            {
                // v7.5: only RBU_WorldTypeDef worlds get a rolled biome share;
                // vanilla-class worlds hide the row instead of showing a value
                // that generation never applies.
                RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(
                    moon != null ? moon.WorldTypeDefName : profile.WorldTypeDefName);
                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(0f, 0f, inner.width - 16f, 320f));
                listing.Label(RBUText.T("Create_WorldClass", WorldClassName(profile, moon)));
                listing.Label(RBUText.T("Create_Rainfall", profile.Rainfall));
                if (world != null)
                    listing.Label(RBUText.T("Create_Biome",
                        RBUBiomeDisplay.PreferenceOrDistribution(profile.BiomePreference, profile.BiomeDistribution)));
                listing.Label(RBUText.T("Create_Temperature",
                    profile.TemperatureSetting, profile.TemperatureOffset));
                listing.Label(RBUText.T("Create_Population", profile.Population));
                listing.Label(RBUText.T("Create_Landmarks", profile.LandmarkDensity));
                listing.Label(RBUText.T("Create_Pollution",
                    (moon != null ? moon.Pollution : profile.Pollution).ToStringPercent()));
                listing.Label(RBUText.T("Create_PlanetSizeRow", profile.PlanetSizeClass,
                    profile.PlanetRadius.ToString("0"), profile.PlanetSubdivisions));
                listing.Label(RBUText.T("Create_CoverageShort", profile.PlanetCoverage.ToStringPercent()));
                if (moon != null)
                    listing.Label(RBUText.T("Create_MoonAtmosphere",
                        moon.Habitable ? RBUText.T("Create_Breathable") : RBUText.T("Create_VacuumShell")));
                listing.End();
            }
            Widgets.EndScrollView();

            float remaining = inner.yMax - view.yMax - 8f;
            float playerHeight = Mathf.Min(96f, Mathf.Max(56f, remaining * 0.42f));
            Rect factionRect = new Rect(inner.x, view.yMax + 8f, inner.width, remaining - playerHeight - 6f);
            Rect playerRect = new Rect(inner.x, factionRect.yMax + 6f, inner.width, playerHeight);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(factionRect.x, factionRect.y, factionRect.width, 20f),
                RBUText.T("Setup_Factions"));
            List<FactionDef> defs = FactionDefsFor(profile, anchor);
            if (defs.Count == 0)
            {
                Widgets.Label(new Rect(factionRect.x, factionRect.y + 22f, factionRect.width, 24f),
                    RBUText.T("Create_NoFactions"));
                return;
            }
            Rect factionView = new Rect(factionRect.x, factionRect.y + 22f, factionRect.width, factionRect.height - 22f);
            int absentRows = absentFactions != null ? absentFactions.Count : 0;
            Widgets.BeginScrollView(factionView, ref factionScroll,
                new Rect(0f, 0f, factionRect.width - 16f, (defs.Count + absentRows) * 26f + 4f));
            for (int i = 0; i < defs.Count; i++)
            {
                FactionDef def = defs[i];
                Color previous = GUI.color;
                GUI.color = def.DefaultColor;
                Widgets.DrawTextureFitted(new Rect(0f, i * 26f, 22f, 22f), def.FactionIcon, 1f);
                GUI.color = previous;
                string instance = FactionInstanceNameIndex.NameFor(anchor.UniverseId, def.defName);
                Widgets.Label(new Rect(28f, i * 26f, factionRect.width - 44f, 24f),
                    string.IsNullOrEmpty(instance)
                        ? def.LabelCap.ToString()
                        : RBUText.T("Create_FactionInstanceName", instance, def.LabelCap));
            }
            // v7.8: greyed list of factions that did not settle here.
            int absentCount = absentFactions != null ? absentFactions.Count : 0;
            for (int i = 0; i < absentCount; i++)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(absentFactions[i].DefName);
                int flat = defs.Count + i;
                string text = RBUText.T("Create_FactionAbsent",
                    def != null ? def.LabelCap : absentFactions[i].DefName);
                Color previous = GUI.color;
                GUI.color = new Color(0.55f, 0.55f, 0.55f, 1f);
                Widgets.Label(new Rect(28f, flat * 26f, factionRect.width - 44f, 24f), text);
                GUI.color = previous;
            }
            Widgets.EndScrollView();

            DrawPlayerFactionPane(playerRect, anchor);
        }

        /// <summary>
        /// v7.9: the player faction is not a native faction of any single planet,
        /// so it is not listed above. Instead this pane shows where it is
        /// currently active - one row per planet that has an RBU save, which is
        /// exactly where the travel path can drop the crew back in.
        /// </summary>
        private void DrawPlayerFactionPane(Rect rect, GameComponent_UniverseAnchor anchor)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.06f, 0.09f, 0.07f, 0.9f));
            Rect inner = rect.ContractedBy(6f);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 20f), RBUText.T("Setup_PlayerActivity"));

            string key = (anchor != null ? anchor.UniverseId : string.Empty) + "|" + UniverseStore.SaveStamp;
            if (playerActivity == null || !string.Equals(playerActivityKey, key, StringComparison.Ordinal))
            {
                playerActivity = RBUPlanetFactionRoster.PlayerActivity(
                    UniverseStore.LoadCached(anchor != null ? anchor.UniverseId : null));
                playerActivityKey = key;
            }

            Rect body = new Rect(inner.x, inner.y + 22f, inner.width, inner.height - 22f);
            if (playerActivity.Count == 0)
            {
                Widgets.Label(body, RBUText.T("Setup_PlayerActivityNone"));
                return;
            }

            Widgets.BeginScrollView(body, ref playerFactionScroll,
                new Rect(0f, 0f, body.width - 16f, playerActivity.Count * 24f + 4f));
            for (int i = 0; i < playerActivity.Count; i++)
            {
                RBUPlanetFactionRoster.PlayerFactionActivity activity = playerActivity[i];
                Color previous = GUI.color;
                if (activity.FactionDef != null)
                {
                    GUI.color = activity.FactionDef.DefaultColor;
                    Widgets.DrawTextureFitted(new Rect(0f, i * 24f, 20f, 20f), activity.FactionDef.FactionIcon, 1f);
                }
                GUI.color = previous;
                string label = RBUText.T(activity.IsCurrent
                    ? "Setup_PlayerActivityRowCurrent"
                    : "Setup_PlayerActivityRow", activity.DisplayName);
                Widgets.Label(new Rect(26f, i * 24f, body.width - 42f, 22f), label);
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
