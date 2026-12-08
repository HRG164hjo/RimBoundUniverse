using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUUI
{
    /// <summary>
    /// Visible entry point for the two features that were previously only
    /// reachable from developer actions: the planet layer switcher and the star
    /// map (Gravship cross-planet travel).
    ///
    /// v6.2: the layer list is no longer a hard-coded tag table. Older builds
    /// listed eight fixed tags (including the retired three-tone atmosphere
    /// tags), so a planet that only has Surface + Atmosphere + Orbit showed five
    /// "Not registered" rows, and because the rows were drawn at a fixed y with
    /// no scroll view everything below the tab bottom was clipped. The list is
    /// now built from <see cref="WorldGrid.PlanetLayers"/> (i.e. exactly the
    /// layers this world registered) and drawn inside a scroll view.
    /// </summary>
    public sealed class MainTabWindow_RBUUniverse : MainTabWindow
    {
        private const float RowHeight = 30f;
        private const float RowStep = 36f;
        private const float TipHeight = 48f;

        private Vector2 layerScroll;

        public override Vector2 RequestedTabSize => new Vector2(520f, 460f);

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), RBUText.T("Tab_Title"));
            Text.Font = GameFont.Small;

            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            float y = 38f;
            if (anchor != null)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Map_Universe") + anchor.UniverseId);
                y += 24f;
                string systemName = anchor.System != null && !string.IsNullOrEmpty(anchor.System.Name)
                    ? anchor.System.Name
                    : RBUNames.SystemName(anchor.SystemId);
                string planetName = anchor.Planet != null && !string.IsNullOrEmpty(anchor.Planet.DisplayName)
                    ? anchor.Planet.DisplayName
                    : RBUNames.PlanetName(systemName, anchor.ActivePlanetIndex);
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_System") + systemName + RBUText.T("Tab_Planet") + planetName);
                y += 30f;
            }
            else
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_NoAnchor"));
                y += 30f;
            }

            Text.Font = GameFont.Medium;
            List<PlanetLayer> layers = CollectLayers();
            Widgets.Label(new Rect(0f, y, inRect.width, 26f),
                layers.Count > 1 ? RBUText.T("Tab_Layers") + layers.Count + ")" : "Planet layers");
            Text.Font = GameFont.Small;
            y += 30f;

            if (layers.Count == 0)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), RBUText.T("Tab_NoLayers"));
                DrawTip(inRect);
                return;
            }

            Rect outRect = new Rect(0f, y, inRect.width, Mathf.Max(RowHeight + 8f, inRect.height - y - TipHeight));
            Rect viewRect = new Rect(0f, 0f, outRect.width - 20f, Mathf.Max(outRect.height, layers.Count * RowStep));

            Widgets.BeginScrollView(outRect, ref layerScroll, viewRect);
            float rowY = 0f;
            for (int i = 0; i < layers.Count; i++)
            {
                PlanetLayer layer = layers[i];
                if (layer == null) continue;
                bool isCurrent = layer.IsSelected;
                AcceptanceReport report = isCurrent ? AcceptanceReport.WasAccepted : layer.CanSelectLayer();
                bool usable = report.Accepted && !isCurrent;
                string label = LayerLabel(layer, isCurrent, report);

                bool prevEnabled = GUI.enabled;
                GUI.enabled = usable;
                if (Widgets.ButtonText(new Rect(0f, rowY, viewRect.width, RowHeight), label) && usable)
                {
                    AcceptanceReport select = layer.CanSelectLayer();
                    if (select.Accepted)
                    {
                        PlanetLayer.Selected = layer;
                        Messages.Message(RBUText.T("Tab_Switched") + LayerTag(layer), MessageTypeDefOf.NeutralEvent, false);
                    }
                    else
                    {
                        Messages.Message(RBUText.T("Tab_CannotSwitch") + (select.Reason.NullOrEmpty() ? RBUText.T("Tab_NotSelectable") : select.Reason),
                            MessageTypeDefOf.RejectInput, false);
                    }
                }
                GUI.enabled = prevEnabled;
                rowY += RowStep;
            }
            Widgets.EndScrollView();

            DrawTip(inRect);
        }

        private static void DrawTip(Rect inRect)
        {
            Rect tipRect = new Rect(0f, inRect.height - TipHeight, inRect.width, TipHeight);
            Widgets.Label(tipRect,
                RBUText.T("Tab_Tip"));
        }

        /// <summary>
        /// The layers actually present in this world, ordered along the layer
        /// graph: starting at the surface and walking its connections (so the
        /// atmosphere chain reads outward), then any layer that is not wired to
        /// the graph (the drill-only cavern shell) appended by layer id.
        /// </summary>
        private static List<PlanetLayer> CollectLayers()
        {
            List<PlanetLayer> result = new List<PlanetLayer>();
            WorldGrid grid = Find.WorldGrid;
            if (grid == null || grid.PlanetLayers == null) return result;

            List<PlanetLayer> all = new List<PlanetLayer>(grid.PlanetLayers.Values);
            all.Sort((a, b) => a.LayerID.CompareTo(b.LayerID));

            HashSet<int> seen = new HashSet<int>();
            Queue<PlanetLayer> queue = new Queue<PlanetLayer>();
            PlanetLayer surface = grid.Surface;
            if (surface != null)
            {
                queue.Enqueue(surface);
                seen.Add(surface.LayerID);
            }
            while (queue.Count > 0)
            {
                PlanetLayer current = queue.Dequeue();
                result.Add(current);
                foreach (KeyValuePair<PlanetLayer, PlanetLayerConnection> pair in current.Connections)
                {
                    PlanetLayer next = pair.Key;
                    if (next == null || next == current) continue;
                    if (seen.Add(next.LayerID)) queue.Enqueue(next);
                }
            }

            for (int i = 0; i < all.Count; i++)
            {
                PlanetLayer layer = all[i];
                if (layer == null || !seen.Add(layer.LayerID)) continue;
                result.Add(layer);
            }
            return result;
        }

        private static string LayerTag(PlanetLayer layer)
        {
            if (!string.IsNullOrEmpty(layer.ScenarioTag)) return layer.ScenarioTag;
            return layer.Def != null ? layer.Def.defName : "layer " + layer.LayerID;
        }

        private static string LayerLabel(PlanetLayer layer, bool isCurrent, AcceptanceReport report)
        {
            string tag = LayerTag(layer);
            string name = layer.Def != null && !string.IsNullOrEmpty(layer.Def.label) ? layer.Def.label : tag;
            string suffix = string.Equals(name, tag) ? "" : " (" + tag + ")";
            string label = (isCurrent ? RBUText.T("Tab_Current") : "") + name + suffix + "  " +
                           layer.TilesCount + RBUText.T("Tab_Tiles");
            if (isCurrent) return label;
            if (!report.Accepted)
                label += "  - " + (report.Reason.NullOrEmpty() ? RBUText.T("Tab_NotSelectable") : report.Reason);
            return label;
        }
    }
}
