using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RBU.AshlandsCompat
{
    /// <summary>
    /// Opt-in marker placed on an RBU_WorldTypeDef to allow exactly one
    /// Mashed's Ashlands volcano family on that world type.
    ///
    /// Add this extension to any custom RBU_WorldTypeDef to enable volcanoes:
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="RBU.AshlandsCompat.RBU_AshlandsWorldTypeExtension"&gt;
    ///       &lt;volcanoDef&gt;Mashed_Ashlands_VolcanoActive&lt;/volcanoDef&gt;
    ///     &lt;/li&gt;
    ///   &lt;/modExtensions&gt;
    ///
    /// volcanoDef accepts either the full WorldObjectDef name or the short
    /// family key: Dormant, Active, Blighted, Extinct.
    /// </summary>
    public sealed class RBU_AshlandsWorldTypeExtension : DefModExtension
    {
        public string volcanoDef;
    }

    /// <summary>
    /// Soft reflection bridge to RimBound Universe. The compatibility assembly
    /// has no compile-time dependency on RBU or Ashlands, matching the other
    /// optional bridges under RBU/Mods.
    /// </summary>
    internal static class RbuAshlandsBridge
    {
        private static bool resolved;
        private static bool rbuPresent;
        private static Type contextType;
        private static FieldInfo activeField;
        private static FieldInfo worldTypeDefNameField;
        private static Type worldTypeDefType;

        private static readonly Dictionary<string, string> VolcanoKeys =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Mashed_Ashlands_VolcanoDormant", "Dormant" },
                { "Mashed_Ashlands_VolcanoActive", "Active" },
                { "Mashed_Ashlands_VolcanoBlighted", "Blighted" },
                { "Mashed_Ashlands_VolcanoExtinct", "Extinct" },
            };

        private static readonly Dictionary<string, RBU_AshlandsWorldTypeExtension> ExtensionCache =
            new Dictionary<string, RBU_AshlandsWorldTypeExtension>(StringComparer.Ordinal);

        internal static bool RbuPresent
        {
            get { Resolve(); return rbuPresent; }
        }

        internal static bool Active
        {
            get
            {
                Resolve();
                return activeField != null && (bool)activeField.GetValue(null);
            }
        }

        internal static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            contextType = AccessTools.TypeByName("RimBoundUniverse.RBUCore.RBUWorldGenContext");
            worldTypeDefType = AccessTools.TypeByName("RimBoundUniverse.RBUDefs.RBU_WorldTypeDef");
            if (contextType != null)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                activeField = contextType.GetField("Active", flags);
                worldTypeDefNameField = contextType.GetField("WorldTypeDefName", flags);
            }
            rbuPresent = contextType != null && worldTypeDefType != null &&
                         activeField != null && worldTypeDefNameField != null;
        }

        private static string CurrentWorldDefName()
        {
            if (!RbuPresent) return string.Empty;
            object value = worldTypeDefNameField.GetValue(null);
            return value as string ?? string.Empty;
        }

        internal static RBU_AshlandsWorldTypeExtension CurrentExtension()
        {
            string defName = CurrentWorldDefName();
            if (string.IsNullOrEmpty(defName) || worldTypeDefType == null) return null;
            RBU_AshlandsWorldTypeExtension cached;
            if (ExtensionCache.TryGetValue(defName, out cached)) return cached;

            cached = null;
            Def def = GenDefDatabase.GetDefSilentFail(worldTypeDefType, defName);
            if (def != null && def.modExtensions != null)
            {
                for (int i = 0; i < def.modExtensions.Count; i++)
                {
                    RBU_AshlandsWorldTypeExtension ext = def.modExtensions[i] as RBU_AshlandsWorldTypeExtension;
                    if (ext != null)
                    {
                        cached = ext;
                        break;
                    }
                }
            }
            ExtensionCache[defName] = cached;
            return cached;
        }

        /// <summary>
        /// True only when the currently generating RBU world type explicitly
        /// declares this exact volcano family. Non-RBU worlds keep vanilla
        /// Ashlands behaviour; undefined RBU worlds and undeclared world types
        /// get no volcanoes at all.
        /// </summary>
        internal static bool VolcanoAllowed(WorldObjectDef volcanoDef)
        {
            if (!Active || volcanoDef == null) return false;
            string expected;
            if (!VolcanoKeys.TryGetValue(volcanoDef.defName, out expected)) return false;
            RBU_AshlandsWorldTypeExtension ext = CurrentExtension();
            if (ext == null || string.IsNullOrEmpty(ext.volcanoDef)) return false;
            string declared = ext.volcanoDef.Trim();
            if (string.Equals(declared, volcanoDef.defName, StringComparison.OrdinalIgnoreCase)) return true;
            string declaredKey;
            return VolcanoKeys.TryGetValue(declared, out declaredKey) &&
                   string.Equals(declaredKey, expected, StringComparison.Ordinal);
        }

        /// <summary>
        /// AshlandBiomeWorker.GetScore returns -100f so vanilla never picks it.
        /// Inside an RBU Ashlands world type, the RBU biome planner needs a
        /// non-impossible score to honour the declared Surface biome pool.
        /// </summary>
        internal static bool AshlandBiomePlannerViable(Tile tile)
        {
            if (!Active || tile == null || tile.WaterCovered) return false;
            return CurrentExtension() != null;
        }
    }
}
