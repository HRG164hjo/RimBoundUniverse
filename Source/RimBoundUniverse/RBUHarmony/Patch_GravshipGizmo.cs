using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.0: the only travel entry points are the two jump gizmos on a selected
    /// player Gravship. The old generic star-map gizmo and the Universe bottom-tab
    /// travel button were removed; UniverseMapWindow is now a destination picker
    /// opened only from these gizmos.
    /// </summary>
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(WorldObject), "GetGizmos")]
    internal static class Patch_GravshipGizmo
    {
        private static readonly Texture2D PlanetaryIcon =
            ContentFinder<Texture2D>.Get("UI/HeroArt/ExpansionIcon_Odyssey", false);
        private static readonly Texture2D InterstellarIcon =
            ContentFinder<Texture2D>.Get("UI/Commands/Inspect", false);

        static Patch_GravshipGizmo()
        {
            // v7.4: one-time VGE compatibility report (missing handles warn once).
            VgeCompat.ReportOnce();
        }

        private static Gravship cachedWorldShip;
        private static int cachedWorldShipTick = -1;
        private static List<Gizmo> cachedWorldShipGizmos;

        private static void Postfix(WorldObject __instance, ref IEnumerable<Gizmo> __result)
        {
            Gravship ship = __instance as Gravship;
            if (ship == null || ship.Faction != Faction.OfPlayer) return;
            if (cachedWorldShip == ship && cachedWorldShipTick == GenTicks.TicksGame &&
                cachedWorldShipGizmos != null)
            {
                __result = cachedWorldShipGizmos;
                return;
            }
            IEnumerable<Gizmo> source = __result;
            AddJumpGizmos(ref source, PrimaryEngine());
            cachedWorldShipGizmos = source as List<Gizmo> ?? new List<Gizmo>(source);
            cachedWorldShip = ship;
            cachedWorldShipTick = GenTicks.TicksGame;
            __result = cachedWorldShipGizmos;
        }

        internal static void AddJumpGizmos(ref IEnumerable<Gizmo> result, Building_GravEngine engine)
        {
            if (!UniverseMapWindow.HasAnchor) return;

            Command_Action planetary = MakeCommand(RBUText.T("Gizmo_PlanetaryLabel"),
                RBUText.T("Gizmo_PlanetaryDesc"),
                PlanetaryIcon, delegate
                {
                    RBUGravshipLaunchUtility.BeginJump(engine ?? PrimaryEngine(), RBUJumpMode.Interplanetary);
                });
            Command_Action interstellar = MakeCommand(RBUText.T("Gizmo_InterstellarLabel"),
                RBUText.T("Gizmo_InterstellarDesc"),
                InterstellarIcon, delegate
                {
                    RBUGravshipLaunchUtility.BeginJump(engine ?? PrimaryEngine(), RBUJumpMode.Interstellar);
                });

            List<Gizmo> list = new List<Gizmo>(result);
            // v7.4: Gizmos repaint constantly; reuse this tick's engine scan.
            List<Building_GravEngine> engines = RBUGravEngineSet.CollectCached(Find.CurrentMap);
            DisableIfNeeded(planetary, RBUJumpMode.Interplanetary, engines);
            DisableIfNeeded(interstellar, RBUJumpMode.Interstellar, engines);
            list.Add(planetary);
            list.Add(interstellar);
            result = list;
        }

        internal static Building_GravEngine PrimaryEngine()
        {
            return RBUGravEngineSet.PrimaryCached(Find.CurrentMap);
        }

        internal static Command_Action MakeCommand(string label, string desc, Texture2D icon, System.Action action)
        {
            return new Command_Action
            {
                defaultLabel = label,
                defaultDesc = desc,
                icon = icon,
                action = action
            };
        }

        internal static void DisableIfNeeded(Command_Action command, RBUJumpMode mode,
            List<Building_GravEngine> engines)
        {
            string reason = null;
            if (!RBUGravEngineSet.AdvancedDone)
                reason = RBUText.T("Gizmo_NeedAdvanced");
            else if (mode == RBUJumpMode.Interstellar && !RBUGravEngineSet.InterstellarDone)
                reason = RBUText.T("Gizmo_NeedInterstellar");
            else if (engines.Count < RBUGravshipJumpRules.MinEngines(mode))
                reason = RBUText.T("Gizmo_Require", RBUGravshipJumpRules.MinEngines(mode));
            else if (RBUGravEngineSet.EngineLockedRemotely())
                reason = RBUText.T("Gizmo_Locked");
            else
            {
                // v7.14: charging deliberately parks the engines in a
                // cooldown-like busy state (WorldComponent_RBUJumpChargeState
                // sets cooldownCompleteTick), so EnginesReady() is false. Report
                // the REAL reason first; otherwise every gizmo said "cooling
                // down" for the whole multi-day charge.
                WorldComponent_RBUJumpChargeState charge = WorldComponent_RBUJumpChargeState.Instance;
                if (charge != null && charge.IsCharging)
                {
                    reason = charge.DaysLeft > 0
                        ? RBUText.T("Gizmo_ChargingLeft", charge.DaysLeft)
                        : RBUText.T("Gizmo_Charging");
                }
                else
                {
                    reason = RBUGravEngineSet.FuelFailureReason(engines);
                    if (reason == null && !RBUGravEngineSet.EnginesReady(engines))
                        reason = RBUText.T("Gizmo_Cooling");
                    if (reason == null && charge != null &&
                        charge.State == RBUChargeState.Cooldown && mode == RBUJumpMode.Interstellar)
                        reason = charge.StatusLabel();
                }
            }
            if (reason != null) command.Disable(reason);
        }
    }

    /// <summary>
    /// v7.0.4: the player normally selects a pilot console on the map, not the
    /// Gravship world object. Vanilla/VGE console buttons come from
    /// CompPilotConsole.CompGetGizmosExtra, so the jump gizmos must be added
    /// there as well. Works for vanilla and VGE custom console defs alike.
    /// </summary>
    [HarmonyPatch(typeof(CompPilotConsole), "CompGetGizmosExtra")]
    internal static class Patch_PilotConsoleJumpGizmo
    {
        // GetGizmos is called continuously while a thing is selected. Rebuild
        // at most once per game tick instead of rescanning the map every frame.
        private static CompPilotConsole cachedConsole;
        private static int cachedTick = -1;
        private static List<Gizmo> cachedGizmos;

        private static void Postfix(CompPilotConsole __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance == null || __instance.parent == null ||
                __instance.parent.Faction != Faction.OfPlayer) return;
            Building_GravEngine engine = __instance.engine ?? Patch_GravshipGizmo.PrimaryEngine();
            if (engine == null || engine.Map == null) return;

            if (cachedConsole == __instance && cachedTick == GenTicks.TicksGame && cachedGizmos != null)
            {
                __result = cachedGizmos;
                return;
            }

            IEnumerable<Gizmo> source = __result;
            Patch_GravshipGizmo.AddJumpGizmos(ref source, engine);
            cachedGizmos = source as List<Gizmo> ?? new List<Gizmo>(source);
            cachedConsole = __instance;
            cachedTick = GenTicks.TicksGame;
            __result = cachedGizmos;
        }
    }
}
