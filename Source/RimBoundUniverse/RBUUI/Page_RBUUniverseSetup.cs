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
            float gap = 20f;
            float leftWidth = main.width * 0.35f;
            Rect left = new Rect(main.x, main.y, leftWidth, main.height);
            Rect right = new Rect(main.x + leftWidth + gap, main.y,
                main.width - leftWidth - gap, main.height);

            const float selectCardHeight = 286f;
            RBUTheme.DrawSectionHeader(new Rect(left.x, left.y, left.width, 28f),
                RBUText.T("Setup_Selection"), null, RBUTheme.AccentGold);
            Rect selectCard = new Rect(left.x, left.y + 34f, left.width, selectCardHeight);
            RBUTheme.DrawPanel(selectCard, RBUTheme.AccentGold);
            Rect selectInner = selectCard.ContractedBy(12f);
            RBUTheme.DrawLabel(new Rect(selectInner.x, selectInner.y, selectInner.width, 20f),
                RBUText.T("Setup_Existing"), RBUTheme.TextSecondary, GameFont.Small,
                TextAnchor.MiddleLeft, true);
            Rect listViewport = new Rect(selectInner.x, selectInner.y + 24f, selectInner.width, 174f);
            DrawUniverseList(listViewport);
            Rect createRect = new Rect(selectInner.x, selectInner.yMax - 32f, selectInner.width, 32f);
            if (RBUTheme.DrawButton(createRect, RBUText.T("Setup_CreateNew"), mode == Mode.CreateNew))
            {
                mode = Mode.CreateNew;
                status = string.Empty;
            }

            float detailTop = selectCard.yMax + 14f;
            RBUTheme.DrawSectionHeader(new Rect(left.x, detailTop, left.width, 28f),
                RBUText.T("Setup_Detail"));
            Rect detailCard = new Rect(left.x, detailTop + 34f, left.width,
                Mathf.Max(80f, left.yMax - detailTop - 34f));
            RBUTheme.DrawPanel(detailCard);
            DrawUniverseDetail(detailCard.ContractedBy(12f));

            RBUTheme.DrawSectionHeader(new Rect(right.x, right.y, right.width, 28f),
                RBUText.T("Setup_Factions"));
            Rect factionCard = new Rect(right.x, right.y + 34f, right.width, right.height - 34f);
            RBUTheme.DrawPanel(factionCard);
            Rect factionInner = factionCard.ContractedBy(12f);
            Color previousColor = GUI.color;
            GUI.color = RBUTheme.TextPrimary;
            Widgets.CheckboxLabeled(new Rect(factionInner.x, factionInner.y, factionInner.width, 26f),
                RBUText.T("Setup_ShowHidden"), ref showHiddenFactions);
            GUI.color = previousColor;
            Rect factionBody = new Rect(factionInner.x, factionInner.y + 30f, factionInner.width,
                factionInner.height - 30f);
            DrawFactionPanel(factionBody);

            float bottomY = inRect.yMax - 38f;
            if (RBUTheme.DrawButton(new Rect(inRect.x, bottomY, 160f, 36f), RBUText.T("Common_Cancel")))
            {
                RBUUniverseSetupState.Cancel();
                Close();
                return;
            }
            Rect nextRect = new Rect(inRect.xMax - 170f, bottomY, 170f, 36f);
            if (RBUTheme.DrawButton(nextRect, RBUText.T("Setup_SelectScenario"), true) && TryApply())
            {
                RBUUniverseSetupState.SetupPageShown = true;
                DoNext();
            }
        }

        private void DrawUniverseList(Rect viewport)
        {
            const float rowStep = 32f;
            float viewWidth = viewport.width - 16f;
            float contentHeight = Mathf.Max(rowStep, universes.Count * rowStep + 2f);
            Widgets.BeginScrollView(viewport, ref scroll, new Rect(0f, 0f, viewWidth, contentHeight));
            if (universes.Count == 0)
            {
                RBUTheme.DrawLabel(new Rect(0f, 2f, viewWidth, 24f), RBUText.T("Setup_None"),
                    RBUTheme.TextMuted, GameFont.Small, TextAnchor.MiddleLeft, true);
            }
            for (int i = 0; i < universes.Count; i++)
            {
                UniverseDocument u = universes[i];
                bool selected = selectedUniverse == u;
                Rect row = new Rect(0f, i * rowStep, viewWidth, rowStep - 2f);
                bool hovered = Mouse.IsOver(row);
                RBUTheme.DrawRowBackground(row, selected, hovered, true, RBUTheme.AccentGold, (i & 1) == 1);
                Vector2 marker = new Vector2(row.x + 14f, row.y + row.height * 0.5f);
                if (selected)
                {
                    RBUTheme.DrawDisc(marker, 3.6f, RBUTheme.AccentGold);
                    RBUTheme.DrawRing(marker, 5.2f,
                        new Color(RBUTheme.AccentGold.r, RBUTheme.AccentGold.g, RBUTheme.AccentGold.b, 0.8f));
                }
                else
                {
                    RBUTheme.DrawRing(marker, 4.4f, new Color(1f, 1f, 1f, 0.28f));
                }
                RBUTheme.DrawLabel(new Rect(row.x + 26f, row.y, row.width - 30f, row.height),
                    u.Id, selected ? RBUTheme.AccentGold : RBUTheme.TextPrimary, GameFont.Small,
                    TextAnchor.MiddleLeft, true);
                if (Widgets.ButtonInvisible(row))
                {
                    selectedUniverse = u;
                    mode = Mode.ChooseExisting;
                    status = string.Empty;
                }
            }
            Widgets.EndScrollView();
        }

        private void DrawUniverseDetail(Rect inner)
        {
            float width = inner.width;
            float y = inner.y;
            if (mode == Mode.CreateNew)
            {
                RBUTheme.DrawLabel(new Rect(inner.x, y, width, 20f), RBUText.T("Setup_Seed"),
                    RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
                y += 24f;
                const float randomWidth = 96f;
                Rect fieldRect = new Rect(inner.x, y, width - randomWidth - 8f, 30f);
                seedBuffer = Widgets.TextField(fieldRect, seedBuffer);
                if (RBUTheme.DrawButton(new Rect(inner.x + width - randomWidth, y, randomWidth, 30f),
                        RBUText.T("Setup_Randomize")))
                    seedBuffer = GenText.RandomSeedString();
                y += 40f;
                Color previousColor = GUI.color;
                GUI.color = RBUTheme.TextPrimary;
                Widgets.CheckboxLabeled(new Rect(inner.x, y, width, 24f),
                    RBUText.T("Setup_TimeDifferential"), ref timeDifferential);
                GUI.color = previousColor;
                y += 28f;
                string timeDesc = RBUText.T("Setup_TimeDifferentialDesc");
                float descHeight = RBUTheme.LabelHeight(timeDesc, width);
                RBUTheme.DrawLabel(new Rect(inner.x, y, width, descHeight + 2f), timeDesc,
                    RBUTheme.TextMuted, GameFont.Small, TextAnchor.UpperLeft);
            }
            else if (selectedUniverse != null)
            {
                UniverseDocument u = selectedUniverse;
                const float rowHeight = 26f;
                float rowY = y;
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 0,
                    RBUText.T("Setup_KeyId"), u.Id);
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 1,
                    RBUText.T("Setup_KeySeed"),
                    string.IsNullOrEmpty(u.SeedText) ? RBUText.T("Setup_Empty") : u.SeedText);
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 2,
                    RBUText.T("Setup_KeyCreated"), u.CreatedUtc);
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 3,
                    RBUText.T("Setup_KeyCoordLimit"), u.CoordinateLimit.ToString());
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 4,
                    RBUText.T("Setup_KeyStarDensity"), u.StarDensity.ToString("0.##"));
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 5,
                    RBUText.T("Setup_KeyMapScale"), u.MapScale.ToString());
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 6,
                    RBUText.T("Setup_KeyKnown"), u.KnownSystems.Count.ToString());
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 7,
                    RBUText.T("Setup_KeyVisited"), u.VisitedPlanets.Count.ToString());
                DrawDetailRow(inner.x, ref rowY, width, rowHeight, 8,
                    RBUText.T("Setup_KeyFactions"), u.FactionDefNames.Count.ToString());
            }
            else
            {
                RBUTheme.DrawLabel(new Rect(inner.x, y, width, 60f),
                    RBUText.T("Setup_SelectOrCreate"), RBUTheme.TextSecondary, GameFont.Small,
                    TextAnchor.UpperLeft);
            }
            if (!string.IsNullOrEmpty(status))
            {
                float statusHeight = RBUTheme.LabelHeight(status, width);
                RBUTheme.DrawLabel(new Rect(inner.x, inner.yMax - statusHeight - 2f, width, statusHeight + 2f),
                    status, RBUTheme.Warning, GameFont.Small, TextAnchor.LowerLeft);
            }
        }

        private static void DrawDetailRow(float x, ref float y, float width, float height, int index,
            string key, string value)
        {
            Rect row = new Rect(x, y, width, height);
            if ((index & 1) == 1) RBUTheme.Fill(row, RBUTheme.RowAltFill);
            RBUTheme.DrawKeyValueRow(row, key, value);
            y += height;
        }

        private void DrawFactionPanel(Rect rect)
        {
            if (mode == Mode.CreateNew)
            {
                // Vanilla's selector skips !displayInFactionSelection defs. Draw a
                // read-only strip below it when the player opts in to hidden ones.
                Rect selector = rect;
                if (showHiddenFactions) selector.height -= 120f;
                WorldFactionsUIUtility.DoWindowContents(selector, factions,
                    factions.SetsEqual(initialFactions));
                if (showHiddenFactions)
                {
                    Rect hiddenRect = new Rect(rect.x, selector.yMax + 6f, rect.width, 112f);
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

            const float rowStep = 42f;
            float viewWidth = rect.width - 16f;
            float contentHeight = Math.Max(30f, names.Count * rowStep + 4f);
            Widgets.BeginScrollView(rect, ref factionScroll,
                new Rect(0f, 0f, viewWidth, contentHeight));
            if (names.Count == 0)
            {
                RBUTheme.DrawLabel(new Rect(0f, 2f, viewWidth, 24f), RBUText.T("Setup_Legacy"),
                    RBUTheme.TextMuted, GameFont.Small, TextAnchor.MiddleLeft, true);
            }
            string universeIdForNames = selectedUniverse != null ? selectedUniverse.Id : null;
            for (int i = 0; i < names.Count; i++)
            {
                Rect row = new Rect(0f, i * rowStep, viewWidth, rowStep - 4f);
                RBUTheme.Fill(row, (i & 1) == 1 ? RBUTheme.RowAltFill : RBUTheme.RowFill);
                FillFactionRow(row, defs[i], names[i], universeIdForNames);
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

        private static void FillFactionRow(Rect row, FactionDef def, string fallbackName, string universeId)
        {
            if (def == null)
            {
                RBUTheme.DrawLabel(new Rect(row.x + 6f, row.y, row.width - 12f, row.height),
                    fallbackName, RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
                return;
            }
            RBUTheme.DrawFactionBadge(new Rect(row.x + 4f, row.y + 4f, 32f, 32f), def);
            RBUTheme.DrawLabel(new Rect(row.x + 44f, row.y, row.width - 50f, row.height),
                FactionDisplay(def, fallbackName, universeId), RBUTheme.TextPrimary, GameFont.Small,
                TextAnchor.MiddleLeft, true);
        }

        private static void DrawFactionRow(Rect row, FactionDef def, string fallbackName, string universeId)
        {
            if (def == null)
            {
                RBUTheme.DrawLabel(new Rect(row.x + 4f, row.y, row.width - 8f, row.height),
                    fallbackName, RBUTheme.TextSecondary, GameFont.Small, TextAnchor.MiddleLeft, true);
                return;
            }
            RBUTheme.DrawFactionBadge(new Rect(row.x, row.y + 2f, 24f, 24f), def);
            RBUTheme.DrawLabel(new Rect(row.x + 30f, row.y, row.width - 30f, row.height),
                FactionDisplay(def, fallbackName, universeId), RBUTheme.TextPrimary, GameFont.Small,
                TextAnchor.MiddleLeft, true);
        }

        private static void DrawHiddenFactionStrip(Rect rect, List<FactionDef> source, string universeId)
        {
            RBUTheme.DrawPanel(rect);
            Rect inner = rect.ContractedBy(8f);
            RBUTheme.DrawLabel(new Rect(inner.x, inner.y, inner.width, 18f),
                RBUText.T("Setup_Hidden"), RBUTheme.TextSecondary, GameFont.Tiny,
                TextAnchor.MiddleLeft, true);
            float startY = inner.y + 22f;
            float columnWidth = Mathf.Max(180f, inner.width * 0.5f);
            int drawn = 0;
            foreach (FactionDef def in source)
            {
                if (def == null || (!def.hidden && def.displayInFactionSelection)) continue;
                int column = drawn % 2;
                int line = drawn / 2;
                float cx = inner.x + column * columnWidth;
                float cy = startY + line * 30f;
                if (cy + 28f > inner.yMax) break;
                DrawFactionRow(new Rect(cx, cy, columnWidth - 8f, 28f), def, string.Empty, universeId);
                drawn++;
            }
            if (drawn == 0)
                RBUTheme.DrawLabel(new Rect(inner.x, startY, inner.width, 20f), RBUText.T("Setup_None"),
                    RBUTheme.TextMuted, GameFont.Small, TextAnchor.MiddleLeft, true);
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
