using System.Collections.Generic;
using System.Linq;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Player-facing entry and ritual bridge for RBU gravship jumps.
    /// The actual launch is still driven by the vanilla/VGE GravshipLaunch
    /// ritual: we only replace the destination step and the launchAction.
    /// </summary>
    public static class RBUGravshipLaunchUtility
    {
        public static void BeginJump(Building_GravEngine engine, RBUJumpMode mode)
        {
            if (engine == null || engine.Map == null)
            {
                Messages.Message(RBUText.T("Msg_SelectEngine"), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (mode == RBUJumpMode.Interplanetary && !RBUGravEngineSet.AdvancedDone)
            {
                Messages.Message(RBUText.T("Gizmo_NeedAdvanced"), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (mode == RBUJumpMode.Interstellar && !RBUGravEngineSet.InterstellarDone)
            {
                Messages.Message(RBUText.T("Gizmo_NeedInterstellar"), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (RBUGravEngineSet.EngineLockedRemotely())
            {
                Messages.Message("The grav engine is locked remotely.", MessageTypeDefOf.RejectInput, false);
                return;
            }

            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(engine.Map);
            string fuelReason = RBUGravEngineSet.FuelFailureReason(engines);
            if (fuelReason != null)
            {
                Messages.Message(fuelReason, MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (engines.Count < RBUGravshipJumpRules.MinEngines(mode))
            {
                Messages.Message(RBUText.T("Rule_Require") + RBUGravshipJumpRules.MinEngines(mode) +
                                 RBUText.T("Gizmo_Engines"), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (!RBUGravEngineSet.EnginesReady(engines))
            {
                Messages.Message("Grav engines are still cooling down.", MessageTypeDefOf.RejectInput, false);
                return;
            }

            string title = mode == RBUJumpMode.Interplanetary
                ? RBUText.T("Dlg_Planetary") : RBUText.T("Dlg_Interstellar");
            string text = mode == RBUJumpMode.Interplanetary
                ? RBUText.T("Dlg_Planetary1") +
                  RBUGravshipJumpRules.InterplanetaryCooldownDays + RBUText.T("Dlg_Planetary2")
                : RBUText.T("Dlg_IS1") +
                  RBUGravshipJumpRules.InterstellarChargeDays + RBUText.T("Dlg_IS2") +
                  RBUGravshipJumpRules.ChargeFailureCooldownDays + RBUText.T("Dlg_IS3");

            Find.WindowStack.Add(new Dialog_MessageBox(text, "Confirm".Translate(),
                delegate { AfterConfirmation(engine, mode); },
                "Cancel".Translate(), null, title, true));
        }

        private static void AfterConfirmation(Building_GravEngine engine, RBUJumpMode mode)
        {
            if (mode == RBUJumpMode.Interstellar)
            {
                WorldComponent_RBUJumpChargeState charge = WorldComponent_RBUJumpChargeState.Instance;
                if (charge == null)
                {
                    Messages.Message("RBU jump-charge world component is missing.", MessageTypeDefOf.RejectInput, false);
                    return;
                }
                if (charge.IsCharging)
                {
                    Messages.Message(charge.StatusLabel(), MessageTypeDefOf.NeutralEvent, false);
                    return;
                }
                if (!charge.IsReady)
                {
                    charge.Begin(mode, string.Empty, string.Empty, 0, 0, 0, -1);
                    return;
                }
            }
            Find.WindowStack.Add(new UniverseMapWindow(mode, engine));
        }

        public static void ConfirmDestination(RBUGravshipLaunchState state)
        {
            if (state == null || state.Primary == null || state.Primary.Map == null) return;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(state.Primary.Map);
            string reason = RBUGravshipJumpRules.Validate(state.Mode, state.FromSystemId, state.ToSystemId,
                engines.Count, RBUGravEngineSet.TotalFuel(engines), RBUGravEngineSet.ShipCellCount(engines),
                RBUGravEngineSet.AllFull(engines), RBUGravEngineSet.AdvancedDone,
                RBUGravEngineSet.InterstellarDone,
                WorldComponent_RBUJumpChargeState.Instance == null ||
                WorldComponent_RBUJumpChargeState.Instance.IsReady);
            if (reason != null)
            {
                Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (!RBUGravEngineSet.EnginesReady(engines))
            {
                Messages.Message("Grav engines are still cooling down.", MessageTypeDefOf.RejectInput, false);
                return;
            }

            LastLaunchStarted = false;
            LaunchRitualOpened = false;
            RBUGravshipLaunchState.Active = state;
            CompPilotConsole console = FindConsole(engines[0]);
            if (console == null)
            {
                RBUGravshipLaunchState.Active = null;
                Messages.Message(RBUText.T("Msg_NoConsole"), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Pawn pilot = FindPilot(state.Primary.Map);
            Precept_Ritual ritual = null;
            if (pilot != null && pilot.Ideo != null)
                ritual = pilot.Ideo.GetPrecept(PreceptDefOf.GravshipLaunch) as Precept_Ritual;
            if (ritual == null && Faction.OfPlayer != null && Faction.OfPlayer.ideos != null)
                ritual = Faction.OfPlayer.ideos.GetPrecept(PreceptDefOf.GravshipLaunch) as Precept_Ritual;
            if (ritual == null)
            {
                RBUGravshipLaunchState.Active = null;
                Messages.Message(RBUText.T("Msg_NoRitual"), MessageTypeDefOf.RejectInput, false);
                return;
            }

            ritual.ShowRitualBeginWindow(console.parent, null, pilot);
            LaunchRitualOpened = true;
        }

        private static CompPilotConsole FindConsole(Building_GravEngine primary)
        {
            if (primary == null) return null;
            List<CompGravshipFacility> comps = primary.GravshipComponents;
            if (comps == null) return null;
            foreach (CompGravshipFacility comp in comps)
            {
                if (comp == null) continue;
                CompPilotConsole console = comp.parent.TryGetComp<CompPilotConsole>();
                if (console != null) return console;
            }
            return null;
        }

        private static Pawn FindPilot(Map map)
        {
            if (map == null) return null;
            List<Pawn> selected = Find.Selector == null
                ? null : Find.Selector.SelectedPawns.OfType<Pawn>().ToList();
            if (selected != null)
            {
                foreach (Pawn pawn in selected)
                    if (pawn.Faction == Faction.OfPlayer && !pawn.Downed && pawn.Spawned) return pawn;
            }
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                if (!pawn.Downed) return pawn;
            return null;
        }

        /// <summary>
        /// Called from the intercepted launchAction once the ritual succeeds.
        /// </summary>
        public static void Execute(RBUGravshipLaunchState state)
        {
            LastLaunchStarted = false;
            if (state == null || state.Primary == null || state.Primary.Map == null)
            {
                Clear();
                return;
            }
            Map map = state.Primary.Map;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
            string reason = RBUGravshipJumpRules.Validate(state.Mode, state.FromSystemId, state.ToSystemId,
                engines.Count, RBUGravEngineSet.TotalFuel(engines), RBUGravEngineSet.ShipCellCount(engines),
                RBUGravEngineSet.AllFull(engines), RBUGravEngineSet.AdvancedDone,
                RBUGravEngineSet.InterstellarDone,
                WorldComponent_RBUJumpChargeState.Instance == null ||
                WorldComponent_RBUJumpChargeState.Instance.IsReady);
            if (reason != null)
            {
                Clear();
                Messages.Message(RBUText.T("Msg_Abort") + reason, MessageTypeDefOf.NegativeEvent, true);
                return;
            }

            Building_GravEngine primary = engines[0];
            int days = state.Mode == RBUJumpMode.Interstellar
                ? RBUGravshipJumpRules.InterstellarCooldownDays
                : RBUGravshipJumpRules.InterplanetaryCooldownDays;

            // Our Execute replaces VGE's ExecuteGravshipLaunch, which normally
            // sets launchInfo and starts the Odyssey takeoff cutscene. Recreate
            // both here, otherwise TakeoffEnded never fires and the deferred
            // travel never runs.
            if (primary.launchInfo == null)
            {
                primary.launchInfo = new LaunchInfo
                {
                    pilot = state.Pilot ?? FindPilot(map),
                    copilot = state.Copilot,
                    quality = state.RitualQuality,
                    doNegativeOutcome = false
                };
            }
            ConsumingFuelForRbuJump = true;
            try { primary.ConsumeFuel(map.Tile); }
            finally { ConsumingFuelForRbuJump = false; }
            GeneratingRbuGravship = true;
            try { Find.GravshipController.InitiateTakeoff(primary, map.Tile); }
            finally { GeneratingRbuGravship = false; }
            LastLaunchStarted = true;
            if (primary.cooldownCompleteTick <= GenTicks.TicksGame)
                RBUGravEngineSet.SetBaseCooldown(engines, days);

            RBUGravshipSnapshot snapshot = RBUGravshipSnapshot.Capture(primary, engines, days);
            UniverseTravelController.PendingGravship = snapshot;
            TravelBridge.PendingJumpMode = (int)state.Mode;

            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            SystemDocument current = anchor == null ? null :
                UniverseStore.LoadSystem(anchor.UniverseId, anchor.SystemId);
            pendingTravel = state;
            RBUJumpTransitionState.Begin(state,
                current != null ? current.X : anchor == null ? 0 : anchor.SystemX,
                current != null ? current.Y : anchor == null ? 0 : anchor.SystemY,
                anchor == null ? string.Empty : anchor.ActivePlanetId);
            // The actual scene reload is deferred to TakeoffEnded so the
            // Odyssey takeoff cutscene can finish first.
            Clear();
        }

        /// <summary>True only while our ConsumeFuel prefix owns the call.</summary>
        public static bool ConsumingFuelForRbuJump;

        /// <summary>True while Odyssey extracts the Gravship; makes every engine
        /// report the union of all valid substructures as its own ship cells.</summary>
        public static bool GeneratingRbuGravship;

        /// <summary>
        /// v7.14: true while an RBU landing is running. Set by RBUGravshipArrival
        /// instead of v7.13's SuppressLandingCutscene, which targeted the whole
        /// vanilla presentation. RBU now keeps the cutscene (manned fly-in) and
        /// only replaces the parts that died with the source scene: the terrain
        /// curtain texture and the camera zoom-out.
        /// </summary>
        public static bool RbuLandingActive;

        /// <summary>
        /// Success signal for the destination window. Execute clears Active on
        /// both success and early failure, so Active cannot be used for this.
        /// </summary>
        public static bool LastLaunchStarted;

        /// <summary>True once the ritual window has been opened; the destination
        /// picker should close then, long before the launch itself succeeds.</summary>
        public static bool LaunchRitualOpened;

        private static RBUGravshipLaunchState pendingTravel;

        /// <summary>v7.4: a loaded game must not inherit an in-flight ritual from
        /// the previous process/save.</summary>
        internal static void ResetStaticState()
        {
            pendingTravel = null;
            LastLaunchStarted = false;
            LaunchRitualOpened = false;
            ConsumingFuelForRbuJump = false;
            GeneratingRbuGravship = false;
        }

        /// <summary>Called by the TakeoffEnded postfix once the cutscene ends.</summary>
        public static void ExecutePendingTravel()
        {
            RBUGravshipLaunchState state = pendingTravel;
            pendingTravel = null;
            if (state == null)
            {
                RBUJumpTransitionState.End();
                return;
            }

            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            bool ok;
            if (UniverseTravelController.DestinationSaveExists(state.ToPlanetId))
            {
                ok = UniverseTravelController.TravelToExisting(anchor, state.ToSystemId, state.ToPlanetId,
                    state.SystemX, state.SystemY, state.PlanetIndex, state.MoonIndex);
            }
            else if (state.MoonIndex >= 0)
            {
                MoonProfile moon = StellarCatalog.DeriveMoon(anchor == null ? string.Empty : anchor.UniverseId,
                    state.ToSystemId, state.PlanetIndex, state.MoonIndex, state.SystemX, state.SystemY);
                ok = UniverseTravelController.TravelToNewMoon(anchor, state.ToSystemId, state.ToPlanetId, moon);
            }
            else
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet(anchor == null ? string.Empty : anchor.UniverseId,
                    state.ToSystemId, state.PlanetIndex, state.SystemX, state.SystemY);
                ok = UniverseTravelController.TravelToNewPlanet(anchor, state.ToSystemId, state.ToPlanetId, profile);
            }

            if (!ok)
            {
                Messages.Message(RBUText.T("Msg_FailedStart"), MessageTypeDefOf.NegativeEvent, true);
                UniverseTravelController.PendingGravship = null;
                RBUJumpTransitionState.End();
            }
            else if (WorldComponent_RBUJumpChargeState.Instance != null &&
                     state.Mode == RBUJumpMode.Interstellar)
            {
                WorldComponent_RBUJumpChargeState.Instance.Consume();
            }
        }

        public static void Clear()
        {
            RBUGravshipLaunchState.Active = null;
        }
    }
}
