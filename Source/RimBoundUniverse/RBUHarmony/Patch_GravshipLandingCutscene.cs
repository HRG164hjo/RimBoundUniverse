using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.13: the vanilla gravship landing cutscene is restored.
    ///
    /// v7.11 forced timeLeft = 0 here because the 10-second captured-ship
    /// animation was suspected of causing the black screen. v7.12 proved the
    /// real cause was earlier, in InitiateLanding: the terrain curtain was
    /// textured from a Capture taken in the takeoff scene, which does not exist
    /// after an RBU Play-scene reload. v7.14 keeps the whole presentation and
    /// only swaps that one texture for a fading solid quad
    /// (RBULandingPresentation / Patch_GravshipLandingCurtain).
    ///
    /// This patch no longer skips anything. It only repairs timeLeft if a
    /// third-party postfix cleared it, so an RBU landing still gets the full
    /// 10-second touchdown when the player has cutscenes enabled.
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "BeginLandingCutscene")]
    internal static class Patch_RbuLandingCutsceneRestore
    {
        private static readonly FieldInfo TimeLeft =
            AccessTools.Field(typeof(WorldComponent_GravshipController), "timeLeft");

        private static void Postfix(WorldComponent_GravshipController __instance)
        {
            if (!RBUJumpTransitionState.SuppressLandingCutscene) return;
            if (!Prefs.GravshipCutscenes) return;
            float left = TimeLeft != null ? (float)TimeLeft.GetValue(__instance) : 10f;
            if (left > 0f) return;
            TimeLeft?.SetValue(__instance, 10f);
            RBULog.Message("[RBU] Restored the vanilla gravship landing cutscene after an external skip.");
        }
    }
}
