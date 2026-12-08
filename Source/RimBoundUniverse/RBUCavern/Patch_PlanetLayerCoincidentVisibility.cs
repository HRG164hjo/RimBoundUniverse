using HarmonyLib;
using RimWorld.Planet;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.4: RBU_Caverns occupies the same sphere as the root surface layer, so
    /// the two meshes are coincident and must never be drawn together
    /// (vanilla PlanetLayer.cs:127 returns true for every layer, and
    /// WorldRenderer.cs:267-284 draws every visible layer). Only the selected
    /// layer of the pair renders; patching PlanetLayer.Visible also removes the
    /// hidden layer from the raycast set (AllVisibleDrawLayers) and from dirty
    /// layer regeneration, exactly like an invisible vanilla layer.
    /// </summary>
    [HarmonyPatch(typeof(PlanetLayer), "get_Visible")]
    internal static class Patch_PlanetLayerCoincidentVisibility
    {
        private static void Postfix(PlanetLayer __instance, ref bool __result)
        {
            RBU_CavernUtility.ResolveCoincidentVisibility(__instance, ref __result);
        }
    }

    /// <summary>
    /// v5.4: the collider half of the same problem. GenWorld.cs:68 does a plain
    /// Physics.Raycast, which returns whichever of the two coincident colliders
    /// Unity lists first; if it is the surface collider while the caves are
    /// selected, GetTileFromRayHit finds no matching draw layer and the click is
    /// lost. WorldTerrainColliderManager.EnsureRaycastCollidersUpdated toggles
    /// collider GameObjects by PlanetLayer.Raycastable, so gating Raycastable by
    /// the same pair rule leaves exactly one active collider per sphere.
    /// </summary>
    [HarmonyPatch(typeof(PlanetLayer), "get_Raycastable")]
    internal static class Patch_PlanetLayerCoincidentRaycastable
    {
        private static void Postfix(PlanetLayer __instance, ref bool __result)
        {
            RBU_CavernUtility.ResolveCoincidentRaycastable(__instance, ref __result);
        }
    }
}
