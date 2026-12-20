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
                // v7.47: rewrite every `ldfld BiomeDef::inVacuum` in Verse and
                // RimWorld so an airless RBU world reads as vacuum everywhere,
                // not just at the two entry points the attribute patches cover.
                Patch_GlobalInVacuum.Install(harmony);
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
            listing.Label(RBUText.T("Setting_StarDensity") + (settings.StarDensity * 100f).ToString("0.0") +
                RBUText.T("Setting_StarDensitySuffix"));
            settings.StarDensity = listing.Slider(settings.StarDensity,
                UniverseSettings.MinStarDensity, UniverseSettings.MaxStarDensity);
            listing.Label(RBUText.T("Setting_FactionAbsence") + settings.FactionAbsenceSteepness.ToString("0.0"));
            settings.FactionAbsenceSteepness = listing.Slider(settings.FactionAbsenceSteepness,
                RBUPlanetFactions.MinSteepness, RBUPlanetFactions.MaxSteepness);
            listing.Gap(4f);
            // v7.42: see RBUSettings.RespectRequiredFactionCount for why the
            // default is off. Checkbox, not a slider - it is a straight boolean
            // and the two behaviours have no middle ground.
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
            // v7.42: MapScale is only captured into a universe when that universe
            // file is first created (UniverseStore), and every later read goes
            // through the stored anchor.Universe.MapScale. Changing it here
            // therefore does nothing for an existing universe - say so instead of
            // letting the player assume it takes effect.
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            listing.Label(RBUText.T("Setting_MapScaleNewUniversesOnly"));
            GUI.color = Color.white;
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
            listing.Label(RBUText.T("Setting_PlanetBaselineText"));
            listing.Label(RBUText.T("Setting_PlanetApply") +
                RBUText.T("Setting_PlanetKeep"));
            listing.Label(RBUText.T("Setting_SizeFromDefs"));
            listing.Gap(6f);

            // v7.43: sizes are RBU_CelestialObjectSizeDef XML defs now, so the
            // page only REPORTS them. Read-only on purpose: making these editable
            // here again would reintroduce the state duplication the refactor
            // just removed (a value that exists in both a save and a Def).
            DrawSizeDefList(listing, RBUWorldKind.Planet, RBUText.T("Setting_TierHeaderPlanet"));
            listing.GapLine();
            DrawSizeDefList(listing, RBUWorldKind.Moon, RBUText.T("Setting_TierHeaderMoon"));

            // v7.44: map size follows the body (below) unless the player opts
            // back into vanilla's own map-size picker.
            listing.Gap(6f);
            listing.CheckboxLabeled(RBUText.T("Setting_ClassicMapSize"),
                ref settings.UseClassicMapSize, RBUText.T("Setting_ClassicMapSizeDesc"));
            listing.Label(settings.UseClassicMapSize
                ? RBUText.T("Setting_ClassicMapSizeOn")
                : RBUText.T("Setting_ClassicMapSizeOff"));

            PlanetSize vanilla = PlanetSizeRules.VanillaSize;
            listing.Gap(4f);
            listing.Label(RBUText.T("Setting_VanillaPrefix") + vanilla.Radius.ToString("0.#") +
                RBUText.T("Setting_VanillaSubs") + vanilla.Subdivisions + RBUText.T("Setting_About") +
                vanilla.ApproxTiles.ToString("N0") + RBUText.T("Tab_Tiles"));
            listing.Label(RBUText.T("Setting_VanillaHint"));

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

        /// <summary>
        /// v7.43: read-only listing of the RBU_CelestialObjectSizeDef entries that
        /// apply to one body kind. Sorted by displayOrder then defName, matching
        /// PlanetSizeRules' selection order, so what the player reads here is the
        /// same order the hash walk uses.
        /// </summary>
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
                listing.Label(label + ": r=" + def.radius.ToString("0.#") +
                    RBUText.T("Setting_SizeSubs") + def.subdivisions +
                    RBUText.T("Setting_SizeApprox") + def.ApproxTiles.ToString("N0") +
                    RBUText.T("Setting_SizeWeight") + def.selectionWeight.ToString("0.##"));
            }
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
