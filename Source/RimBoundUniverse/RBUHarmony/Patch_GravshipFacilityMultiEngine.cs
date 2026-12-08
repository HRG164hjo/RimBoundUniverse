using RimBoundUniverse.RBUCore;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Vanilla CompGravshipFacility.CanBeActive returns false as soon as ANY
    /// engine is outside maxDistance. With multiple engines, a facility near
    /// engine B can therefore be disabled by a distant engine A. Re-check by
    /// skipping distant engines; Blocked/breakdown/outdoors are still enforced
    /// by CompGravshipThruster's own getter.
    ///
    /// v7.17: guarded with a Try/catch. Vanilla's own getter calls
    /// <c>engine.OnValidSubstructure(parent)</c>, which dereferences
    /// <c>parent.Map.info</c>; during a save load (or with the parent's map
    /// already torn down) that map can be null, and an exception thrown here
    /// escapes Root.OnGUI / MapInterfaceUpdate on EVERY frame - the UI
    /// disappears and the game stops responding. A failed facility-attachment
    /// check must never take the whole interface down, so it resolves to "not
    /// attached" and the frame keeps rendering.
    /// </summary>
    [HarmonyPatch(typeof(CompGravshipFacility), "CanBeActive", MethodType.Getter)]
    internal static class Patch_GravshipFacilityMultiEngine
    {
        private static void Postfix(CompGravshipFacility __instance, ref bool __result)
        {
            if (__result || !ModsConfig.OdysseyActive || __instance == null) return;
            ThingWithComps parent = __instance.parent;
            if (parent == null || !parent.Spawned || parent.Map == null) return;
            if (__instance.LinkedBuildings.NullOrEmpty()) return;

            try
            {
                foreach (Building_GravEngine engine in
                         parent.Map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>())
                {
                    if (engine == null || !engine.Spawned) continue;
                    if (!parent.Position.InHorDistOf(engine.Position, __instance.Props.maxDistance)) continue;
                    if (__instance.Props.onlyRequiresLooseConnection &&
                        engine.LooselyConnectedToGravEngine(parent))
                    {
                        __result = true;
                        return;
                    }
                    if (engine.OnValidSubstructure(parent))
                    {
                        __result = true;
                        return;
                    }
                }
            }
            catch (System.Exception ex)
            {
                RBULog.Dev("[RBU] Facility attachment check skipped: " + ex.GetType().Name);
            }
        }
    }
}
