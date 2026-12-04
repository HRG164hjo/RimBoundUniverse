using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v3.7: remove the world-creation TOTAL faction cap in the most compatible
    /// way available.
    ///
    /// RimWorld 1.7 hardcodes "12" in the compiler-generated local function
    /// WorldFactionsUIUtility.&lt;DoWindowContents&gt;g__CanAddFaction. Per-def
    /// caps (maxConfigurableAtWorldCreation) are separate and are preserved.
    ///
    /// Compatibility strategy:
    /// - Do NOT rewrite arbitrary IL constants. Other mods that raise the cap
    ///   commonly transpile the same "12"; rewriting constants can fight with
    ///   them and can also change unrelated UI numbers.
    /// - Instead add a late postfix to the generated CanAddFaction method. When
    ///   the original rejects a faction, the postfix accepts it again iff the
    ///   per-FactionDef limit still has room. This works no matter how another
    ///   mod implements the total cap (constant, setting, helper call, etc.).
    /// - Only if the generated local function is absent (older/inlined compiler
    ///   layout) fall back to a narrow transpiler that touches the constant next
    ///   to the TotalFactionsAllowed translation key, nothing else.
    /// </summary>
    internal static class Patch_FactionLimit
    {
        internal static void Install(Harmony harmony)
        {
            try
            {
                int count = 0;
                MethodInfo postfix = typeof(Patch_FactionLimit).GetMethod(
                    "UncapFactionCount", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo fallback = typeof(Patch_FactionLimit).GetMethod(
                    "UncapHostNearWarning", BindingFlags.Static | BindingFlags.NonPublic);

                // RimWorld 1.7 compiles CanAddFaction as an INSTANCE method on a
                // compiler-generated display class (the factions list is a
                // captured field). Search nested types as well as the host.
                List<Type> candidates = new List<Type> { typeof(WorldFactionsUIUtility) };
                candidates.AddRange(typeof(WorldFactionsUIUtility).GetNestedTypes(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance));

                foreach (Type owner in candidates)
                {
                    foreach (MethodInfo method in owner.GetMethods(
                        BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
                        BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if ((method.Name ?? string.Empty).IndexOf("CanAddFaction", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        if (method.ReturnType != typeof(AcceptanceReport)) continue;
                        if (postfix == null) continue;
                        harmony.Patch(method, postfix: new HarmonyMethod(postfix));
                        RBULog.Dev("RBU faction cap postfix on " + owner.FullName + "." + method.Name);
                        count++;
                    }
                }

                if (count == 0)
                {
                    MethodInfo host = AccessTools.Method(typeof(WorldFactionsUIUtility), "DoWindowContents");
                    if (host != null && fallback != null)
                    {
                        harmony.Patch(host, transpiler: new HarmonyMethod(fallback));
                        count++;
                    }
                    RBULog.Warning("RBU faction limit: CanAddFaction local function not found; narrow host fallback used.");
                }

                InstallWorldGenerationRules(harmony);

                RBULog.Message("RBU faction total cap removed via postfix (" + count +
                               " method(s)); per-FactionDef limits preserved.");
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not remove faction total cap: " + ex.Message);
            }
        }

        private static void InstallWorldGenerationRules(Harmony harmony)
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(FactionGenerator), "CanExistOnLayer",
                    new[] { typeof(PlanetLayer), typeof(FactionDef) });
                MethodInfo postfix = typeof(Patch_FactionLimit).GetMethod(
                    "FilterGeneratedFaction", BindingFlags.Static | BindingFlags.NonPublic);
                if (target == null || postfix == null)
                {
                    RBULog.Warning("RBU faction world-type rules: FactionGenerator.CanExistOnLayer not found.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(postfix));

                MethodInfo generate = AccessTools.Method(typeof(FactionGenerator), "GenerateFactionsIntoWorldLayer");
                MethodInfo ensure = typeof(Patch_FactionLimit).GetMethod(
                    "EnsureForcedFactions", BindingFlags.Static | BindingFlags.NonPublic);
                if (generate != null && ensure != null)
                    harmony.Patch(generate, postfix: new HarmonyMethod(ensure));
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not install RBU faction world-type rules: " + ex.Message);
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static void FilterGeneratedFaction(ref bool __result, FactionDef f)
        {
            if (__result && RBUFactionRules.Allows(f)) return;
            __result = false;
        }

        private static void EnsureForcedFactions(PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active || layer == null || !layer.IsRootSurface) return;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null || world.ForcedFactions.Count == 0) return;
            if (Find.FactionManager == null) return;
            foreach (string defName in world.ForcedFactions)
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
                if (def == null) continue;
                bool exists = false;
                foreach (Faction faction in Find.FactionManager.AllFactionsListForReading)
                    if (faction.def == def) { exists = true; break; }
                if (exists) continue;
                FactionGenerator.CreateFactionAndAddToManager(layer, def);
                RBULog.Message("RBU forced faction spawned: " + defName);
            }
        }

        /// <summary>
        /// Late postfix: undo only the TOTAL-cap rejection. A rejection caused by
        /// maxConfigurableAtWorldCreation is left intact.
        /// </summary>
        [HarmonyPriority(Priority.Last)]
        private static void UncapFactionCount(ref AcceptanceReport __result, object __instance, object[] __args)
        {
            if (__result.Accepted) return;

            FactionDef def = null;
            if (__args != null)
            {
                foreach (object arg in __args)
                {
                    if (arg is FactionDef d) { def = d; break; }
                }
            }

            // The generated local function captures `factions` in a field of
            // its display class, not as a method parameter.
            List<FactionDef> list = null;
            if (__instance != null)
            {
                foreach (FieldInfo field in __instance.GetType().GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.FieldType != typeof(List<FactionDef>)) continue;
                    list = field.GetValue(__instance) as List<FactionDef>;
                    if (list != null) break;
                }
            }
            if (list == null && __args != null)
            {
                foreach (object arg in __args)
                    if (arg is List<FactionDef> l) { list = l; break; }
            }
            if (def == null || list == null) return;

            int same = 0;
            foreach (FactionDef existing in list)
                if (existing == def) same++;

            if (same < Math.Max(1, def.maxConfigurableAtWorldCreation))
                __result = AcceptanceReport.WasAccepted;

            if (!RBUFactionRules.Allows(def))
                __result = new AcceptanceReport(RBUFactionRules.Reason(def));
        }

        /// <summary>
        /// Fallback only: rewrite the integer feeding the TotalFactionsAllowed
        /// tooltip. Never touches the FactionSelectionDesc(12) tooltip or any
        /// other constant in DoWindowContents.
        /// </summary>
        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> UncapHostNearWarning(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].opcode != OpCodes.Ldstr || !string.Equals(list[i].operand as string, "TotalFactionsAllowed", StringComparison.Ordinal))
                    continue;
                for (int j = i - 1; j >= 0 && j >= i - 8; j--)
                {
                    if (!IsIntegerConstant(list[j])) continue;
                    list[j] = new CodeInstruction(OpCodes.Ldc_I4, int.MaxValue);
                    break;
                }
            }
            return list;
        }

        private static readonly OpCode[] SmallIntOpcodes =
        {
            OpCodes.Ldc_I4_M1, OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2,
            OpCodes.Ldc_I4_3, OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6,
            OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8
        };

        private static bool IsIntegerConstant(CodeInstruction instruction)
        {
            if (instruction.opcode == OpCodes.Ldc_I4 || instruction.opcode == OpCodes.Ldc_I4_S) return true;
            for (int i = 0; i < SmallIntOpcodes.Length; i++)
                if (instruction.opcode == SmallIntOpcodes[i]) return true;
            return false;
        }
    }
}
