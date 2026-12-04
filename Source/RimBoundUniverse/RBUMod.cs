using System;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimBoundUniverse.RBUHarmony;
using UnityEngine;
using Verse;

namespace RimBoundUniverse
{
    /// <summary>
    /// Entry point. Harmony setup follows WhelingnortherAlliance's WNAMod pattern
    /// (mod constructor + PatchAll of the executing assembly).
    ///
    /// v3.6 adds a ModSettings page for planet size tiers.
    /// </summary>
    public sealed class RBUMod : Mod
    {
        private const string HarmonyId = "hrg164hjo.rimbounduniverse";

        private readonly RBUSettings settings;

        public RBUMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<RBUSettings>();
            if (settings != null) settings.Apply();

            try
            {
                Harmony harmony = new Harmony(HarmonyId);
                PatchAllSafely(harmony, Assembly.GetExecutingAssembly());
                TryPatchWnaGenerate(harmony);
                Patch_FactionLimit.Install(harmony);
                UniversePaths.MigrateLegacyUniverses();
                RBULog.Message("Harmony patches applied (RimBoundUniverse.dll).");
            }
            catch (Exception ex)
            {
                RBULog.Error("Harmony patching failed: " + ex);
            }
        }

        public override string SettingsCategory()
        {
            return "RimBound Universe";
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            if (settings != null) settings.Apply();
        }

        private Vector2 settingsScroll;

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (settings == null) return;

            Rect view = new Rect(0f, 0f, inRect.width - 16f, 720f);
            Widgets.BeginScrollView(inRect, ref settingsScroll, view);
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(view);

            Text.Font = GameFont.Medium;
            listing.Label("Universe star map");
            Text.Font = GameFont.Small;
            listing.Gap(4f);
            listing.Label("Star density: " + (settings.StarDensity * 100f).ToString("0.0") + "%  (Starbound-style system probability).");
            settings.StarDensity = listing.Slider(settings.StarDensity,
                UniverseSettings.MinStarDensity, UniverseSettings.MaxStarDensity);
            listing.Label("Universe size (radius on each axis):");
            listing.Label("Min 127, max " + int.MaxValue.ToString("N0") +
                ". Applies to newly created universes only; existing ones keep their stored size.");
            string radiusBuffer = settings.UniverseRadius.ToString(System.Globalization.CultureInfo.InvariantCulture);
            radiusBuffer = listing.TextEntry(radiusBuffer);
            int parsedRadius;
            if (int.TryParse(radiusBuffer, out parsedRadius) &&
                parsedRadius >= UniverseSettings.MinCoordinateLimit && parsedRadius <= UniverseSettings.MaxCoordinateLimit)
                settings.UniverseRadius = parsedRadius;
            listing.GapLine();

            Text.Font = GameFont.Medium;
            listing.Label("Planet size");
            Text.Font = GameFont.Small;
            listing.Label("Vanilla baseline: surface radius 100 / subdivisions 10 " +
                "(about 590,490 tiles at 100% coverage); Orbit layer radius 130 / subdivisions 5.");
            listing.Label("Changes apply only to planets catalogued from now on. Existing planets keep " +
                "the size stored in their catalog file and in the save.");
            listing.Gap(6f);

            if (listing.RadioButton("Random by weight (default)",
                    settings.SizeMode == (int)PlanetSizeMode.Random,
                    tooltip: "Deterministic per planet id using each tier's random weight."))
                settings.SizeMode = (int)PlanetSizeMode.Random;

            // v4.9: list every PlanetSize with editable radius/subdivisions/weight.
            string[] tierNames = { "Small", "Medium", "Large", "Huge" };
            float[] radii = { settings.Tier0Radius, settings.Tier1Radius, settings.Tier2Radius, settings.Tier3Radius };
            int[] subs = { settings.Tier0Subdivisions, settings.Tier1Subdivisions, settings.Tier2Subdivisions, settings.Tier3Subdivisions };
            int[] weights = { settings.Tier0Weight, settings.Tier1Weight, settings.Tier2Weight, settings.Tier3Weight };
            for (int i = 0; i < tierNames.Length; i++)
            {
                listing.Gap(4f);
                listing.Label(tierNames[i] + " - radius " + radii[i].ToString("0.#") +
                    ", sub " + subs[i] + ", weight " + weights[i]);
                radii[i] = listing.Slider(radii[i], 20f, 250f);
                subs[i] = Mathf.RoundToInt(listing.Slider(subs[i], 6f, 11f));
                weights[i] = Mathf.RoundToInt(listing.Slider(weights[i], 1f, 30f));
            }
            settings.Tier0Radius = radii[0]; settings.Tier0Subdivisions = subs[0]; settings.Tier0Weight = weights[0];
            settings.Tier1Radius = radii[1]; settings.Tier1Subdivisions = subs[1]; settings.Tier1Weight = weights[1];
            settings.Tier2Radius = radii[2]; settings.Tier2Subdivisions = subs[2]; settings.Tier2Weight = weights[2];
            settings.Tier3Radius = radii[3]; settings.Tier3Subdivisions = subs[3]; settings.Tier3Weight = weights[3];

            PlanetSize vanilla = PlanetSizeRules.VanillaSize;
            if (listing.RadioButton("Vanilla - radius " + vanilla.Radius.ToString("0.#") +
                    ", subdivisions " + vanilla.Subdivisions + ", about " + vanilla.ApproxTiles.ToString("N0") + " tiles",
                    settings.SizeMode == (int)PlanetSizeMode.Vanilla,
                    tooltip: "Unmodified RimWorld 1.7 surface size."))
                settings.SizeMode = (int)PlanetSizeMode.Vanilla;

            listing.End();
            Widgets.EndScrollView();

            settings.Apply();
        }

        /// <summary>
        /// Harmony.PatchAll aborts on the first invalid patch class, which would
        /// silently disable every RBU patch. Patch each annotated class on its own
        /// so one bad target is reported but cannot take the rest down with it.
        /// </summary>
        private static void PatchAllSafely(Harmony harmony, Assembly assembly)
        {
            int applied = 0;
            int failed = 0;
            foreach (Type type in AccessTools.GetTypesFromAssembly(assembly))
            {
                if (!type.IsDefined(typeof(HarmonyPatch), false)) continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    applied++;
                }
                catch (Exception ex)
                {
                    failed++;
                    RBULog.Error("Harmony patch failed for " + type.FullName + ": " + ex.Message);
                }
            }
            RBULog.Message("Harmony patch classes: " + applied + " applied, " + failed + " failed.");
        }

        /// <summary>
        /// WNA compatibility point 1: WorldComp_WNAGenerate maintenance only runs
        /// while the current planet identity is unambiguous. Soft reference by
        /// type name so RBU loads fine without WNA installed.
        /// </summary>
        private static void TryPatchWnaGenerate(Harmony harmony)
        {
            try
            {
                Type wnaComp = AccessTools.TypeByName("WNA.WorldComp_WNAGenerate");
                if (wnaComp == null)
                {
                    RBULog.Dev("WNA not loaded; skipping WorldComp_WNAGenerate guard.");
                    return;
                }

                MethodInfo tick = AccessTools.Method(wnaComp, "WorldComponentTick");
                if (tick == null)
                {
                    RBULog.Warning("Found WNA.WorldComp_WNAGenerate but not WorldComponentTick; guard skipped.");
                    return;
                }

                MethodInfo prefix = typeof(RBUMod).GetMethod("WnaGenerateTickPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(tick, prefix: new HarmonyMethod(prefix));
                RBULog.Message("WNA compatibility guard installed on WorldComp_WNAGenerate.WorldComponentTick.");
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not install WNA compatibility guard: " + ex.Message);
            }
        }

        private static bool WnaGenerateTickPrefix()
        {
            return RBUWorldContext.AllowWnaMaintenance;
        }
    }
}
