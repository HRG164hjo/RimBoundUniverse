using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Makes the RBU primary engine visible and re-selectable. Marked engines
    /// use the Odyssey expansion icon; unmarked engines use the "not owned"
    /// icon, so the pair reads as a clear on/off state in the UI.
    /// </summary>
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(Building_GravEngine), "GetGizmos")]
    internal static class Patch_EnginePrimaryGizmo
    {
        private static readonly Texture2D PrimaryIcon =
            ContentFinder<Texture2D>.Get("UI/HeroArt/ExpansionIcon_Odyssey", false);
        private static readonly Texture2D NotPrimaryIcon =
            ContentFinder<Texture2D>.Get("UI/HeroArt/NotOwned_Odyssey", false);

        private static void Postfix(Building_GravEngine __instance, ref IEnumerable<Gizmo> __result)
        {
            if (!RBUGravEngineSet.AdvancedDone || !__instance.Spawned ||
                __instance.Faction != Faction.OfPlayer) return;

            bool primary = RBUGravEngineSet.IsPrimary(__instance);
            Command_Action command = new Command_Action
            {
                defaultLabel = primary
                    ? RBUText.T("Primary_IsPrimary")
                    : RBUText.T("Primary_SetPrimary"),
                defaultDesc = primary
                    ? RBUText.T("Primary_CurrentDesc")
                    : RBUText.T("Primary_SetDesc"),
                icon = primary ? PrimaryIcon : NotPrimaryIcon,
                action = primary ? null : delegate { RBUGravEngineSet.SetPrimary(__instance); }
            };
            if (primary) command.Disable(RBUText.T("Primary_CurrentReason"));

            List<Gizmo> list = new List<Gizmo>(__result);
            list.Add(command);
            __result = list;
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "GetInspectString")]
    internal static class Patch_EnginePrimaryInspect
    {
        private static void Postfix(Building_GravEngine __instance, ref string __result)
        {
            if (!RBUGravEngineSet.AdvancedDone || !__instance.Spawned) return;
            bool primary = RBUGravEngineSet.IsPrimary(__instance);
            __result += "\n" + RBUText.T("Primary_Inspect") + " " +
                        (primary ? RBUText.T("Primary_Yes") : RBUText.T("Primary_No"));
        }
    }
}
