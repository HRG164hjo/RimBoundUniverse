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
                // v7.40: "lower" is yielded first, so it lands on the LEFT and
                // "higher" on the right. GizmoGridDrawer walks x from startX
                // upwards (GizmoGridDrawer.cs:178,297), so yield order is
                // left-to-right order. Outward/up -> inward/down reads left to
                // right, and it also puts the cavern shortcut (lower) closest to
                // the rest of the colony gizmos.
                if (index - 1 >= 0)
                {
                    Gizmo lower = LayerGizmo(ordered[index - 1], "lower");
                    if (lower != null) yield return lower;
                }
                if (index + 1 < ordered.Count)
                {
                    Gizmo higher = LayerGizmo(ordered[index + 1], "higher");
                    if (higher != null) yield return higher;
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
            // v7.40: the direction word used to be concatenated as a raw English
            // literal ("higher"/"lower"), which produced the mixed-language
            // "View higher layer: atmosphere" seen in game. It now comes from a
            // translated key; the English file keeps the same wording, so
            // nothing changes for non-Chinese players.
            // v7.41: pass the BARE key. RBUText.T prefixes "RBU_" itself, so the
            // old "RBU_Layer_Higher" here resolved to "RBU_RBU_Layer_Higher",
            // missed the keyed table and fell back to printing the key name.
            string directionKey = string.Equals(direction, "higher", System.StringComparison.Ordinal)
                ? "Layer_Higher"
                : "Layer_Lower";
            string directionLabel = RBUText.T(directionKey);
            Command_Action command = new Command_Action
            {
                defaultLabel = RBUText.T("Layer_View") + directionLabel + RBUText.T("Layer_Suffix") + name + ")",
                defaultDesc = RBUText.T("Layer_Switch") + directionLabel + RBUText.T("Layer_Suffix") + name + ").",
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
