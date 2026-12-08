using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.4: one place for every soft VGE/VGE2 reflection handle. Each handle is
    /// resolved once, a missing handle warns once, and a single startup line
    /// reports which optional integrations are available. Before this, the gizmo
    /// path re-ran TypeByName/GetField every frame and a VGE update could make
    /// multi-engine support disappear with no diagnostic.
    /// </summary>
    internal static class VgeCompat
    {
        private const string VgeId = "vanillaexpanded.gravship";
        private const string Vge2Id = "vanillaexpanded.gravship2";

        private static bool resolved;
        private static bool reported;

        private static Type fuelProviderType;
        private static MethodInfo consumeFuelRatio;
        private static Type consumeFuelPatchType;
        private static MethodInfo cooldownReduction;
        private static Type trackerType;
        private static FieldInfo trackerCached;
        private static MethodInfo trackerNotify;
        private static Type combatType;
        private static PropertyInfo combatInstance;
        private static FieldInfo combatLocked;

        // v7.12: VGE's per-launch scratch data. launchSourceTile is written on
        // takeoff and read back in LandingEnded to compute a world-grid travel
        // distance; that only makes sense while both tiles belong to one world.
        private static FieldInfo extendedLaunchInfos;
        private static FieldInfo launchSourceTile;
        private static MethodInfo extendedInfoMethod;

        internal static bool VgeActive { get { return ModsConfig.IsActive(VgeId); } }
        internal static bool Vge2Active { get { return ModsConfig.IsActive(Vge2Id); } }

        private static void EnsureResolved()
        {
            if (resolved) return;
            resolved = true;
            try
            {
                if (!VgeActive && !Vge2Active) return;

                fuelProviderType = AccessTools.TypeByName("VanillaGravshipExpanded.GravshipFuelProviderUtility");
                if (fuelProviderType != null)
                {
                    MethodInfo[] methods = fuelProviderType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < methods.Length; i++)
                    {
                        if (methods[i].Name == "ConsumeFuelRatioForAllProviders" &&
                            methods[i].GetParameters().Length == 3)
                        {
                            consumeFuelRatio = methods[i];
                            break;
                        }
                    }
                }

                consumeFuelPatchType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.Building_GravEngine_ConsumeFuel_Patch");
                if (consumeFuelPatchType != null)
                {
                    cooldownReduction = consumeFuelPatchType.GetMethod("GetCooldownReduction",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }

                trackerType = AccessTools.TypeByName("VanillaGravshipExpanded.GravEngineTracker");
                if (trackerType != null)
                {
                    trackerCached = trackerType.GetField("Cached",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    trackerNotify = trackerType.GetMethod("Notify_GravEngineStateChanged",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }

                combatType = AccessTools.TypeByName("VanillaGravshipExpanded2.WorldComponent_GravshipCombat");
                if (combatType != null)
                {
                    combatInstance = combatType.GetProperty("Instance",
                        BindingFlags.Public | BindingFlags.Static);
                    combatLocked = combatType.GetField("engineLockedRemotely",
                        BindingFlags.Public | BindingFlags.Instance);
                }

                Type launchInfoPatchType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.LaunchInfo_ExposeData_Patch");
                if (launchInfoPatchType != null)
                {
                    extendedLaunchInfos = launchInfoPatchType.GetField("extendedLaunchInfos",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    extendedInfoMethod = launchInfoPatchType.GetMethod("ExtendedInfo",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
                Type extendedType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.ExtendedLaunchInfo");
                if (extendedType != null)
                    launchSourceTile = extendedType.GetField("launchSourceTile",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] VGE compatibility probe failed: " + ex.Message);
            }
        }

        /// <summary>Log the integration state once per process.</summary>
        internal static void ReportOnce()
        {
            EnsureResolved();
            if (reported) return;
            reported = true;
            if (!VgeActive && !Vge2Active)
            {
                RBULog.Message("[RBU] VGE compat: not active.");
                return;
            }
            RBULog.Message("[RBU] VGE compat: fuel=" + (consumeFuelRatio != null) +
                           " heatsink=" + (cooldownReduction != null) +
                           " tracker=" + (trackerCached != null || trackerNotify != null) +
                           " remoteLock=" + (combatInstance != null && combatLocked != null) +
                           " landingTile=" + (extendedLaunchInfos != null && launchSourceTile != null));
            if (VgeActive && consumeFuelRatio == null)
                RBULog.Warning("[RBU] VGE is active but ConsumeFuelRatioForAllProviders is missing; " +
                               "fuel will be emptied through CompRefuelable only.");
        }

        internal static bool ConsumeFuel(Building_GravEngine engine)
        {
            EnsureResolved();
            if (engine == null || consumeFuelRatio == null) return false;
            try
            {
                consumeFuelRatio.Invoke(null, new object[] { engine, 1f, null });
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] VGE fuel consumption failed on " + engine.LabelCap +
                               RBUText.T("Layer_Colon") + ex.Message);
                return false;
            }
        }

        internal static bool TryCooldownReduction(Building_GravEngine engine, out float reduction)
        {
            reduction = 0f;
            EnsureResolved();
            if (engine == null || cooldownReduction == null) return false;
            try
            {
                reduction = (float)cooldownReduction.Invoke(null, new object[] { engine });
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not apply VGE heatsink reduction: " + ex.Message);
                return false;
            }
        }

        internal static void SyncTracker(Building_GravEngine engine)
        {
            EnsureResolved();
            if (engine == null || trackerType == null) return;
            try
            {
                if (trackerCached != null) trackerCached.SetValue(null, engine);
                if (trackerNotify != null) trackerNotify.Invoke(null, new object[] { engine });
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not sync VGE grav engine tracker: " + ex.Message);
            }
        }

        /// <summary>
        /// v7.12: rebase VGE's recorded takeoff tile onto the destination world.
        /// VGE's LandingEnded Postfix calls GravshipHelper.GetDistance(source,
        /// landing). Across an RBU jump those two PlanetTiles carry PlanetLayer
        /// objects from different WorldGrids; WorldFloodFiller then indexes
        /// past the destination grid (ArgumentOutOfRangeException). VGE catches
        /// it and only logs an error, but the rest of its Postfix - including
        /// restoring LandingOutcomeDef weights - is skipped. Pointing the
        /// source at the landing tile makes the distance a harmless zero.
        /// </summary>
        internal static bool NormalizeLandingSourceTile(Gravship gravship, PlanetTile destinationTile)
        {
            EnsureResolved();
            if (!VgeActive || gravship == null || !destinationTile.Valid) return false;
            if (extendedLaunchInfos == null || launchSourceTile == null) return false;
            try
            {
                LaunchInfo info = gravship.Engine == null ? null : gravship.Engine.launchInfo;
                if (info == null) return false;
                IDictionary map = extendedLaunchInfos.GetValue(null) as IDictionary;
                if (map == null) return false;
                object extended;
                if (map.Contains(info))
                {
                    extended = map[info];
                }
                else if (extendedInfoMethod != null)
                {
                    // VGE normally creates the entry in LaunchInfo.ExposeData's
                    // postfix. A transfer file written by an older version may
                    // not have one, so use VGE's own createIfMissing path;
                    // otherwise its Postfix logs "No launch info found".
                    extended = extendedInfoMethod.Invoke(null, new object[] { info, true });
                }
                else return false;
                if (extended == null) return false;
                launchSourceTile.SetValue(extended, destinationTile);
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not normalize VGE launch source tile: " + ex.Message);
                return false;
            }
        }

        internal static bool EngineLockedRemotely()
        {
            EnsureResolved();
            if (combatType == null || combatInstance == null || combatLocked == null) return false;
            try
            {
                object instance = combatInstance.GetValue(null, null);
                if (instance == null) return false;
                object value = combatLocked.GetValue(instance);
                return value is bool && (bool)value;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
