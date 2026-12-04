using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUDefs;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Dark stars must force natural light to exactly 0%. The permanent
    /// GameCondition already feeds SkyTarget.glow=0; this postfix is a small
    /// safety clamp for code paths that call ForceSetCurSkyGlow directly.
    /// </summary>
    [HarmonyPatch(typeof(SkyManager), "SkyManagerUpdate")]
    internal static class Patch_SkyLightClamp
    {
        private static readonly FieldInfo MapField = AccessTools.Field(typeof(SkyManager), "map");

        private static void Postfix(SkyManager __instance)
        {
            if (MapField == null || __instance == null) return;
            Map map = MapField.GetValue(__instance) as Map;
            if (!RBUDarkness.IsDark(map)) return;
            __instance.ForceSetCurSkyGlow(0f);
        }
    }
}
