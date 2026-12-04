using System;
using RimBoundUniverse.RBUCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Universe star map (docs 3.5). Lists the current universe, known systems and
    /// the current planet's system; lets the player enter an int32 coordinate and
    /// derive the deterministic system/planet ids, then begin a trip.
    ///
    /// Travel to an already-charted destination save is the reliable path. A
    /// brand-new destination requires world generation and is exposed as an
    /// explicit (labelled experimental) action.
    /// </summary>
    public sealed class UniverseMapWindow : Window
    {
        private string coordXBuffer = "0";
        private string coordYBuffer = "0";
        private int planetIndex;
        private string planetIndexBuffer = "0";
        private string moonIndexBuffer = "-1";
        private Vector2 scroll;
        private string status = string.Empty;

        public override Vector2 InitialSize => new Vector2(720f, 620f);

        public static bool HasAnchor
        {
            get
            {
                GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
                return anchor != null && !string.IsNullOrEmpty(anchor.UniverseId);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null)
            {
                Widgets.Label(inRect, "No active RBU universe anchor.");
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), "RimBound Universe - Star Map");
            Text.Font = GameFont.Small;

            float y = 40f;
            Widgets.Label(new Rect(0f, y, inRect.width, 22f), "Universe: " + anchor.UniverseId + "  (seed " + (anchor.Universe != null ? anchor.Universe.Seed.ToString("x16") : "?") + ")");
            y += 26f;
            Widgets.Label(new Rect(0f, y, inRect.width, 22f), "Current system: " + anchor.SystemId + "  planet: " + anchor.ActivePlanetId);
            y += 30f;

            // Coordinate entry.
            Rect xRect = new Rect(0f, y, 180f, 28f);
            Rect yRect = new Rect(190f, y, 180f, 28f);
            Rect pRect = new Rect(380f, y, 110f, 28f);
            Rect mRect = new Rect(500f, y, 110f, 28f);
            coordXBuffer = Widgets.TextField(xRect, coordXBuffer);
            coordYBuffer = Widgets.TextField(yRect, coordYBuffer);
            planetIndexBuffer = Widgets.TextField(pRect, planetIndexBuffer);
            moonIndexBuffer = Widgets.TextField(mRect, moonIndexBuffer);
            Widgets.Label(new Rect(620f, y + 4f, 180f, 22f), "x / y / planet / moon (-1=planet)");
            y += 34f;

            int x, py, moonIndex;
            if (!int.TryParse(coordXBuffer, out x)) x = 0;
            if (!int.TryParse(coordYBuffer, out py)) py = 0;
            if (!int.TryParse(planetIndexBuffer, out planetIndex)) planetIndex = 0;
            if (!int.TryParse(moonIndexBuffer, out moonIndex)) moonIndex = -1;

            string targetSystem = UniverseIds.SystemId(anchor.UniverseId, x, py);
            PlanetProfile parentProfile = StellarCatalog.DerivePlanet(anchor.UniverseId, targetSystem, planetIndex, x, py);
            if (moonIndex >= parentProfile.MoonCount) moonIndex = -1;
            string targetPlanet = moonIndex >= 0
                ? UniverseIds.MoonId(UniverseIds.PlanetSeed(targetSystem, planetIndex), moonIndex)
                : UniverseIds.PlanetId(targetSystem, planetIndex);
            Widgets.Label(new Rect(0f, y, inRect.width, 22f),
                "Target system: " + targetSystem + "   " + (moonIndex >= 0 ? "moon: " : "planet: ") + targetPlanet);
            y += 26f;

            MoonProfile moonProfile = moonIndex >= 0
                ? StellarCatalog.DeriveMoon(anchor.UniverseId, targetSystem, planetIndex, moonIndex, x, py)
                : null;
            Widgets.Label(new Rect(0f, y, inRect.width, 22f),
                moonProfile != null
                    ? "Moon: " + moonProfile.SizeClass + "  r=" + moonProfile.Radius.ToString("0") +
                      "  sub=" + moonProfile.Subdivisions + "  " +
                      (moonProfile.Habitable ? "habitable" : "vacuum / " + moonProfile.BiomePreference)
                    : "Profile: " + parentProfile.PlanetClass + "  biome=" + parentProfile.BiomePreference +
                      "  temp=" + parentProfile.TemperatureOffset + "C  size=" + parentProfile.PlanetSizeClass +
                      " (r=" + parentProfile.PlanetRadius.ToString("0") + ")  moons=" + parentProfile.MoonCount);
            y += 28f;

            bool exists = UniverseTravelController.DestinationSaveExists(targetPlanet);
            string travelLabel = exists ? "Travel to charted planet" : "Generate & travel to new planet (experimental)";
            if (Widgets.ButtonText(new Rect(0f, y, 360f, 32f), travelLabel))
            {
                BeginTravel(anchor, targetSystem, targetPlanet, parentProfile, moonProfile, moonIndex,
                    exists, x, py, planetIndex);
            }
            if (Widgets.ButtonText(new Rect(370f, y, 180f, 32f), "Cancel"))
            {
                Close();
            }
            y += 40f;

            if (!string.IsNullOrEmpty(status))
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 22f), status);
                y += 26f;
            }

            // Known systems list.
            Widgets.Label(new Rect(0f, y, inRect.width, 22f), "Known systems visited:");
            y += 24f;
            Rect listRect = new Rect(0f, y, inRect.width, inRect.height - y - 10f);
            Widgets.BeginScrollView(listRect, ref scroll, new Rect(0f, 0f, inRect.width - 20f, Math.Max(24f, (anchor.Universe == null ? 0 : anchor.Universe.VisitedPlanets.Count) * 24f)));
            float row = 0f;
            if (anchor.Universe != null)
            {
                foreach (string visited in anchor.Universe.VisitedPlanets)
                {
                    Widgets.Label(new Rect(0f, row, inRect.width - 20f, 22f), visited);
                    row += 24f;
                }
            }
            if (row == 0f) Widgets.Label(new Rect(0f, 0f, inRect.width - 20f, 22f), "(none yet)");
            Widgets.EndScrollView();
        }

        private void BeginTravel(GameComponent_UniverseAnchor anchor, string systemId, string planetId,
            PlanetProfile profile, MoonProfile moonProfile, int moonIndex,
            bool exists, int systemX, int systemY, int planetIndex)
        {
            if (string.Equals(planetId, anchor.ActivePlanetId, StringComparison.Ordinal))
            {
                status = moonIndex >= 0 ? "Already on this moon." : "Already on this planet.";
                return;
            }
            if (exists)
            {
                bool ok = UniverseTravelController.TravelToExisting(anchor, systemId, planetId,
                    systemX, systemY, planetIndex, moonIndex);
                status = ok ? "Travelling..." : "Travel failed - see log.";
                if (ok) Close();
            }
            else if (moonProfile != null)
            {
                bool ok = UniverseTravelController.TravelToNewMoon(anchor, systemId, planetId, moonProfile);
                status = ok ? "Generating moon (experimental)..." : "Generation failed - see log.";
                if (ok) Close();
            }
            else
            {
                bool ok = UniverseTravelController.TravelToNewPlanet(anchor, systemId, planetId, profile);
                status = ok ? "Generating planet (experimental)..." : "Generation failed - see log.";
                if (ok) Close();
            }
        }
    }
}
