using System;
using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v6.15: vanilla emits one bottom-left gizmo per registered layer, which
    /// made the stack noisy and left the cavern layer hard to find. Replace
    /// them with exactly two navigation gizmos relative to the selected layer:
    /// "higher" (next larger radius) and "lower" (next smaller radius).
    /// From Surface this gives Atmosphere and Caverns side by side.
    /// Every other gizmo (caravan, jump-to, and anything other mods add) is
    /// preserved by post-filtering vanilla's result instead of replacing the
    /// whole method.
    /// </summary>
    [HarmonyPatch(typeof(WorldGrid), "GetGizmos")]
    internal static class Patch_LayerGizmoNormalization
    {
        private static readonly List<PlanetLayer> ordered = new List<PlanetLayer>();

        private static void Postfix(WorldGrid __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__result == null || Current.ProgramState == ProgramState.Entry) return;
            WorldGrid grid = __instance ?? Find.WorldGrid;
            if (grid == null || grid.PlanetLayers == null) return;

            ordered.Clear();
            foreach (PlanetLayer layer in grid.PlanetLayers.Values)
                if (layer != null) ordered.Add(layer);
            int count = ordered.Count;
            if (count == 0) return;
            ordered.Sort((a, b) => a.Radius.CompareTo(b.Radius));

            PlanetLayer selected = PlanetLayer.Selected;
            int index = selected == null ? -1 : ordered.IndexOf(selected);

            List<Gizmo> original = new List<Gizmo>(__result);
            List<Gizmo> result = new List<Gizmo>(original.Count + 2);

            if (index >= 0)
            {
                // v7.40: "lower" is yielded first, so it lands on the LEFT and
                // "higher" on the right. GizmoGridDrawer walks x from startX
                // upwards, so yield order is left-to-right order.
                if (index - 1 >= 0)
                {
                    Gizmo lower = LayerGizmo(ordered[index - 1], "lower");
                    if (lower != null) result.Add(lower);
                }
                if (index + 1 < count)
                {
                    Gizmo higher = LayerGizmo(ordered[index + 1], "higher");
                    if (higher != null) result.Add(higher);
                }
            }

            for (int i = 0; i < original.Count; i++)
            {
                Gizmo gizmo = original[i];
                if (gizmo == null || IsVanillaLayerSelectGizmo(gizmo)) continue;
                result.Add(gizmo);
            }
            __result = result;
        }

        /// <summary>
        /// Vanilla's layer-selection Command_Action closures are compiled into a
        /// compiler-generated display class nested inside WorldGrid; identity by
        /// delegate target type avoids matching any other mod's layer-like gizmo
        /// (and avoids comparing translated labels).
        /// </summary>
        private static bool IsVanillaLayerSelectGizmo(Gizmo gizmo)
        {
            Command_Action command = gizmo as Command_Action;
            if (command == null || command.action == null) return false;
            Type declaring = command.action.Method.DeclaringType;
            return declaring != null &&
                   (declaring == typeof(WorldGrid) || declaring.DeclaringType == typeof(WorldGrid));
        }

        private static Gizmo LayerGizmo(PlanetLayer layer, string direction)
        {
            if (layer == null) return null;
            string name = !string.IsNullOrEmpty(layer.Def.label)
                ? layer.Def.label
                : layer.Def.defName ?? "layer";
            AcceptanceReport report = layer.CanSelectLayer();
            // v7.40: direction word comes from a translated key.
            // v7.41: pass the BARE key; RBUText.T prefixes "RBU_" itself.
            string directionKey = string.Equals(direction, "higher", StringComparison.Ordinal)
                ? "Layer_Higher"
                : "Layer_Lower";
            string directionLabel = RBUText.T(directionKey);
            Command_Action command = new Command_Action
            {
                defaultLabel = RBUText.T("Layer_View", directionLabel, name),
                defaultDesc = RBUText.T("Layer_Switch", directionLabel, name),
                icon = layer.Def.ViewGizmoTexture ?? BaseContent.BadTex,
                action = delegate
                {
                    AcceptanceReport select = layer.CanSelectLayer();
                    if (select.Accepted) PlanetLayer.Selected = layer;
                    else if (!select.Reason.NullOrEmpty())
                        Messages.Message(select.Reason, MessageTypeDefOf.RejectInput, false);
                }
            };
            if (!report.Accepted) command.Disable(report.Reason);
            return command;
        }
    }
}
