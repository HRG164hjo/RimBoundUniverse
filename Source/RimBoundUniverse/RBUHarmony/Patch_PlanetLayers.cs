using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Registers the three RBU atmosphere PlanetLayers with the scenario during
    /// WorldGrid.CreateRequiredLayers.
    ///
    /// RimWorld 1.7 creates PlanetLayer instances exclusively from
    /// ScenPart_PlanetLayer entries on the active scenario (WorldGrid.cs:96-158);
    /// there is no vanilla PlanetLayerGroupDef or independent registration API.
    /// The parts are injected only for the duration of CreateRequiredLayers so
    /// scenario editing/serialization is never polluted.
    /// </summary>
    internal static class RBUAtmosphereLayerInjector
    {
        internal const string LowTag = "RBU_LowAtmosphere";
        internal const string MidTag = "RBU_MidAtmosphere";
        internal const string HighTag = "RBU_HighAtmosphere";
        internal const string MoonTag = "RBU_MoonAtmosphere";
        internal const string MoonVacuumTag = "RBU_MoonVacuum";

        private static readonly List<ScenPart_PlanetLayer> Parts = new List<ScenPart_PlanetLayer>();
        private static readonly List<LayerConnection> SurfaceConnections = new List<LayerConnection>();
        private static readonly List<LayerConnection> OrbitConnections = new List<LayerConnection>();

        internal static IEnumerable<ScenPart_PlanetLayer> InjectedParts => Parts;

        internal static void Begin()
        {
            Parts.Clear();
            SurfaceConnections.Clear();
            OrbitConnections.Clear();
            if (!ModsConfig.OdysseyActive) return;

            // v3.9: the world type owns the layer chain. Empty/missing means
            // Surface only, so no extra layer is injected.
            List<string> defNames = RBUWorldGenContext.RequiredPlanetLayers;
            if (defNames == null || defNames.Count == 0) return;

            List<string> shells = new List<string>();
            for (int i = 0; i < defNames.Count; i++)
            {
                string name = defNames[i];
                if (string.Equals(name, "Surface", StringComparison.Ordinal) ||
                    string.Equals(name, "Orbit", StringComparison.Ordinal)) continue;
                if (string.IsNullOrEmpty(SettingsDefFor(name)))
                {
                    RBULog.Warning("RBU requiredPlanetLayers: unknown layer " + name + "; ignored.");
                    continue;
                }
                shells.Add(name);
            }
            if (shells.Count == 0) return;

            LayerConnection firstFromSurface = Connection(shells[0], LayerConnection.ZoomMode.ZoomOut);
            LayerConnection lastFromOrbit = Connection(shells[shells.Count - 1], LayerConnection.ZoomMode.ZoomIn);
            LayerConnection surfaceFromFirst = Connection("Surface", LayerConnection.ZoomMode.ZoomIn);
            LayerConnection orbitFromLast = Connection("Orbit", LayerConnection.ZoomMode.ZoomOut);

            for (int i = 0; i < shells.Count; i++)
            {
                List<LayerConnection> connections = new List<LayerConnection>();
                if (i == 0) connections.Add(surfaceFromFirst);
                else connections.Add(Connection(shells[i - 1], LayerConnection.ZoomMode.ZoomIn));
                if (i == shells.Count - 1) connections.Add(orbitFromLast);
                else connections.Add(Connection(shells[i + 1], LayerConnection.ZoomMode.ZoomOut));

                ScenPart_PlanetLayer part = Part(shells[i], shells[i], SettingsDefFor(shells[i]),
                    connections.ToArray());
                if (part == null)
                {
                    RBULog.Warning("RBU requiredPlanetLayers defs incomplete; layer injection skipped.");
                    Parts.Clear();
                    return;
                }
                Parts.Add(part);
            }

            if (Find.Scenario == null) return;
            foreach (ScenPart part in Find.Scenario.AllParts)
            {
                ScenPart_PlanetLayer layerPart = part as ScenPart_PlanetLayer;
                if (layerPart == null) continue;
                if (string.Equals(layerPart.tag, "Surface", StringComparison.Ordinal))
                {
                    layerPart.connections.Add(firstFromSurface);
                    SurfaceConnections.Add(firstFromSurface);
                }
                else if (string.Equals(layerPart.tag, "Orbit", StringComparison.Ordinal))
                {
                    layerPart.connections.Add(lastFromOrbit);
                    OrbitConnections.Add(lastFromOrbit);
                }
            }
        }

        internal static string SettingsDefFor(string layerDefName)
        {
            switch (layerDefName)
            {
                case "RBU_Atmosphere": return "RBU_AtmosphereSettings";
                case "RBU_VacuumShell": return "RBU_VacuumShellSettings";
                case "RBU_MoonAtmosphere": return "RBU_MoonAtmosphereSettings";
                case "RBU_MoonVacuum": return "RBU_MoonVacuumSettings";
                case "RBU_LowAtmosphere": return "RBU_LowAtmosphereSettings";
                case "RBU_MidAtmosphere": return "RBU_MidAtmosphereSettings";
                case "RBU_HighAtmosphere": return "RBU_HighAtmosphereSettings";
                default: return null;
            }
        }

        /// <summary>
        /// v3.8: Surface -> one moon shell -> Orbit. A vacuum moon uses a
        /// space-like shell so the zoom chain still exists without pretending
        /// the moon has breathable air.
        /// </summary>
        private static void BeginMoon()
        {
            bool vacuum = RBUWorldGenContext.Vacuum;
            string tag = vacuum ? MoonVacuumTag : MoonTag;
            string layerDef = vacuum ? "RBU_MoonVacuum" : "RBU_MoonAtmosphere";
            string settingsDef = vacuum ? "RBU_MoonVacuumSettings" : "RBU_MoonAtmosphereSettings";

            LayerConnection shellFromSurface = Connection(tag, LayerConnection.ZoomMode.ZoomOut);
            LayerConnection surfaceFromShell = Connection("Surface", LayerConnection.ZoomMode.ZoomIn);
            LayerConnection orbitFromShell = Connection("Orbit", LayerConnection.ZoomMode.ZoomOut);
            LayerConnection shellFromOrbit = Connection(tag, LayerConnection.ZoomMode.ZoomIn);

            ScenPart_PlanetLayer shell = Part(layerDef, tag, settingsDef, surfaceFromShell, orbitFromShell);
            if (shell == null)
            {
                RBULog.Warning("RBU moon shell defs incomplete; layer injection skipped.");
                Parts.Clear();
                return;
            }
            Parts.Add(shell);

            if (Find.Scenario == null) return;
            foreach (ScenPart part in Find.Scenario.AllParts)
            {
                ScenPart_PlanetLayer layerPart = part as ScenPart_PlanetLayer;
                if (layerPart == null) continue;
                if (string.Equals(layerPart.tag, "Surface", StringComparison.Ordinal))
                {
                    layerPart.connections.Add(shellFromSurface);
                    SurfaceConnections.Add(shellFromSurface);
                }
                else if (string.Equals(layerPart.tag, "Orbit", StringComparison.Ordinal))
                {
                    layerPart.connections.Add(shellFromOrbit);
                    OrbitConnections.Add(shellFromOrbit);
                }
            }
        }

        internal static void End()
        {
            if (Find.Scenario != null)
            foreach (ScenPart part in Find.Scenario.AllParts)
            {
                ScenPart_PlanetLayer layerPart = part as ScenPart_PlanetLayer;
                if (layerPart == null) continue;
                if (string.Equals(layerPart.tag, "Surface", StringComparison.Ordinal))
                {
                    for (int i = layerPart.connections.Count - 1; i >= 0; i--)
                    {
                        if (SurfaceConnections.Contains(layerPart.connections[i])) layerPart.connections.RemoveAt(i);
                    }
                }
                else if (string.Equals(layerPart.tag, "Orbit", StringComparison.Ordinal))
                {
                    for (int i = layerPart.connections.Count - 1; i >= 0; i--)
                    {
                        if (OrbitConnections.Contains(layerPart.connections[i])) layerPart.connections.RemoveAt(i);
                    }
                }
            }
            Parts.Clear();
            SurfaceConnections.Clear();
            OrbitConnections.Clear();
        }

        private static LayerConnection Connection(string tag, LayerConnection.ZoomMode zoom)
        {
            return new LayerConnection { tag = tag, fuelCost = 0f, zoomMode = zoom };
        }

        private static ScenPart_PlanetLayer Part(string layerDefName, string tag, string settingsDefName,
            params LayerConnection[] connections)
        {
            PlanetLayerDef layer = DefDatabase<PlanetLayerDef>.GetNamedSilentFail(layerDefName);
            PlanetLayerSettingsDef settings = DefDatabase<PlanetLayerSettingsDef>.GetNamedSilentFail(settingsDefName);
            if (layer == null || settings == null) return null;

            ScenPart_PlanetLayer part = new ScenPart_PlanetLayer
            {
                def = DefDatabase<ScenPartDef>.GetNamedSilentFail("PlanetLayerFixed")
                      ?? DefDatabase<ScenPartDef>.GetNamedSilentFail("PlanetLayer"),
                layer = layer,
                settingsDef = settings,
                tag = tag,
                hide = true
            };
            if (part.def == null) return null;
            if (connections != null) part.connections.AddRange(connections);
            return part;
        }
    }

    [HarmonyPatch(typeof(WorldGrid), "CreateRequiredLayers")]
    internal static class Patch_CreateRequiredLayers
    {
        private static void Prefix()
        {
            RBUAtmosphereLayerInjector.Begin();
        }

        private static void Postfix()
        {
            RBUAtmosphereLayerInjector.End();
        }
    }

    /// <summary>
    /// Append the temporary parts to Scenario.AllParts while CreateRequiredLayers
    /// is enumerating it. Outside that window the getter is completely untouched.
    /// </summary>
    [HarmonyPatch(typeof(Scenario), "get_AllParts")]
    internal static class Patch_ScenarioAllParts
    {
        private static void Postfix(ref IEnumerable<ScenPart> __result)
        {
            IEnumerable<ScenPart_PlanetLayer> injectedLayers = RBUAtmosphereLayerInjector.InjectedParts;
            IEnumerable<ScenPart> injectedConditions = RBUWorldConditionInjector.InjectedParts;
            bool hasLayers = injectedLayers != null && injectedLayers.Any();
            bool hasConditions = injectedConditions != null && injectedConditions.Any();
            if (!hasLayers && !hasConditions) return;
            if (hasLayers) __result = __result.Concat(injectedLayers.Cast<ScenPart>());
            if (hasConditions) __result = __result.Concat(injectedConditions);
        }
    }
}
