using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// L1 centralization: with multiple engines, a gravship facility is active
    /// when it is within range of ANY engine of the array and either loosely
    /// connected to the aggregated hull or placed on the primary's (aggregated)
    /// valid substructure. Vanilla returns false as soon as any distant engine
    /// is outside maxDistance, and only checks one engine's substructure.
    ///
    /// A single engine, non-player facilities and non-Odyssey saves keep the
    /// original implementation untouched.
    /// </summary>
    [HarmonyPatch(typeof(CompGravshipFacility), "CanBeActive", MethodType.Getter)]
    internal static class Patch_GravshipFacilityMultiEngine
    {
        private static bool Prefix(CompGravshipFacility __instance, ref bool __result)
        {
            if (__instance == null || !ModsConfig.OdysseyActive) return true;
            ThingWithComps parent = __instance.parent;
            if (parent == null || !parent.Spawned || parent.Map == null) return true;
            if (parent.Faction != Faction.OfPlayer) return true;

            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(parent.Map, out engines)) return true;

            try
            {
                // Mirror CompFacility.CanBeActive's base power check.
                CompPowerTrader power = parent.TryGetComp<CompPowerTrader>();
                if (power != null && !power.PowerOn)
                {
                    __result = false;
                    return false;
                }

                CompProperties_GravshipFacility props = __instance.Props;
                if (props == null)
                {
                    __result = false;
                    return false;
                }

                for (int i = 0; i < engines.Count; i++)
                {
                    Building_GravEngine engine = engines[i];
                    if (engine == null || !engine.Spawned) continue;
                    if (!parent.Position.InHorDistOf(engine.Position, props.maxDistance)) continue;
                    if (props.onlyRequiresLooseConnection &&
                        engine.LooselyConnectedToGravEngine(parent))
                    {
                        __result = true;
                        return false;
                    }
                    if (engine.OnValidSubstructure(parent))
                    {
                        __result = true;
                        return false;
                    }
                }
                __result = false;
                return false;
            }
            catch (System.Exception ex)
            {
                RBULog.Dev("[RBU] Facility attachment check skipped: " + ex.GetType().Name);
                __result = false;
                return false;
            }
        }
    }
}
