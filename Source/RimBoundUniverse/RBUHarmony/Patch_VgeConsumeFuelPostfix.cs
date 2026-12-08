using HarmonyLib;
using RimBoundUniverse.RBUTravel;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// VGE's ConsumeFuel postfix reads launchInfo and provider state that RBU's
    /// full-fuel prefix deliberately bypasses. Suppress it only while RBU owns
    /// the ConsumeFuel call; RBUGravEngineSet applies the heatsink reduction
    /// itself via VGE's public helper.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.Building_GravEngine_ConsumeFuel_Patch", "Postfix")]
    internal static class Patch_SkipVgeConsumeFuelPostfixForRbu
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static bool Prefix()
        {
            return !RBUGravshipLaunchUtility.ConsumingFuelForRbuJump;
        }
    }
}
