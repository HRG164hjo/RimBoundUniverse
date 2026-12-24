using System;
using System.Collections.Generic;
using System.Linq;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// Universe setup page shown before scenario selection. It either lets the
    /// player create a universe (custom seed + vanilla faction selector) or pick
    /// an existing universe from the external database.
    ///
    /// The choice is stored in <see cref="RBUUniverseSetupState"/> so the anchor
    /// can adopt it in StartedNewGame instead of minting a random universe.
    /// </summary>
    public sealed class Page_RBUUniverseSetup : Page
    {
        private enum Mode { ChooseExisting, CreateNew }

        private Mode mode;
        private string seedBuffer = string.Empty;
        private List<FactionDef> factions = new List<FactionDef>();
        private List<FactionDef> initialFactions = new List<FactionDef>();
        private List<UniverseDocument> universes = new List<UniverseDocument>();
        private UniverseDocument selectedUniverse;
        private Vector2 scroll;
        private Vector2 factionScroll;
        /// <summary>v6.13: hidden factions (Ancients, etc.) stay out by default.</summary>
        private bool showHiddenFactions;
        private string status = string.Empty;
        private bool timeDifferential;
        private readonly Game previousGame;
        private Game temporaryGame;

        public override string PageTitle => RBUText.T("Setup_Title");

        public Page_RBUUniverseSetup()
        {
            doCloseX = false;
            closeOnCancel = false;
            forcePause = true;
            absorbInputAroundWindow = true;
            layer = WindowLayer.Dialog;
            previousGame = Current.Game;
            seedBuffer = GenText.RandomSeedString();
            RefreshUniverses();
            if (universes.Count == 0)
            {
                mode = Mode.CreateNew;
            }
            else
            {
                mode = Mode.ChooseExisting;
                selectedUniverse = universes[0];
            }
            EnsureScenarioContext();
            ResetFactionCounts();
        }

        public override Vector2 InitialSize => new Vector2(1200f, 820f);

        /// <summary>
        /// Re-establish the temporary Game on every entry into the window stack.
        /// WindowStack.Add only calls PreOpen (it never re-runs the constructor),
        /// so backing out of the scenario page via Page.DoBack re-adds this very
        /// instance after PreClose already restored Current.Game to previousGame
        /// (null when starting from the main menu). Without this, DoRow's
        /// Current.Game.Scenario.parts lookup throws a NullReferenceException on
        /// every frame the page is drawn.
        /// </summary>
        public override void PreOpen()
        {
            base.PreOpen();
            EnsureScenarioContext();
        }

        public override void PreClose()
        {
            // Restore the entry-scene state. The temporary Game existed only to
            // satisfy WorldFactionsUIUtility's scenario-part lookup.
            // Only restore the Game object this page created; if another mod
            // replaced Current.Game meanwhile, leave that replacement alone.
            if (temporaryGame != null && ReferenceEquals(Current.Game, temporaryGame))
            {
                Current.Game = previousGame;
                temporaryGame = null;
            }
            base.PreClose();
        }

        /// <summary>
        /// WorldFactionsUIUtility's rows inspect Current.Game.Scenario.parts to
        /// decide whether a faction is protected by a scenario part. The setup
        /// page runs before BeginScenarioConfiguration, so supply a temporary
        /// scenario context; the scenario page replaces Current.Game later.
        ///
        /// Idempotent: safe to call from both the constructor and PreOpen. The
        /// early return keeps Game.ClearCaches out of the per-entry hot path.
        /// </summary>
        private void EnsureScenarioContext()
        {
            if (Current.Game != null && Current.Game.Scenario != null) return;
            if (Current.Game != null)
            {
                // A Game object exists but lost its Scenario (e.g. after a
                // previous PreClose/rebuild cycle). Reuse it instead of leaking
                // another one, and just restore the Scenario reference.
                Current.Game.Scenario = ResolveScenario();
                if (Current.Game.InitData == null) Current.Game.InitData = new GameInitData();
                return;
            }
            Game.ClearCaches();
            temporaryGame = new Game();
            Current.Game = temporaryGame;
            Current.Game.InitData = new GameInitData();
            Current.Game.Scenario = ResolveScenario();
        }

        private static Scenario ResolveScenario()
        {
            return ScenarioLister.ScenariosInCategory(ScenarioCategory.FromDef).FirstOrDefault()
                   ?? ScenarioDefOf.Crashlanded.scenario;
        }

        private void RefreshUniverses()
        {
            universes = UniverseStore.ListUniverses();
        }

        /// <summary>
        /// Mirrors Page_CreateWorldParams.ResetFactionCounts exactly: every
        /// configurable faction with a positive startingCountAtWorldCreation is
        /// included, including permanent enemies and hidden factions. A previous
        /// RBU filter (!CanEverBeNonHostile) removed mechanoid hives, pirates and
        /// other permanent enemies; vanilla does not apply that filter here.
        /// displayInFactionSelection is only a UI visibility flag and is handled
        /// by the vanilla selector itself, so it must not affect the data list.
        /// </summary>
        private void ResetFactionCounts()
        {
            factions = new List<FactionDef>();
            foreach (FactionDef def in FactionGenerator.ConfigurableFactions)
            {
                if (def == null || def.startingCountAtWorldCreation <= 0) continue;
                for (int i = 0; i < def.startingCountAtWorldCreation; i++) factions.Add(def);
            }
            foreach (FactionDef def in FactionGenerator.ConfigurableFactions)
            {
                if (def != null && def.replacesFaction != null)
                    factions.RemoveAll(x => x == def.replacesFaction);
            }
            initialFactions = new List<FactionDef>();
            initialFactions.AddRange(factions);
        }

        public override void DoWindowContents(Rect inRect)
        {
            DrawPageTitle(inRect);
            Rect main = GetMainRect(inRect);
            float gap = 24f;
            float leftWidth = main.width * 0.34f;
            Rect left = new Rect(main.x, main.y, leftWidth, main.height);
            Rect right = new Rect(main.x + leftWidth + gap, main.y,
                main.width - leftWidth - gap, main.height);

            DrawSectionHeader(left.x, left.y, left.width, RBUText.T("Setup_Selection"));
            float y = left.y + 34f;
            y = DrawUniverseList(left, y);
            if (Widgets.ButtonText(new Rect(left.x, y, left.width, 32f), RBUText.T("Setup_CreateNew")))
            {
                mode = Mode.CreateNew;
                status = string.Empty;
            }
            y += 42f;

            DrawSectionHeader(left.x, y, left.width, RBUText.T("Setup_Detail"));
            DrawUniverseDetail(left, y + 34f);

            DrawSectionHeader(right.x, right.y, right.width, RBUText.T("Setup_Factions"));
            DrawFactionPanel(new Rect(right.x, right.y + 34f, right.width, right.height - 34f));

            float bottomY = inRect.yMax - 38f;
            if (Widgets.ButtonText(new Rect(inRect.x, bottomY, 150f, 38f), "Cancel"))
            {
                RBUUniverseSetupState.Cancel();
                Close();
                return;
            }
            Rect nextRect = new Rect(inRect.xMax - 150f, bottomY, 150f, 38f);
            if (Widgets.ButtonText(nextRect, "Select scenario") && TryApply())
            {
                RBUUniverseSetupState.SetupPageShown = true;
                DoNext();
            }
        }

        private static void DrawSectionHeader(float x, float y, float width, string title)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(x, y, width, 28f), title);
            Text.Font = GameFont.Small;
        }

        private float DrawUniverseList(Rect column, float y)
        {
            Widgets.Label(new Rect(column.x, y, column.width, 22f), RBUText.T("Setup_Existing"));
            y += 26f;
            Rect viewport = new Rect(column.x, y, column.width, 216f);
            float rowHeight = 28f;
            float contentHeight = Math.Max(28f, universes.Count * rowHeight);
            Widgets.BeginScrollView(viewport, ref scroll, new Rect(0f, 0f, column.width - 20f, contentHeight));
            if (universes.Count == 0)
            {
                Widgets.Label(new Rect(0f, 0f, column.width - 20f, 24f), RBUText.T("Setup_None"));
            }
            for (int i = 0; i < universes.Count; i++)
            {
                UniverseDocument u = universes[i];
                Rect row = new Rect(0f, i * rowHeight, column.width - 20f, rowHeight - 2f);
                if (Widgets.ButtonText(row, (selectedUniverse == u ? "[x] " : "[ ] ") + u.Id))
                {
                    selectedUniverse = u;
                    mode = Mode.ChooseExisting;
                    status = string.Empty;
                }
            }
            Widgets.EndScrollView();
            return y + 224f;
        }

        private void DrawUniverseDetail(Rect column, float y)
        {
            float width = column.width;
            if (mode == Mode.CreateNew)
            {
                Widgets.Label(new Rect(column.x, y, 120f, 30f), RBUText.T("Setup_Seed"));
                seedBuffer = Widgets.TextField(new Rect(column.x + 126f, y, width - 266f, 30f), seedBuffer);
                if (Widgets.ButtonText(new Rect(column.xMax - 132f, y, 132f, 30f), "Randomize"))
                    seedBuffer = GenText.RandomSeedString();
                Widgets.CheckboxLabeled(new Rect(column.x, y + 38f, width, 24f),
                    RBUText.T("Setup_TimeDifferential"), ref timeDifferential);
                string timeDesc = RBUText.T("Setup_TimeDifferentialDesc");
                float descHeight = Text.CalcHeight(timeDesc, width);
                Widgets.Label(new Rect(column.x, y + 66f, width, descHeight), timeDesc);
            }
            else if (selectedUniverse != null)
            {
                Listing_Standard listing = new Listing_Standard();
                listing.Begin(new Rect(column.x, y, width, 240f));
                listing.Label(RBUText.T("Setup_Id", selectedUniverse.Id));
                listing.Label(RBUText.T("Setup_SeedLabel",
                    string.IsNullOrEmpty(selectedUniverse.SeedText) ? RBUText.T("Setup_Empty") : selectedUniverse.SeedText));
                listing.Label(RBUText.T("Setup_Created", selectedUniverse.CreatedUtc));
                listing.Label(RBUText.T("Setup_CoordLimit", selectedUniverse.CoordinateLimit));
                listing.Label(RBUText.T("Setup_StarDensity", selectedUniverse.StarDensity.ToString("0.##")));
                listing.Label(RBUText.T("Setup_MapScale", selectedUniverse.MapScale));
                listing.Label(RBUText.T("Setup_Known", selectedUniverse.KnownSystems.Count));
                listing.Label(RBUText.T("Setup_Visited", selectedUniverse.VisitedPlanets.Count));
                listing.Label(RBUText.T("Setup_FactionCount", selectedUniverse.FactionDefNames.Count));
                listing.End();
            }
            else
            {
                Widgets.Label(new Rect(column.x, y, width, 60f),
                    RBUText.T("Setup_SelectOrCreate"));
            }
            if (!string.IsNullOrEmpty(status))
                Widgets.Label(new Rect(column.x, column.yMax - 60f, width, 56f), status);
        }

        private void DrawFactionPanel(Rect rect)
        {
            Rect toggle = new Rect(rect.x, rect.y, rect.width, 26f);
            Widgets.CheckboxLabeled(toggle, RBUText.T("Setup_ShowHidden"), ref showHiddenFactions);
            Rect body = new Rect(rect.x, rect.y + 30f, rect.width, rect.height - 30f);

            if (mode == Mode.CreateNew)
            {
                // Vanilla's selector skips !displayInFactionSelection defs. Draw a
                // read-only strip below it when the player opts in to hidden ones.
                Rect selector = body;
                if (showHiddenFactions) selector.height -= 120f;
                WorldFactionsUIUtility.DoWindowContents(selector, factions,
                    factions.SetsEqual(initialFactions));
                if (showHiddenFactions)
                {
                    Rect hiddenRect = new Rect(body.x, selector.yMax + 4f, body.width, 116f);
                    DrawHiddenFactionStrip(hiddenRect, factions, null);
                }
                return;
            }

            List<string> names = new List<string>();
            List<FactionDef> defs = new List<FactionDef>();
            List<string> raw = selectedUniverse != null ? selectedUniverse.FactionDefNames : new List<string>();
            foreach (string name in raw)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(name);
                if (def != null && def.hidden && !showHiddenFactions) continue;
                names.Add(name);
                defs.Add(def);
            }

            Rect viewport = body.ContractedBy(4f);
            float contentHeight = Math.Max(30f, names.Count * 42f + 4f);
            Widgets.BeginScrollView(viewport, ref factionScroll,
                new Rect(0f, 0f, viewport.width - 20f, contentHeight));
            if (names.Count == 0)
            {
                Widgets.Label(new Rect(0f, 0f, viewport.width - 20f, 24f), RBUText.T("Setup_Legacy"));
            }
            string universeIdForNames = selectedUniverse != null ? selectedUniverse.Id : null;
            for (int i = 0; i < names.Count; i++)
            {
                Rect row = new Rect(0f, i * 42f, viewport.width - 20f, 40f);
                Widgets.DrawBoxSolid(row, new Color(0.09f, 0.09f, 0.09f, 0.6f));
                DrawFactionRow(row, defs[i], names[i], universeIdForNames);
            }
            Widgets.EndScrollView();
        }

        private static string FactionDisplay(FactionDef def, string fallbackName, string universeId)
        {
            if (def == null) return fallbackName;
            string instance = FactionInstanceNameIndex.NameFor(universeId, def.defName);
            return string.IsNullOrEmpty(instance)
                ? def.LabelCap
                : instance + "（" + def.LabelCap + "）";
        }

        private static void DrawFactionRow(Rect row, FactionDef def, string fallbackName, string universeId)
        {
            if (def == null)
            {
                Widgets.Label(new Rect(row.x + 4f, row.y, row.width - 8f, row.height), fallbackName);
                return;
            }
            Color previous = GUI.color;
            GUI.color = def.DefaultColor;
            Widgets.DrawTextureFitted(new Rect(row.x + 2f, row.y + 2f, 28f, 28f), def.FactionIcon, 1f);
            GUI.color = previous;
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(row.x + 36f, row.y, row.width - 40f, row.height),
                FactionDisplay(def, fallbackName, universeId));
        }

        private static void DrawHiddenFactionStrip(Rect rect, List<FactionDef> source, string universeId)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.04f, 0.04f, 0.04f, 0.8f));
            Widgets.Label(new Rect(rect.x + 6f, rect.y, rect.width - 12f, 20f),
                RBUText.T("Setup_Hidden"));
            float y = rect.y + 22f;
            float x = rect.x + 6f;
            float columnWidth = Mathf.Max(200f, (rect.width - 12f) * 0.5f);
            int drawn = 0;
            foreach (FactionDef def in source)
            {
                if (def == null || (!def.hidden && def.displayInFactionSelection)) continue;
                float cx = x + (drawn % 2) * columnWidth;
                float cy = y + (drawn / 2) * 30f;
                if (cy + 28f > rect.yMax) break;
                DrawFactionRow(new Rect(cx, cy, columnWidth - 8f, 28f), def, string.Empty, universeId);
                drawn++;
            }
            if (drawn == 0)
                Widgets.Label(new Rect(rect.x + 6f, y, rect.width - 12f, 20f), RBUText.T("Setup_None"));
        }

        private bool TryApply()
        {
            if (mode == Mode.ChooseExisting)
            {
                if (selectedUniverse == null)
                {
                    status = RBUText.T("Setup_SelectFirst");
                    return false;
                }
                RBUUniverseSetupState.ChooseExisting(selectedUniverse.Id);
                return true;
            }

            // Vanilla accepts an empty seed: WorldGenerator hashes the string
            // directly and StableStringHash("") is a valid fixed hash.
            string seedText = seedBuffer ?? string.Empty;
            long utcTicks = DateTime.UtcNow.Ticks;
            ulong actualSeed = UniverseIds.UserSeed(seedText, timeDifferential, utcTicks);
            string id = UniverseIds.NewUniverseId(seedText, timeDifferential, utcTicks);
            List<string> conflictIds = FindConflictingUniverseIds(id, seedText, actualSeed, timeDifferential);
            List<string> factionDefNames = CaptureFactionDefNames();
            if (conflictIds.Count > 0)
            {
                string capturedId = id;
                string capturedSeedText = seedText;
                ulong capturedSeed = actualSeed;
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    RBUText.T("Setup_OverwriteSeedConfirm"),
                    delegate
                    {
                        if (!CreateUniverse(capturedId, capturedSeedText, capturedSeed,
                                conflictIds, factionDefNames))
                            return;
                        RBUUniverseSetupState.SetupPageShown = true;
                        DoNext();
                    },
                    destructive: true,
                    title: RBUText.T("Setup_OverwriteSeedTitle")));
                return false;
            }
            return CreateUniverse(id, seedText, actualSeed, null, factionDefNames);
        }

        private List<string> CaptureFactionDefNames()
        {
            List<string> names = new List<string>();
            foreach (FactionDef def in factions)
            {
                if (def != null) names.Add(def.defName);
            }
            return names;
        }

        private static bool MatchesSeed(UniverseDocument universe, string id, string seedText,
            ulong actualSeed, bool timeDifferential)
        {
            if (universe == null) return false;
            if (string.Equals(universe.Id, id, StringComparison.Ordinal)) return true;
            if (universe.Seed == actualSeed) return true;
            return !timeDifferential && universe.Seed == 0UL &&
                   string.Equals(universe.SeedText ?? string.Empty, seedText ?? string.Empty,
                       StringComparison.Ordinal);
        }

        private static List<string> FindConflictingUniverseIds(string id, string seedText,
            ulong actualSeed, bool timeDifferential)
        {
            List<string> ids = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (UniversePaths.UniverseDirectoryExists(id) && seen.Add(id)) ids.Add(id);
            List<UniverseDocument> existing = UniverseStore.ListUniverses();
            for (int i = 0; i < existing.Count; i++)
            {
                UniverseDocument universe = existing[i];
                if (!MatchesSeed(universe, id, seedText, actualSeed, timeDifferential)) continue;
                if (string.IsNullOrEmpty(universe.Id) || !seen.Add(universe.Id)) continue;
                ids.Add(universe.Id);
            }
            return ids;
        }

        private bool CreateUniverse(string id, string seedText, ulong actualSeed,
            List<string> conflictIds, List<string> factionDefNames)
        {
            if (conflictIds != null && conflictIds.Count > 0)
            {
                for (int i = 0; i < conflictIds.Count; i++)
                {
                    if (UniverseStore.DeleteUniverse(conflictIds[i])) continue;
                    status = RBUText.T("Setup_ClearFail");
                    RefreshUniverses();
                    return false;
                }
                RBUStarSystemView.ResetCaches();
            }

            UniverseDocument doc = UniverseStore.LoadOrCreate(id, string.Empty);
            if (doc == null)
            {
                status = RBUText.T("Setup_CreateFail");
                return false;
            }
            doc.SeedText = seedText;
            doc.Seed = actualSeed;
            // v4.9/v6.0: capture the configured universe size, density and
            // star-map scale at creation time.
            doc.CoordinateLimit = UniverseSettings.CoordinateLimit;
            doc.StarDensity = UniverseSettings.StarDensity;
            doc.MapScale = UniverseSettings.MapScale;
            doc.FactionDefNames.Clear();
            if (factionDefNames != null)
            {
                for (int i = 0; i < factionDefNames.Count; i++)
                {
                    if (!string.IsNullOrEmpty(factionDefNames[i]))
                        doc.FactionDefNames.Add(factionDefNames[i]);
                }
            }
            if (!UniverseStore.SaveUniverse(id, doc))
            {
                status = RBUText.T("Setup_CreateFail");
                return false;
            }
            RBUUniverseSetupState.CreateNewUniverse(id, doc.SeedText, doc.FactionDefNames);
            return true;
        }
    }
}
