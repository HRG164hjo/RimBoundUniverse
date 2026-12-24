using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RBU.LAOCompat
{
    /// <summary>
    /// Soft bridge to RBU and LAO types. The compat assembly deliberately has no
    /// compile-time reference to either mod, so it stays optional and cannot break
    /// loading when one side changes or is absent.
    /// </summary>
    internal static class RbuLaoBridge
    {
        private static bool resolved;
        private static bool rbuPresent;

        private static Type waterGuardType;
        private static MethodInfo waterEnter;
        private static MethodInfo waterExit;
        private static PropertyInfo strictProperty;
        private static FieldInfo strictDepthField;

        private static Type jumpStateType;
        private static FieldInfo jumpActiveField;
        private static PropertyInfo jumpPendingProperty;

        private static WorldGrid preparingGrid;

        private static Type rbuWorldGenContextType;
        private static FieldInfo rbuGenActiveField;
        private static FieldInfo rbuGenPlanetRadiusField;
        private static FieldInfo rbuGenRequiredLayersField;
        private static FieldInfo scenarioPartsField;
        private static FieldInfo scenarioSurfaceLayerField;

        private static Type laoLayerComponentType;
        private static FieldInfo laoLayerComponentInstanceField;
        private static PropertyInfo laoCurrentPlanetProperty;
        private static FieldInfo laoCurrentPlanetField;
        private static MethodInfo laoLayerPlanetMethod;
        private static Type laoUtilityType;
        private static MethodInfo laoTryAddPlanetLayersMethod;
        private static FieldInfo planetLayerRadiusField;
        private static FieldInfo planetLayerExtraCameraAltitudeField;
        private static FieldInfo planetLayerBackgroundOffsetField;

        internal static bool RbuPresent
        {
            get { Resolve(); return rbuPresent; }
        }

        internal static FieldInfo ScenarioPartsField
        {
            get { Resolve(); return scenarioPartsField; }
        }

        internal static void Resolve()
        {
            if (resolved) return;
            resolved = true;

            scenarioPartsField = typeof(Scenario).GetField("parts",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            scenarioSurfaceLayerField = typeof(Scenario).GetField("surfaceLayer",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            Type anchorType = AccessTools.TypeByName("RimBoundUniverse.RBUCore.GameComponent_UniverseAnchor");
            Type guardType = AccessTools.TypeByName("RimBoundUniverse.RBUHarmony.RBUQuestSiteWaterGuard");
            jumpStateType = AccessTools.TypeByName("RimBoundUniverse.RBUTravel.RBUJumpTransitionState");
            rbuPresent = anchorType != null || guardType != null || jumpStateType != null;

            const BindingFlags staticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            waterGuardType = guardType;
            if (waterGuardType != null)
            {
                waterEnter = waterGuardType.GetMethod("Enter", staticAny, null, Type.EmptyTypes, null);
                waterExit = waterGuardType.GetMethod("Exit", staticAny, null, Type.EmptyTypes, null);
                strictProperty = waterGuardType.GetProperty("Strict", staticAny);
                strictDepthField = waterGuardType.GetField("strictDepth", staticAny);
            }

            if (jumpStateType != null)
            {
                jumpActiveField = jumpStateType.GetField("Active", staticAny);
                jumpPendingProperty = jumpStateType.GetProperty("HasPending", staticAny);
            }

            rbuWorldGenContextType = AccessTools.TypeByName("RimBoundUniverse.RBUCore.RBUWorldGenContext");
            if (rbuWorldGenContextType != null)
            {
                rbuGenActiveField = rbuWorldGenContextType.GetField("Active", staticAny);
                rbuGenPlanetRadiusField = rbuWorldGenContextType.GetField("PlanetRadius", staticAny);
                rbuGenRequiredLayersField = rbuWorldGenContextType.GetField("RequiredPlanetLayers", staticAny);
            }

            laoLayerComponentType = AccessTools.TypeByName("LayeredAtmosphereOrbit.GameComponent_LayeredAtmosphereOrbit");
            Type laoUtility = AccessTools.TypeByName("LayeredAtmosphereOrbit.LayeredAtmosphereOrbitUtility");
            if (laoLayerComponentType != null)
            {
                const BindingFlags instAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                laoLayerComponentInstanceField = laoLayerComponentType.GetField("instance", staticAny);
                laoCurrentPlanetProperty = laoLayerComponentType.GetProperty("currentPlanetDef", instAny);
                laoCurrentPlanetField = laoLayerComponentType.GetField("currentPlanetDefInt", instAny);
            }
            if (laoUtility != null)
            {
                laoUtilityType = laoUtility;
                laoLayerPlanetMethod = laoUtilityType.GetMethod("Planet", staticAny, null,
                    new[] { typeof(PlanetLayerDef) }, null);
                laoTryAddPlanetLayersMethod = laoUtilityType.GetMethod("TryAddPlanetLayerts", staticAny,
                    null, new[] { typeof(Scenario) }, null);
            }

            planetLayerRadiusField = AccessTools.Field(typeof(PlanetLayer), "radius");
            planetLayerExtraCameraAltitudeField = AccessTools.Field(typeof(PlanetLayer), "extraCameraAltitude");
            planetLayerBackgroundOffsetField = AccessTools.Field(typeof(PlanetLayer), "backgroundWorldCameraOffset");
        }

        internal static bool RbuJumpPending
        {
            get
            {
                Resolve();
                if (jumpStateType == null) return false;
                try
                {
                    if (jumpPendingProperty != null)
                        return (bool)jumpPendingProperty.GetValue(null, null);
                    if (jumpActiveField != null)
                        return (bool)jumpActiveField.GetValue(null);
                }
                catch (Exception)
                {
                }
                return false;
            }
        }

        internal static bool RbuStrictActive
        {
            get
            {
                Resolve();
                if (waterGuardType == null) return false;
                try
                {
                    if (strictProperty != null)
                        return (bool)strictProperty.GetValue(null, null);
                    if (strictDepthField != null)
                        return (int)strictDepthField.GetValue(null) > 0;
                }
                catch (Exception)
                {
                }
                return false;
            }
        }

        internal static bool EnterRbuWaterGuard()
        {
            Resolve();
            if (waterGuardType == null) return false;
            try
            {
                if (waterEnter != null)
                {
                    waterEnter.Invoke(null, null);
                    return true;
                }
                if (strictDepthField != null)
                {
                    strictDepthField.SetValue(null, (int)strictDepthField.GetValue(null) + 1);
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        internal static void ExitRbuWaterGuard()
        {
            Resolve();
            if (waterGuardType == null) return;
            try
            {
                if (waterExit != null)
                {
                    waterExit.Invoke(null, null);
                    return;
                }
                if (strictDepthField != null)
                {
                    int value = (int)strictDepthField.GetValue(null);
                    if (value > 0) strictDepthField.SetValue(null, value - 1);
                }
            }
            catch (Exception)
            {
            }
        }

        internal static bool IsLaoPlanetLayerPart(ScenPart part)
        {
            ScenPart_PlanetLayer layerPart = part as ScenPart_PlanetLayer;
            if (layerPart == null || layerPart.layer == null) return false;
            string defName = layerPart.layer.defName;
            return !string.IsNullOrEmpty(defName) &&
                   defName.StartsWith("LAO_", StringComparison.Ordinal);
        }

        private static bool IsLaoConnection(LayerConnection connection)
        {
            return connection != null && !string.IsNullOrEmpty(connection.tag) &&
                   connection.tag.StartsWith("LAO_", StringComparison.Ordinal);
        }

        private static bool CleanLaoConnections(ScenPart part)
        {
            ScenPart_PlanetLayer layerPart = part as ScenPart_PlanetLayer;
            if (layerPart == null || layerPart.connections == null) return false;
            int before = layerPart.connections.Count;
            layerPart.connections.RemoveAll(IsLaoConnection);
            return layerPart.connections.Count != before;
        }

        internal static bool RemoveLaoPlanetLayerParts(Scenario scenario)
        {
            if (scenario == null || !RbuPresent) return false;
            Resolve();
            bool changed = false;
            List<ScenPart> parts = scenarioPartsField == null
                ? null
                : scenarioPartsField.GetValue(scenario) as List<ScenPart>;
            if (parts != null && parts.Count > 0)
            {
                int before = parts.Count;
                parts.RemoveAll(IsLaoPlanetLayerPart);
                if (parts.Count != before) changed = true;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (CleanLaoConnections(parts[i])) changed = true;
                }
            }
            if (scenarioSurfaceLayerField != null)
            {
                ScenPart surface = scenarioSurfaceLayerField.GetValue(scenario) as ScenPart;
                if (CleanLaoConnections(surface)) changed = true;
            }
            return changed;
        }

        // ---- Layer-chain based LAO permission --------------------------------

        private static bool IsRbuLayerName(string name)
        {
            return string.Equals(name, "RBU_Atmosphere", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_VacuumAtmosphere", StringComparison.Ordinal) ||
                   string.Equals(name, "RBU_Caverns", StringComparison.Ordinal);
        }

        internal static void BeginWorldGridPreparing(WorldGrid grid)
        {
            preparingGrid = grid;
        }

        internal static void EndWorldGridPreparing()
        {
            preparingGrid = null;
        }

        /// <summary>
        /// During WorldGrid.ExposeData's PostLoadInit CreateRequiredLayers call
        /// the grid has not been assigned to World.grid yet (Scribe assigns the
        /// ref only after ExposeData returns), so Find.WorldGrid is null. Inspect
        /// the grid instance being prepared instead.
        /// Returns true/false when the layers decide whether this world uses
        /// RBU's own layer chain, or null when the grid has no layers yet
        /// (fresh creation) or no layer information.
        /// </summary>
        private static bool? WorldGridUsesRbuLayerChain(WorldGrid grid)
        {
            if (grid == null) return null;
            IEnumerable<PlanetLayer> layers;
            try { layers = grid.PlanetLayers != null ? grid.PlanetLayers.Values : null; }
            catch (Exception) { return null; }
            if (layers == null) return null;
            bool any = false;
            foreach (PlanetLayer layer in layers)
            {
                string name = layer != null && layer.Def != null ? layer.Def.defName : null;
                if (string.IsNullOrEmpty(name)) continue;
                any = true;
                if (IsRbuLayerName(name)) return true;
            }
            return any ? (bool?)false : null;
        }

        private static WorldGrid CurrentWorldGridSafe()
        {
            try
            {
                if (Current.Game == null || Current.Game.World == null) return null;
                return Current.Game.World.grid;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// During RBU world generation the world type's required layer list is
        /// authoritative: worlds that request any RBU-owned layer keep RBU's
        /// chain and suppress LAO; undefined/vanilla-rule planets and AWF world
        /// types only request vanilla Surface/Orbit, so LAO applies.
        /// </summary>
        private static bool? RequiredLayersUseRbuLayerChain()
        {
            if (rbuGenRequiredLayersField == null) return null;
            try
            {
                IEnumerable list = rbuGenRequiredLayersField.GetValue(null) as IEnumerable;
                if (list == null) return null;
                bool any = false;
                foreach (object item in list)
                {
                    string name = item as string;
                    if (string.IsNullOrEmpty(name)) continue;
                    any = true;
                    if (IsRbuLayerName(name)) return true;
                }
                return any ? (bool?)false : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// True when this world/RBU context should get LAO's planet layers.
        /// Only worlds that use RBU's own layer chain (RBU_Atmosphere /
        /// RBU_VacuumAtmosphere / RBU_Caverns) suppress LAO; vanilla-generation
        /// (undefined world type) planets, AWF planets and non-RBU vanilla worlds
        /// all keep LAO's layers.
        /// </summary>
        internal static bool ShouldAllowLaoLayers
        {
            get
            {
                Resolve();
                if (!rbuPresent) return true;
                if (RbuWorldGenActive)
                {
                    bool? required = RequiredLayersUseRbuLayerChain();
                    if (required.HasValue) return !required.Value;
                }
                bool? preparing = WorldGridUsesRbuLayerChain(preparingGrid);
                if (preparing.HasValue) return !preparing.Value;
                if (Current.Game != null)
                {
                    WorldGrid liveGrid = CurrentWorldGridSafe();
                    bool? live = WorldGridUsesRbuLayerChain(liveGrid);
                    if (live.HasValue) return !live.Value;
                }
                // Startup (no game) or a context where no layer chain is decided
                // yet: preserve LAO's vanilla default behaviour.
                return true;
            }
        }

        internal static bool ShouldSuppressLaoLayers
        {
            get { return !ShouldAllowLaoLayers; }
        }

        internal static void EnsureLayerWorldObjectDefaults()
        {
            Resolve();
            if (!rbuPresent) return;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(PlanetLayerDef), "defaultMapWorldObject");
                if (field == null) return;
                PlanetLayerDef atmosphere = DefDatabase<PlanetLayerDef>.GetNamedSilentFail("RBU_Atmosphere");
                WorldObjectDef laoAtmosphere = DefDatabase<WorldObjectDef>.GetNamedSilentFail("LAO_Atmosphere");
                if (atmosphere != null && laoAtmosphere != null && atmosphere.DefaultWorldObject != laoAtmosphere)
                    field.SetValue(atmosphere, laoAtmosphere);
                PlanetLayerDef vacuum = DefDatabase<PlanetLayerDef>.GetNamedSilentFail("RBU_VacuumAtmosphere");
                WorldObjectDef space = DefDatabase<WorldObjectDef>.GetNamedSilentFail("Space");
                if (vacuum != null && space != null && vacuum.DefaultWorldObject != space)
                    field.SetValue(vacuum, space);
                if (laoAtmosphere != null)
                {
                    MapGeneratorDef laoMap = DefDatabase<MapGeneratorDef>.GetNamedSilentFail("LAO_Atmosphere");
                    if (laoMap != null &&
                        (laoAtmosphere.mapGenerator == null || laoAtmosphere.mapGenerator.defName == "Space"))
                        laoAtmosphere.mapGenerator = laoMap;
                }
            }
            catch (Exception)
            {
            }
        }

        internal static bool RbuWorldGenActive
        {
            get
            {
                Resolve();
                try
                {
                    return rbuGenActiveField != null && (bool)rbuGenActiveField.GetValue(null);
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        internal static float RbuPlanetRadius
        {
            get
            {
                Resolve();
                try
                {
                    if (rbuGenPlanetRadiusField == null) return 100f;
                    return (float)rbuGenPlanetRadiusField.GetValue(null);
                }
                catch (Exception)
                {
                    return 100f;
                }
            }
        }

        internal static bool ScenarioHasLaoPlanetLayerParts(Scenario scenario)
        {
            if (scenario == null) return false;
            Resolve();
            try
            {
                object value = scenarioPartsField != null ? scenarioPartsField.GetValue(scenario) : null;
                List<ScenPart> parts = value as List<ScenPart>;
                if (parts == null) return false;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (IsLaoPlanetLayerPart(parts[i])) return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        /// <summary>
        /// Worlds without RBU's own layer chain (AWF planets, undefined /
        /// vanilla-generation RBU planets, non-RBU vanilla worlds) do not get
        /// RBU's layer injection. Let LAO add its configured PlanetLayers (same
        /// injection LAO performs for vanilla worlds) before
        /// WorldGrid.CreateRequiredLayers enumerates the scenario parts.
        /// </summary>
        internal static void TryAddLaoPlanetLayers()
        {
            Resolve();
            if (!ShouldAllowLaoLayers) return;
            if (laoTryAddPlanetLayersMethod == null) return;
            try
            {
                Scenario scenario = Find.Scenario;
                if (scenario == null || ScenarioHasLaoPlanetLayerParts(scenario)) return;
                laoTryAddPlanetLayersMethod.Invoke(null, new object[] { scenario });
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// LAO's layer settings use absolute radii tuned for the vanilla radius
        /// 100 (troposphere 103, stratosphere 107.5, mesosphere 112, high orbit
        /// 175). Scale LAO layers with the RBU planet radius so the layer order
        /// stays valid for small/large RBU planets.
        /// </summary>
        internal static void ScaleLaoLayerForRbu(PlanetLayer layer)
        {
            Resolve();
            if (layer == null) return;
            string defName = layer.Def != null ? layer.Def.defName : null;
            if (string.IsNullOrEmpty(defName) ||
                !defName.StartsWith("LAO_", StringComparison.Ordinal)) return;
            float surfaceRadius = 0f;
            if (RbuWorldGenActive)
            {
                surfaceRadius = RbuPlanetRadius;
            }
            else if (preparingGrid != null && preparingGrid.Surface != null &&
                     planetLayerRadiusField != null)
            {
                // LAO layers injected while loading an older vanilla-chain save.
                // Saved layers are initialized before CreateRequiredLayers, so
                // only newly registered layers are scaled here.
                try { surfaceRadius = (float)planetLayerRadiusField.GetValue(preparingGrid.Surface); }
                catch (Exception) { surfaceRadius = 0f; }
            }
            if (surfaceRadius <= 0f) return;
            float factor = surfaceRadius / 100f;
            if (Math.Abs(factor - 1f) < 0.001f) return;
            try
            {
                ScaleLayerField(layer, planetLayerRadiusField, factor);
                ScaleLayerField(layer, planetLayerExtraCameraAltitudeField, factor);
                ScaleLayerField(layer, planetLayerBackgroundOffsetField, factor);
            }
            catch (Exception)
            {
            }
        }

        private static void ScaleLayerField(object target, FieldInfo field, float factor)
        {
            if (field == null) return;
            float value = (float)field.GetValue(target);
            if (value == 0f) return;
            field.SetValue(target, value * factor);
        }

        /// <summary>
        /// RBU destination games are built mapless with a fresh Game, so LAO's
        /// GameComponent may still have a null currentPlanetDef when the world
        /// view (landing picker) opens. LAO's visibility patches would then hide
        /// every layer. Seed it from the world's surface layer's LAO PlanetDef.
        /// </summary>
        internal static void EnsureLaoCurrentPlanetForWorld()
        {
            Resolve();
            if (!rbuPresent || laoLayerComponentType == null || laoLayerPlanetMethod == null) return;
            try
            {
                WorldGrid grid = Find.WorldGrid;
                PlanetLayer surface = grid != null ? grid.Surface : null;
                PlanetLayerDef surfaceDef = surface != null ? surface.Def : null;
                if (surfaceDef == null) return;
                object planet = laoLayerPlanetMethod.Invoke(null, new object[] { surfaceDef });
                if (planet == null) return;

                object component = null;
                if (Current.Game != null) component = Current.Game.GetComponent(laoLayerComponentType);
                if (component == null && laoLayerComponentInstanceField != null)
                    component = laoLayerComponentInstanceField.GetValue(null);
                if (component == null) return;

                object current = null;
                if (laoCurrentPlanetProperty != null)
                {
                    current = laoCurrentPlanetProperty.GetValue(component, null);
                }
                else if (laoCurrentPlanetField != null)
                {
                    current = laoCurrentPlanetField.GetValue(component);
                }
                if (ReferenceEquals(current, planet)) return;

                if (laoCurrentPlanetProperty != null && laoCurrentPlanetProperty.CanWrite)
                    laoCurrentPlanetProperty.SetValue(component, planet, null);
                else if (laoCurrentPlanetField != null)
                    laoCurrentPlanetField.SetValue(component, planet);
            }
            catch (Exception)
            {
            }
        }
    }
}
