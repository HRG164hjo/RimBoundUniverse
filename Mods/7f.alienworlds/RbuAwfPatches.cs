using System.Reflection;
using HarmonyLib;

namespace RBU.AWFCompat
{
    internal static class RbuAwfPatches
    {
        [HarmonyPriority(Priority.First)]
        internal static void GenerateWorldFirstPrefix()
        {
            RbuAwfBridge.GenerateWorldFirstPrefix();
        }

        [HarmonyPriority(Priority.Last)]
        internal static void GenerateWorldLastPrefix()
        {
            RbuAwfBridge.GenerateWorldLastPrefix();
        }

        internal static void AwfPostSavePrefix()
        {
            RbuAwfBridge.AwfPostSavePrefix();
        }

        internal static void AwfPostSavePostfix()
        {
            RbuAwfBridge.AwfPostSavePostfix();
        }

        internal static void AnchorLifecyclePostfix()
        {
            RbuAwfBridge.AnchorLifecyclePostfix();
        }
    }
}
