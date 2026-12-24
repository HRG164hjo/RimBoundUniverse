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
                WNACompat.EnsureInstalled();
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
        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (settings == null) return;
            Rect view = new Rect(0f, 0f, inRect.width - 16f, 1600f);
            Widgets.BeginScrollView(inRect, ref settingsScroll, view);
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(view);
            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_UniverseStarMap"));
            Text.Font = GameFont.Small;
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_StarDensity",
                (settings.StarDensity * 100f).ToString("0.0")));
            settings.StarDensity = listing.Slider(settings.StarDensity,
                UniverseSettings.MinStarDensity, UniverseSettings.MaxStarDensity);
            listing.Label(RBUText.T("Setting_FactionAbsence", settings.FactionAbsenceSteepness.ToString("0.0")));
            settings.FactionAbsenceSteepness = listing.Slider(settings.FactionAbsenceSteepness,
                RBUPlanetFactions.MinSteepness, RBUPlanetFactions.MaxSteepness);
            listing.Gap(4f);
            listing.CheckboxLabeled(RBUText.T("Setting_RespectRequiredFactions"),
                ref settings.RespectRequiredFactionCount, RBUText.T("Setting_RespectRequiredFactionsDesc"));
            listing.Label(RBUText.T("Setting_RespectRequiredFactionsHint"));
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_MapScaleLabel"));
            int[] scales = UniverseSettings.MapScales;
            string[] scaleLabels =
            {
                RBUText.T("Setting_MapScaleLocal"), RBUText.T("Setting_MapScaleSector"),
                RBUText.T("Setting_MapScaleGalaxy")
            };
            for (int i = 0; i < scales.Length; i++)
            {
                if (listing.RadioButton(scaleLabels[i], settings.MapScale == scales[i]))
                    settings.MapScale = scales[i];
            }
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            listing.Label(RBUText.T("Setting_MapScaleNewUniversesOnly"));
            GUI.color = Color.white;
            listing.Label(RBUText.T("Setting_UniverseSize"));
            listing.Label(RBUText.T("Setting_UniverseSizeRange",
                UniverseSettings.MinCoordinateLimit.ToString("N0"), int.MaxValue.ToString("N0")));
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
            listing.Label(RBUText.T("Setting_PlanetBaselineText"));
            listing.Label(RBUText.T("Setting_PlanetApply"));
            listing.Label(RBUText.T("Setting_SizeFromDefs"));
            listing.Gap(6f);
            DrawSizeDefList(listing, RBUWorldKind.Planet, RBUText.T("Setting_TierHeaderPlanet"));
            listing.GapLine();
            DrawSizeDefList(listing, RBUWorldKind.Moon, RBUText.T("Setting_TierHeaderMoon"));
            listing.Gap(6f);
            listing.CheckboxLabeled(RBUText.T("Setting_ClassicMapSize"),
                ref settings.UseClassicMapSize, RBUText.T("Setting_ClassicMapSizeDesc"));
            listing.Label(settings.UseClassicMapSize
                ? RBUText.T("Setting_ClassicMapSizeOn")
                : RBUText.T("Setting_ClassicMapSizeOff"));
            PlanetSize vanilla = PlanetSizeRules.VanillaSize;
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_VanillaSize", vanilla.Radius.ToString("0.#"),
                vanilla.Subdivisions, vanilla.ApproxTiles.ToString("N0")));
            listing.Label(RBUText.T("Setting_VanillaHint"));
            listing.GapLine();
            Text.Font = GameFont.Medium;
            listing.Label(RBUText.T("Setting_GravshipJumps"));
            Text.Font = GameFont.Small;
            listing.Label(RBUText.T("Setting_JumpIntro"));
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_IPCooldown", settings.InterplanetaryCooldownDays));
            settings.InterplanetaryCooldownDays = Mathf.RoundToInt(listing.Slider(
                settings.InterplanetaryCooldownDays,
                RBUGravshipJumpRules.MinInterplanetaryCooldownDays,
                RBUGravshipJumpRules.MaxInterplanetaryCooldownDays));
            listing.Gap(6f);

            listing.Label(RBUText.T("Setting_ISCharge", settings.InterstellarChargeDays));
            settings.InterstellarChargeDays = Mathf.RoundToInt(listing.Slider(
                settings.InterstellarChargeDays,
                RBUGravshipJumpRules.MinInterstellarChargeDays,
                RBUGravshipJumpRules.MaxInterstellarChargeDays));
            listing.Gap(6f);
            listing.Label(RBUText.T("Setting_ISCooldown", settings.InterstellarCooldownDays));
            settings.InterstellarCooldownDays = Mathf.RoundToInt(listing.Slider(
                settings.InterstellarCooldownDays,
                RBUGravshipJumpRules.MinInterstellarCooldownDays,
                RBUGravshipJumpRules.MaxInterstellarCooldownDays));
            listing.Gap(6f);
            listing.Label(RBUText.T("Setting_FailureCooldown", settings.ChargeFailureCooldownDays));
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
        private static void DrawSizeDefList(Listing_Standard listing, RBUWorldKind kind, string header)
        {
            Text.Font = GameFont.Medium;
            listing.Label(header);
            Text.Font = GameFont.Small;

            System.Collections.Generic.IReadOnlyList<RBU_CelestialObjectSizeDef> defs =
                PlanetSizeRules.DefsFor(kind);
            if (defs == null || defs.Count == 0)
            {
                listing.Label(RBUText.T("Setting_SizeNoDefs"));
                return;
            }
            for (int i = 0; i < defs.Count; i++)
            {
                RBU_CelestialObjectSizeDef def = defs[i];
                string label = def.label.NullOrEmpty() ? def.defName : def.label;
                listing.Label(RBUText.T("Setting_SizeRow", label, def.radius.ToString("0.#"),
                    def.subdivisions, def.ApproxTiles.ToString("N0"), def.selectionWeight.ToString("0.##")));
            }
        }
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
                    RBULog.Error("Harmony patch failed for " + type.FullName + ": " + ex);
                }
            }
            RBULog.Message("Harmony patch classes: " + applied + " applied, " + failed + " failed.");
        }
    }
}
