using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.47: global override of BiomeDef.inVacuum reads.
    ///
    /// The problem this solves:
    ///   BiomeDef.inVacuum is a PUBLIC FIELD, so it cannot be Harmony-patched -
    ///   there is no getter to intercept, and every reader compiles to a plain
    ///   `ldfld bool Verse.BiomeDef::inVacuum`. Roughly 35 call sites across the
    ///   Verse and RimWorld assemblies read it directly (wind power, warm-clothes
    ///   alert, swimming joy, life support, fire spread, room temperature, ...).
    ///   Patching the two derived entry points (VacuumUtility.EverInVacuum and
    ///   Room.Vacuum) only fixed the physics those two cover, so an airless RBU
    ///   world still let wind turbines run and colonists still wanted to swim.
    ///
    /// The approach:
    ///   A transpiler cannot be attached to a field, but it CAN be attached to
    ///   every method that reads one. So we enumerate the methods of the Verse
    ///   and RimWorld assemblies that contain an ldfld of BiomeDef.inVacuum and
    ///   attach the same simple IL rewrite to each: replace
    ///       ldfld BiomeDef::inVacuum
    ///   with
    ///       call RBUVacuumRewrite.Read(BiomeDef)
    ///   which returns `def.inVacuum || RBUAirlessUtility.IsAirlessBiome(def)`.
    ///
    ///   That is a 1-instruction-to-1-instruction swap, so the stack shape and
    ///   all branch targets stay valid - no labels need recomputing.
    ///
    /// Cost: one extra static call per read. Reads are not hot (they are
    ///   per-tick-per-map or per-room, not per-cell), and the call short-circuits
    ///   to a field read plus a dictionary-free world-type lookup that itself
    ///   early-outs when no overriding world type is active.
    /// </summary>
    internal static class Patch_GlobalInVacuum
    {
        /// <summary>Where the read is replaced by. Must stay public static so the
        /// generated `call` resolves at JIT time.</summary>
        public static class RBUVacuumRewrite
        {
            public static bool Read(BiomeDef def)
            {
                if (def == null) return false;
                if (def.inVacuum) return true;
                return RBUAirlessUtility.IsAirlessBiome(def);
            }
        }

        private static readonly FieldInfo VacuumField =
            AccessTools.Field(typeof(BiomeDef), "inVacuum");

        /// <summary>
        /// Methods that must keep their original `ldfld inVacuum` because another
        /// mod's transpiler matches that exact instruction sequence.
        ///
        /// Why a static denylist instead of detecting foreign patches:
        ///   RBU installs this rewrite in its Mod constructor, which runs BEFORE
        ///   StaticConstructorOnStartup - and that is when most mods (including
        ///   VGE2) run their own PatchAll. So at our install time there is no
        ///   foreign patch to detect yet; asking Harmony would always answer "no"
        ///   and we would happily break them anyway.
        ///
        ///   Nor can we defer: a transpiler cannot be added after the target
        ///   method has already been JIT-compiled, and by startup time it may be.
        ///
        /// VGE2 consumes inVacuum in a CodeMatcher that looks for the literal
        /// ldfld. Rewriting it throws InvalidOperationException("Cannot insert
        /// instructions at invalid position") from inside
        /// VanillaGravshipExpanded2.Main's static constructor - which aborts that
        /// mod's ENTIRE PatchAll, not just this one patch. One method is a very
        /// cheap price for a working VGE2.
        ///
        /// Coverage is not lost: Patch_EverInVacuum still answers the per-cell
        /// question for every map, so an airless world stays airless for prison
        /// breaks too - we simply do not give it the fast path.
        ///
        /// If a future mod breaks the same way, add its target here rather than
        /// weakening the rewrite globally.
        /// </summary>
        private static readonly HashSet<string> DenylistedMethods = new HashSet<string>(
            StringComparer.Ordinal)
        {
            // VanillaGravshipExpanded2.PrisonBreakUtility_CanParticipateInPrisonBreak_Patch
            "RimWorld.PrisonBreakUtility:CanParticipateInPrisonBreak",
        };

        private static bool IsDenylisted(MethodBase method)
        {
            if (method == null || method.DeclaringType == null) return false;
            string key = method.DeclaringType.FullName + ":" + method.Name;
            return DenylistedMethods.Contains(key);
        }

        internal static void Install(Harmony harmony)
        {
            try
            {
                if (VacuumField == null)
                {
                    RBULog.Warning("Global inVacuum rewrite: BiomeDef.inVacuum field not found.");
                    return;
                }

                MethodInfo replacement = AccessTools.Method(
                    typeof(RBUVacuumRewrite), "Read", new[] { typeof(BiomeDef) });
                if (replacement == null)
                {
                    RBULog.Warning("Global inVacuum rewrite: replacement method not found.");
                    return;
                }

                var transpiler = new HarmonyMethod(typeof(Patch_GlobalInVacuum)
                    .GetMethod("Transpiler", BindingFlags.Static | BindingFlags.NonPublic));

                int patched = 0;
                int failed = 0;
                int skipped = 0;
                foreach (Assembly assembly in new[] { typeof(Verse.Log).Assembly, typeof(RimWorld.BiomeDef).Assembly })
                {
                    foreach (Type type in AccessTools.GetTypesFromAssembly(assembly))
                    {
                        MethodBase[] methods;
                        try
                        {
                            methods = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance |
                                                      BindingFlags.Static | BindingFlags.Public |
                                                      BindingFlags.NonPublic)
                                .Cast<MethodBase>().ToArray();
                        }
                        catch
                        {
                            continue; // some generated types throw on reflection
                        }

                        foreach (MethodBase method in methods)
                        {
                            if (method.IsAbstract || method.ContainsGenericParameters) continue;
                            if (IsDenylisted(method)) { skipped++; continue; }
                            if (!ReadsVacuumField(method)) continue;
                            try
                            {
                                harmony.Patch(method, transpiler: transpiler);
                                patched++;
                            }
                            catch
                            {
                                // A failed method must not abort the sweep; the
                                // original read simply stays unrewritten, which is
                                // the pre-v7.47 behaviour for that one method.
                                failed++;
                            }
                        }
                    }
                }

                RBULog.Message("Global inVacuum rewrite: " + patched + " method(s) patched" +
                               (skipped > 0 ? ", " + skipped + " deliberately skipped (mod transpiler)" : "") +
                               (failed > 0 ? ", " + failed + " failed" : "") +
                               " (expected ~35 read sites in Verse+RimWorld).");
                if (patched == 0)
                    RBULog.Warning("Global inVacuum rewrite patched nothing; airless worlds will " +
                                   "only behave as vacuum at the EverInVacuum/Room.Vacuum entry points.");
            }
            catch (Exception ex)
            {
                RBULog.Warning("Global inVacuum rewrite could not be installed: " + ex.Message);
            }
        }

        /// <summary>
        /// Cheap pre-filter: does this method's IL mention the inVacuum field at
        /// all? Harmony would otherwise build a patch for every method in the
        /// assembly, which is slow and noisy.
        ///
        /// Reads the raw IL bytes instead of calling GetOriginalInstructions:
        /// the expensive call materialises a full CodeInstruction list, and doing
        /// that for every method in Verse+RimWorld (tens of thousands) added a
        /// visible startup hitch. An ldfld is `7B` followed by a 4-byte
        /// metadata token, so we only scan for those byte occurrences and only
        /// pay the list-building cost for the handful of methods that match.
        /// </summary>
        private static bool ReadsVacuumField(MethodBase method)
        {
            try
            {
                byte[] il = method.GetMethodBody()?.GetILAsByteArray();
                if (il == null) return false;

                int token = VacuumField.MetadataToken;
                byte b0 = (byte)(token & 0xFF);
                byte b1 = (byte)((token >> 8) & 0xFF);
                byte b2 = (byte)((token >> 16) & 0xFF);
                byte b3 = (byte)((token >> 24) & 0xFF);

                for (int i = 0; i + 4 < il.Length; i++)
                {
                    if (il[i] != 0x7B) continue;               // ldfld
                    if (il[i + 1] != b0 || il[i + 2] != b1 ||
                        il[i + 3] != b2 || il[i + 4] != b3) continue;
                    return true;
                }
            }
            catch
            {
                // Unreadable IL: assume no match rather than risk a bad patch.
            }
            return false;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.Method(
                typeof(RBUVacuumRewrite), "Read", new[] { typeof(BiomeDef) });

            List<CodeInstruction> list = instructions.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                CodeInstruction ci = list[i];
                if (ci.opcode != System.Reflection.Emit.OpCodes.Ldfld) continue;
                if (!(ci.operand is FieldInfo fi) || fi != VacuumField) continue;

                // ldfld pops the BiomeDef instance and pushes a bool;
                // call Read(BiomeDef) does exactly the same, so labels and
                // branch offsets remain valid without recomputation.
                list[i] = new CodeInstruction(System.Reflection.Emit.OpCodes.Call, replacement)
                {
                    labels = ci.labels,
                    blocks = ci.blocks
                };
            }
            return list;
        }
    }
}
