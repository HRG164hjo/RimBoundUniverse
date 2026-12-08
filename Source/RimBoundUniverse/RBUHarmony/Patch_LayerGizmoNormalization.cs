using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v6.15: vanilla emits one bottom-left gizmo per registered layer, which
    /// made the stack noisy and left the cavern layer hard to find. Replace
    /// them with exactly two navigation gizmos relative to the selected layer:
    /// "higher" (next larger radius) and "lower" (next smaller radius).
    /// From Surface this gives Atmosphere and Caverns side by side.
    /// The vanilla caravan gizmo is preserved.
    /// </summary>
    [HarmonyPatch(typeof(WorldGrid), "GetGizmos")]
    internal static class Patch_LayerGizmoNormalization
    {
        private static bool Prefix(ref IEnumerable<Gizmo> __result)
        {
            __result = BuildGizmos();
            return false;
        }

        private static IEnumerable<Gizmo> BuildGizmos()
        {
            if (Current.ProgramState == ProgramState.Entry) yield break;

            WorldGrid grid = Find.WorldGrid;
            if (grid == null || grid.PlanetLayers == null) yield break;

            List<PlanetLayer> ordered = grid.PlanetLayers.Values
                .Where(layer => layer != null)
                .OrderBy(layer => layer.Radius)
                .ToList();
            PlanetLayer selected = PlanetLayer.Selected;
            int index = selected == null ? -1 : ordered.IndexOf(selected);

            if (index >= 0)
            {
                if (index + 1 < ordered.Count)
                {
                    Gizmo higher = LayerGizmo(ordered[index + 1], "higher");
                    if (higher != null) yield return higher;
                }
                if (index - 1 >= 0)
                {
                    Gizmo lower = LayerGizmo(ordered[index - 1], "lower");
                    if (lower != null) yield return lower;
                }
            }

            // Vanilla appends this after the layer gizmos; keep it so the
            // normalization doesn't remove caravan access from the world view.
            Gizmo caravan;
            if (!Find.WindowStack.IsOpen<WorldInspectPane>() &&
                WorldGizmoUtility.TryGetCaravanGizmo(out caravan) && caravan != null)
                yield return caravan;
        }

        private static Gizmo LayerGizmo(PlanetLayer layer, string direction)
        {
            if (layer == null) return null;
            string name = !string.IsNullOrEmpty(layer.Def.label)
                ? layer.Def.label
                : layer.Def.defName ?? "layer";
            AcceptanceReport report = layer.CanSelectLayer();
            Command_Action command = new Command_Action
            {
                defaultLabel = RBUText.T("Layer_View") + direction + " layer: " + name,
                defaultDesc = RBUText.T("Layer_Switch") + direction + RBUText.T("Layer_Suffix") + name + ").",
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
