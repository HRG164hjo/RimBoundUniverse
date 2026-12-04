using System;
using System.Collections.Generic;
using System.Linq;
using RimBoundUniverse.RBUCore;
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
        private string status = string.Empty;
        private readonly Game previousGame;

        public override string PageTitle => "RBU Universe Setup";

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

        public override Vector2 InitialSize => new Vector2(1020f, 764f);

        public override void PreClose()
        {
            // Restore the entry-scene state. The temporary Game existed only to
            // satisfy WorldFactionsUIUtility's scenario-part lookup.
            if (Current.Game != null && Current.Game != previousGame) Current.Game = previousGame;
            base.PreClose();
        }

        /// <summary>
        /// WorldFactionsUIUtility's rows inspect Current.Game.Scenario.parts to
        /// decide whether a faction is protected by a scenario part. The setup
        /// page runs before BeginScenarioConfiguration, so supply a temporary
        /// scenario context; the scenario page replaces Current.Game later.
        /// </summary>
        private static void EnsureScenarioContext()
        {
            if (Current.Game != null && Current.Game.Scenario != null) return;
            Game.ClearCaches();
            Current.Game = new Game();
            Current.Game.InitData = new GameInitData();
            Current.Game.Scenario = ScenarioLister.ScenariosInCategory(ScenarioCategory.FromDef).FirstOrDefault()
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
            float y = main.y;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(main.x, y, main.width, 28f), "1. " + (mode == Mode.CreateNew ? "Create a new universe" : "Choose a universe"));
            Text.Font = GameFont.Small;
            y += 34f;

            if (universes.Count > 0)
            {
                Rect toggle = new Rect(main.x, y, main.width, 30f);
                if (Widgets.ButtonText(toggle, mode == Mode.CreateNew ? "Mode: Create new (click to choose existing)" : "Mode: Use existing (click to create new)"))
                {
                    mode = mode == Mode.CreateNew ? Mode.ChooseExisting : Mode.CreateNew;
                    if (mode == Mode.ChooseExisting && selectedUniverse == null && universes.Count > 0) selectedUniverse = universes[0];
                }
                y += 38f;
            }

            if (mode == Mode.ChooseExisting)
            {
                y = DrawExistingList(main, y);
            }
            else
            {
                DrawCreateForm(main, y);
            }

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

        private float DrawExistingList(Rect main, float y)
        {
            Widgets.Label(new Rect(main.x, y, main.width, 22f), "Existing universes:");
            y += 26f;
            Rect listRect = new Rect(main.x, y, main.width, 200f);
            Widgets.BeginScrollView(listRect, ref scroll, new Rect(0f, 0f, main.width - 20f, Math.Max(24f, universes.Count * 28f)));
            float row = 0f;
            foreach (UniverseDocument u in universes)
            {
                Rect rowRect = new Rect(0f, row, main.width - 20f, 26f);
                if (Widgets.ButtonText(rowRect, (selectedUniverse == u ? "[x] " : "[ ] ") + u.Id + "  seed=" + (string.IsNullOrEmpty(u.SeedText) ? "(empty)" : u.SeedText) + "  saved=" + u.CreatedUtc))
                {
                    selectedUniverse = u;
                }
                row += 28f;
            }
            Widgets.EndScrollView();
            y += 210f;
            if (selectedUniverse != null)
            {
                Widgets.Label(new Rect(main.x, y, main.width, 22f),
                    "Factions in universe: " + (selectedUniverse.FactionDefNames.Count == 0 ? "(legacy/unset)" : string.Join(", ", selectedUniverse.FactionDefNames.ToArray())));
                y += 26f;
            }
            return y;
        }

        private void DrawCreateForm(Rect main, float y)
        {
            Rect left = new Rect(main.x, y, main.width * 0.46f, main.height - (y - main.y) - 8f);
            Rect right = new Rect(main.x + main.width * 0.48f, y, main.width * 0.52f, left.height);

            Widgets.Label(new Rect(left.x, left.y, 150f, 30f), "Universe seed");
            seedBuffer = Widgets.TextField(new Rect(left.x + 155f, left.y, left.width - 320f, 30f), seedBuffer);
            if (Widgets.ButtonText(new Rect(left.xMax - 155f, left.y, 150f, 30f), "Randomize"))
            {
                seedBuffer = GenText.RandomSeedString();
            }
            float tipY = left.y + 34f;
            Widgets.Label(new Rect(left.x, tipY, left.width, 44f),
                "Leave empty for the vanilla-style fixed empty-seed hash.");

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(left.x, tipY + 48f, left.width, 26f), "2. Universe settings");
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(left.x, tipY + 80f, left.width, 44f),
                "Factions are configured on the right using RimWorld's own world-faction selector. Each configurable faction starts with one instance; use Add/Delete to change counts.");

            if (!string.IsNullOrEmpty(status))
            {
                Widgets.Label(new Rect(left.x, tipY + 132f, left.width, 44f), status);
            }

            WorldFactionsUIUtility.DoWindowContents(right, factions, factions.SetsEqual(initialFactions));
        }

        private bool TryApply()
        {
            if (mode == Mode.ChooseExisting)
            {
                if (selectedUniverse == null)
                {
                    status = "Select an existing universe first.";
                    return false;
                }
                RBUUniverseSetupState.ChooseExisting(selectedUniverse.Id);
                return true;
            }

            // Vanilla accepts an empty seed: WorldGenerator hashes the string
            // directly and StableStringHash("") is a valid fixed hash.
            string seedText = seedBuffer ?? string.Empty;
            string id = UniverseIds.NewUniverseId(seedText);
            UniverseDocument doc = UniverseStore.LoadOrCreate(id, string.Empty);
            if (doc == null)
            {
                status = "Could not create universe files.";
                return false;
            }
            doc.SeedText = seedText;
            doc.Seed = UniverseIds.Hash64("RBU:USERSEED:" + seedText);
            // v4.9: capture the configured universe size at creation time.
            doc.CoordinateLimit = UniverseSettings.CoordinateLimit;
            doc.FactionDefNames.Clear();
            foreach (FactionDef def in factions)
            {
                if (def != null) doc.FactionDefNames.Add(def.defName);
            }
            UniverseStore.SaveUniverse(id, doc);
            RBUUniverseSetupState.CreateNewUniverse(id, doc.SeedText, doc.FactionDefNames);
            return true;
        }
    }
}
