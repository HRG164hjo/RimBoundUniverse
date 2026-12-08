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
            return RBUText.T("Tab_Title");
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            if (settings != null) settings.Apply();
        }

        private Vector2 settingsScroll;
        private static string[] sizeBuffers;

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (settings == null) return;
            EnsureSizeBuffers(settings);

            Rect view = new Rect(0f, 0f, inRect.width - 16f, 1600f);
            Widgets.BeginScrollView(inRect, ref settingsScroll, view);
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(view);

            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_UniverseStarMap"));
            Text.Font = GameFont.Small;
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_StarDensity") + (settings.StarDensity * 100f).ToString("0.0") +
                RBUText.T("Setting_StarDensitySuffix"));
            settings.StarDensity = listing.Slider(settings.StarDensity,
                UniverseSettings.MinStarDensity, UniverseSettings.MaxStarDensity);
            listing.Label(RBUText.T("Setting_FactionAbsence") + settings.FactionAbsenceSteepness.ToString("0.0"));
            settings.FactionAbsenceSteepness = listing.Slider(settings.FactionAbsenceSteepness,
                RBUPlanetFactions.MinSteepness, RBUPlanetFactions.MaxSteepness);
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_MapScaleLabel"));
            int[] scales = UniverseSettings.MapScales;
            string[] scaleLabels = { "Local (1)", "Sector (18, default)", "Galaxy (64)" };
            for (int i = 0; i < scales.Length; i++)
            {
                if (listing.RadioButton(scaleLabels[i], settings.MapScale == scales[i]))
                    settings.MapScale = scales[i];
            }
            listing.Label(RBUText.T("Setting_UniverseSize"));
            listing.Label(RBUText.T("Setting_Min") + UniverseSettings.MinCoordinateLimit.ToString("N0") + RBUText.T("Setting_Max") +
                int.MaxValue.ToString("N0") +
                RBUText.T("Setting_UniverseSizeHint"));
            string radiusBuffer = settings.UniverseRadius.ToString(System.Globalization.CultureInfo.InvariantCulture);
            radiusBuffer = listing.TextEntry(radiusBuffer);
            int parsedRadius;
            if (int.TryParse(radiusBuffer, out parsedRadius) &&
                parsedRadius >= UniverseSettings.MinCoordinateLimit && parsedRadius <= UniverseSettings.MaxCoordinateLimit)
                settings.UniverseRadius = parsedRadius;
            listing.GapLine();

            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_PlanetSize"));
            Text.Font = GameFont.Small;
            listing.Label("Vanilla baseline: surface radius 100 / subdivisions 10 " +
                RBUText.T("Setting_PlanetBaseline"));
            listing.Label(RBUText.T("Setting_PlanetApply") +
                RBUText.T("Setting_PlanetKeep"));
            listing.Gap(6f);

            if (listing.RadioButton(RBUText.T("Setting_RandomByWeight"),
                    settings.SizeMode == (int)PlanetSizeMode.Random,
                    tooltip: "Deterministic per planet id using each tier's random weight."))
                settings.SizeMode = (int)PlanetSizeMode.Random;

            // v6.30: one compact row per tier; radius floor protects the
            // 30-unit minimum cavern shell.
            listing.Label(RBUText.T("Setting_TierHeaderPlanet"));
            float radiusValue;
            int subValue;
            int weightValue;
            string[] planetNames = { "Small Planet", "Medium Planet", "Large Planet", "Huge Planet" };
            for (int i = 0; i < planetNames.Length; i++)
            {
                DrawSizeRow(listing, planetNames[i], i * 3, out radiusValue, out subValue, out weightValue);
                SetPlanetTier(settings, i, radiusValue, subValue, weightValue);
            }

            listing.GapLine();
            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_MoonSize"));
            Text.Font = GameFont.Small;
            listing.Label(RBUText.T("Setting_MoonHint"));
            listing.Label(RBUText.T("Setting_TierHeaderMoon"));
            string[] moonNames = { "Small Moon", "Medium Moon", "Large Moon" };
            for (int i = 0; i < moonNames.Length; i++)
            {
                DrawSizeRow(listing, moonNames[i], (4 + i) * 3, out radiusValue, out subValue, out weightValue);
                SetMoonTier(settings, i, radiusValue, subValue, weightValue);
            }

            listing.Gap(8f);
            if (listing.ButtonText(RBUText.T("Setting_RestoreSizes")))
            {
                settings.ResetSizes();
                ResetSizeBuffers(settings);
            }

            PlanetSize vanilla = PlanetSizeRules.VanillaSize;
            if (listing.RadioButton(RBUText.T("Setting_VanillaPrefix") + vanilla.Radius.ToString("0.#") +
                    RBUText.T("Setting_VanillaSubs") + vanilla.Subdivisions + RBUText.T("Setting_About") + vanilla.ApproxTiles.ToString("N0") + RBUText.T("Tab_Tiles"),
                    settings.SizeMode == (int)PlanetSizeMode.Vanilla,
                    tooltip: RBUText.T("Setting_VanillaHint")))
                settings.SizeMode = (int)PlanetSizeMode.Vanilla;

            listing.GapLine();

            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_GravshipJumps"));
            Text.Font = GameFont.Small;
            listing.Label(RBUText.T("Setting_JumpIntro"));
            listing.Gap(4f);

            listing.Label(RBUText.T("Setting_IPCooldown") + settings.InterplanetaryCooldownDays + RBUText.T("Setting_Days530"));
            settings.InterplanetaryCooldownDays = Mathf.RoundToInt(listing.Slider(
                settings.InterplanetaryCooldownDays,
                RBUGravshipJumpRules.MinInterplanetaryCooldownDays,
                RBUGravshipJumpRules.MaxInterplanetaryCooldownDays));
            listing.Gap(6f);

            listing.Label(RBUText.T("Setting_ISCharge") + settings.InterstellarChargeDays + RBUText.T("Setting_Days530"));
            settings.InterstellarChargeDays = Mathf.RoundToInt(listing.Slider(
                settings.InterstellarChargeDays,
                RBUGravshipJumpRules.MinInterstellarChargeDays,
                RBUGravshipJumpRules.MaxInterstellarChargeDays));
            listing.Gap(6f);

            listing.Label(RBUText.T("Setting_ISCooldown") + settings.InterstellarCooldownDays + RBUText.T("Setting_Days30120"));
            settings.InterstellarCooldownDays = Mathf.RoundToInt(listing.Slider(
                settings.InterstellarCooldownDays,
                RBUGravshipJumpRules.MinInterstellarCooldownDays,
                RBUGravshipJumpRules.MaxInterstellarCooldownDays));
            listing.Gap(6f);

            listing.Label(RBUText.T("Setting_FailureCooldown") + settings.ChargeFailureCooldownDays + RBUText.T("Setting_Days1560"));
            settings.ChargeFailureCooldownDays = Mathf.RoundToInt(listing.Slider(
                settings.ChargeFailureCooldownDays,
                RBUGravshipJumpRules.MinChargeFailureCooldownDays,
                RBUGravshipJumpRules.MaxChargeFailureCooldownDays));
            listing.Gap(6f);

            listing.Label(RBUText.T("Setting_HeatsinkNote"));

            listing.End();
            Widgets.EndScrollView();

            settings.Apply();
        }

        private static void EnsureSizeBuffers(RBUSettings settings)
        {
            if (sizeBuffers != null && sizeBuffers.Length == 21) return;
            ResetSizeBuffers(settings);
        }

        private static void ResetSizeBuffers(RBUSettings settings)
        {
            sizeBuffers = new string[21];
            float[] radii =
            {
                settings.Tier0Radius, settings.Tier1Radius, settings.Tier2Radius, settings.Tier3Radius,
                settings.MoonTier0Radius, settings.MoonTier1Radius, settings.MoonTier2Radius
            };
            int[] subs =
            {
                settings.Tier0Subdivisions, settings.Tier1Subdivisions, settings.Tier2Subdivisions, settings.Tier3Subdivisions,
                settings.MoonTier0Subdivisions, settings.MoonTier1Subdivisions, settings.MoonTier2Subdivisions
            };
            int[] weights =
            {
                settings.Tier0Weight, settings.Tier1Weight, settings.Tier2Weight, settings.Tier3Weight,
                settings.MoonTier0Weight, settings.MoonTier1Weight, settings.MoonTier2Weight
            };
            for (int i = 0; i < 7; i++)
            {
                sizeBuffers[i * 3] = radii[i].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                sizeBuffers[i * 3 + 1] = subs[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
                sizeBuffers[i * 3 + 2] = weights[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        private static void DrawSizeRow(Listing_Standard listing, string label, int slot,
            out float radius, out int subdivisions, out int weight)
        {
            Rect row = listing.GetRect(30f);
            float x = row.x;
            float h = row.height;
            Widgets.Label(new Rect(x, row.y, 132f, h), label);
            x += 136f;

            Widgets.Label(new Rect(x, row.y, 14f, h), "R");
            x += 16f;
            sizeBuffers[slot] = Widgets.TextField(new Rect(x, row.y, 72f, h), sizeBuffers[slot]);
            x += 78f;

            Widgets.Label(new Rect(x, row.y, 14f, h), "S");
            x += 16f;
            sizeBuffers[slot + 1] = Widgets.TextField(new Rect(x, row.y, 52f, h), sizeBuffers[slot + 1]);
            x += 58f;

            Widgets.Label(new Rect(x, row.y, 14f, h), "W");
            x += 16f;
            sizeBuffers[slot + 2] = Widgets.TextField(new Rect(x, row.y, 60f, h), sizeBuffers[slot + 2]);

            float parsedRadius;
            int parsedSub;
            int parsedWeight;
            radius = float.TryParse(sizeBuffers[slot], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out parsedRadius) ? parsedRadius : 0f;
            subdivisions = int.TryParse(sizeBuffers[slot + 1], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out parsedSub) ? parsedSub : 0;
            weight = int.TryParse(sizeBuffers[slot + 2], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out parsedWeight) ? parsedWeight : 0;
            listing.Gap(2f);
        }

        private static float PlanetRadius(RBUSettings s, int i)
        {
            return i == 0 ? s.Tier0Radius : i == 1 ? s.Tier1Radius : i == 2 ? s.Tier2Radius : s.Tier3Radius;
        }

        private static int PlanetSubdivisions(RBUSettings s, int i)
        {
            return i == 0 ? s.Tier0Subdivisions : i == 1 ? s.Tier1Subdivisions : i == 2 ? s.Tier2Subdivisions : s.Tier3Subdivisions;
        }

        private static int PlanetWeight(RBUSettings s, int i)
        {
            return i == 0 ? s.Tier0Weight : i == 1 ? s.Tier1Weight : i == 2 ? s.Tier2Weight : s.Tier3Weight;
        }

        private static void SetPlanetTier(RBUSettings s, int i, float radius, int sub, int weight)
        {
            if (i == 0) { s.Tier0Radius = radius; s.Tier0Subdivisions = sub; s.Tier0Weight = weight; }
            else if (i == 1) { s.Tier1Radius = radius; s.Tier1Subdivisions = sub; s.Tier1Weight = weight; }
            else if (i == 2) { s.Tier2Radius = radius; s.Tier2Subdivisions = sub; s.Tier2Weight = weight; }
            else { s.Tier3Radius = radius; s.Tier3Subdivisions = sub; s.Tier3Weight = weight; }
        }

        private static float MoonRadius(RBUSettings s, int i)
        {
            return i == 0 ? s.MoonTier0Radius : i == 1 ? s.MoonTier1Radius : s.MoonTier2Radius;
        }

        private static int MoonSubdivisions(RBUSettings s, int i)
        {
            return i == 0 ? s.MoonTier0Subdivisions : i == 1 ? s.MoonTier1Subdivisions : s.MoonTier2Subdivisions;
        }

        private static int MoonWeight(RBUSettings s, int i)
        {
            return i == 0 ? s.MoonTier0Weight : i == 1 ? s.MoonTier1Weight : s.MoonTier2Weight;
        }

        private static void SetMoonTier(RBUSettings s, int i, float radius, int sub, int weight)
        {
            if (i == 0) { s.MoonTier0Radius = radius; s.MoonTier0Subdivisions = sub; s.MoonTier0Weight = weight; }
            else if (i == 1) { s.MoonTier1Radius = radius; s.MoonTier1Subdivisions = sub; s.MoonTier1Weight = weight; }
            else { s.MoonTier2Radius = radius; s.MoonTier2Subdivisions = sub; s.MoonTier2Weight = weight; }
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
                    // Harmony wraps the real cause (bad patch parameter type,
                    // missing target, etc.) in an inner exception. Log the full
                    // chain so a signature mismatch is diagnosable from Player.log.
                    // v7.32: NO translation here. RBUMod is constructed by
                    // LoadedModManager.LoadAllActiveMods, which runs BEFORE the
                    // language data is injected - Translator.Translate then logs
                    // "No active language! Cannot translate from key ..." and
                    // returns the raw key, so a startup error produced a second,
                    // unrelated error. A plain separator is correct and always
                    // available at this point in the load order.
                    RBULog.Error("Harmony patch failed for " + type.FullName + ": " + ex);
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
