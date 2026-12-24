using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RBU.AWFCompat
{
    /// <summary>
    /// Standalone compatibility assembly for RimBound Universe + Alien Worlds
    /// Framework. It has no compile-time reference to either mod and is only
    /// loaded through RBU's conditional load folder for 7f.alienworlds.
    ///
    /// AWF keeps one process-wide "active planet type" and patches vanilla
    /// worldgen/render code around it. RBU has many planets, each with its own
    /// RBU_WorldTypeDef, so this bridge keeps AWF's active type aligned with the
    /// current RBU planet (mapped in RbuAwfBridge.RbuWorldToAwfPlanet).
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class RbuAwfCompatStartup
    {
        private const string HarmonyId = "hrg164hjo.rimbounduniverse.awf.compat";
        private static bool applied;

        static RbuAwfCompatStartup()
        {
            try
            {
                Apply();
            }
            catch (Exception ex)
            {
                Log.Warning("[RBU][AWF-Compat] Compatibility patch installation failed: " + ex);
            }
        }

        private static void Apply()
        {
            if (applied) return;
            applied = true;
            RbuAwfBridge.Resolve();
            if (!RbuAwfBridge.AwfPresent || !RbuAwfBridge.RbuPresent)
            {
                Log.Warning("[RBU][AWF-Compat] " +
                            (!RbuAwfBridge.AwfPresent ? "Alien Worlds Framework" : "RimBound Universe") +
                            " types not found; compatibility patches skipped.");
                return;
            }

            Harmony harmony = new Harmony(HarmonyId);
            int appliedCount = 0;
            int failedCount = 0;

            // Unmapped AWF planet types (e.g. from a new submod) get a
            // synthesized low-weight RBU world type before/alongside the
            // runtime activation bridge below.
            RbuAwfBridge.InstallAutomaticCompatibility();

            // Worldgen: First sets AWF's Current before AWF's own prefix runs;
            // Last re-checks after every Normal prefix (Worldbuilder backend
            // and ordering changes cannot leave the wrong planet type active).
            MethodInfo generateWorld = AccessTools.Method(typeof(WorldGenerator), "GenerateWorld");
            appliedCount += TryPatch(harmony, generateWorld, ref failedCount,
                prefix: nameof(RbuAwfPatches.GenerateWorldFirstPrefix));
            appliedCount += TryPatch(harmony, generateWorld, ref failedCount,
                prefix: nameof(RbuAwfPatches.GenerateWorldLastPrefix));

            // Save load: AWF's own PostSaveLoadHook calls UpdateActive() with its
            // scribed current value. Wrap it so an RBU save activates the planet
            // type recorded in its PlanetDocument, and a non-RBU save does not
            // inherit the last RBU planet's type.
            if (RbuAwfBridge.AwfPostSaveHookMethod != null)
            {
                appliedCount += TryPatch(harmony, RbuAwfBridge.AwfPostSaveHookMethod, ref failedCount,
                    prefix: nameof(RbuAwfPatches.AwfPostSavePrefix),
                    postfix: nameof(RbuAwfPatches.AwfPostSavePostfix));
            }
            else
            {
                failedCount++;
                Log.Warning("[RBU][AWF-Compat] AlienWorlds.PostSaveLoadHook.Postfix not found.");
            }

            // New game / scene reload: re-sync once the RBU anchor has loaded
            // its PlanetDocument (covers legacy saves and mapless destinations).
            appliedCount += TryPatch(harmony,
                AccessTools.Method(RbuAwfBridge.AnchorType, "StartedNewGame"), ref failedCount,
                postfix: nameof(RbuAwfPatches.AnchorLifecyclePostfix));
            appliedCount += TryPatch(harmony,
                AccessTools.Method(RbuAwfBridge.AnchorType, "LoadedGame"), ref failedCount,
                postfix: nameof(RbuAwfPatches.AnchorLifecyclePostfix));

            Log.Message("[RBU][AWF-Compat] Applied " + appliedCount + " compatibility patch(es), failed=" +
                        failedCount + ".");
        }

        private static int TryPatch(Harmony harmony, MethodInfo target, ref int failed,
            string prefix = null, string postfix = null, string finalizer = null)
        {
            if (target == null)
            {
                failed++;
                Log.Warning("[RBU][AWF-Compat] Patch target not found (" +
                            (prefix ?? postfix ?? finalizer) + ").");
                return 0;
            }
            try
            {
                HarmonyMethod prefixMethod = prefix == null ? null :
                    new HarmonyMethod(typeof(RbuAwfPatches), prefix);
                HarmonyMethod postfixMethod = postfix == null ? null :
                    new HarmonyMethod(typeof(RbuAwfPatches), postfix);
                HarmonyMethod finalizerMethod = finalizer == null ? null :
                    new HarmonyMethod(typeof(RbuAwfPatches), finalizer);
                harmony.Patch(target, prefix: prefixMethod, postfix: postfixMethod,
                    finalizer: finalizerMethod);
                return 1;
            }
            catch (Exception ex)
            {
                failed++;
                Log.Warning("[RBU][AWF-Compat] Failed to patch " + target.DeclaringType + "." +
                            target.Name + ": " + ex);
                return 0;
            }
        }
    }
}
