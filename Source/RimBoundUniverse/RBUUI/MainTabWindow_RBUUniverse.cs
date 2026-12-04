using System;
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
    /// reachable from developer actions: the atmosphere layer switcher and the
    /// star map (Gravship cross-planet travel).
    /// </summary>
    public sealed class MainTabWindow_RBUUniverse : MainTabWindow
    {
        private static readonly string[] Tags =
        {
            "Surface", "RBU_LowAtmosphere", "RBU_MidAtmosphere", "RBU_HighAtmosphere", "Orbit"
        };

        public override Vector2 RequestedTabSize => new Vector2(520f, 460f);

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), "RimBound Universe");
            Text.Font = GameFont.Small;

            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            float y = 38f;
            if (anchor != null)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), "Universe: " + anchor.UniverseId);
                y += 24f;
                string systemName = anchor.System != null && !string.IsNullOrEmpty(anchor.System.Name)
                    ? anchor.System.Name
                    : RBUNames.SystemName(anchor.SystemId);
                string planetName = anchor.Planet != null && !string.IsNullOrEmpty(anchor.Planet.DisplayName)
                    ? anchor.Planet.DisplayName
                    : RBUNames.PlanetName(systemName, anchor.ActivePlanetIndex);
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), "System: " + systemName + "   Planet: " + planetName);
                y += 30f;
            }
            else
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), "No RBU universe anchor in this game.");
                y += 30f;
            }

            if (Widgets.ButtonText(new Rect(0f, y, 240f, 34f), "Open star map / travel"))
            {
                Find.WindowStack.Add(new UniverseMapWindow());
            }
            y += 44f;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, inRect.width, 26f), "Atmosphere layers");
            Text.Font = GameFont.Small;
            y += 30f;

            if (Find.WorldGrid == null)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), "No world grid.");
                return;
            }

            foreach (string tag in Tags)
            {
                PlanetLayer layer;
                bool found = Find.WorldGrid.TryGetLayerByTag(tag, out layer) && layer != null;
                string label = found
                    ? "Switch to " + tag + "  (" + layer.TilesCount + " tiles, " + layer.Connections.Count + " links)"
                    : "Not registered: " + tag;
                if (Widgets.ButtonText(new Rect(0f, y, inRect.width - 10f, 30f), label) && found)
                {
                    AcceptanceReport report = layer.CanSelectLayer();
                    if (report.Accepted)
                    {
                        PlanetLayer.Selected = layer;
                        Messages.Message("Switched to " + tag, MessageTypeDefOf.NeutralEvent, false);
                    }
                    else
                    {
                        Messages.Message("Cannot switch: " + report.Reason, MessageTypeDefOf.RejectInput, false);
                    }
                }
                y += 36f;
            }

            y += 8f;
            Widgets.Label(new Rect(0f, y, inRect.width, 22f),
                "Tip: the world map also switches layers when zooming in/out (Options > Zoom switch layer).");
        }
    }
}
